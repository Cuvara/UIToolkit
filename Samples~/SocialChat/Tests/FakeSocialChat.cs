namespace Cuvara.UIToolkit.Samples.SocialChat.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using UnityEngine;

    // -------------------------------------------------------------------------------------
    // A fake social chat service shaped like the client chat API of the Netcode package
    // (IChatService, ChatChannelId, SocialException, SocialErrorCode). UIToolkit is standalone,
    // so none of those types is referenced: the SHAPE is copied, the types are not. A game that
    // uses Netcode swaps FakeSocialChatService for its IChatService and keeps the adapter.
    //
    // Everything completes synchronously, so a test needs no await and no frame to see a result.
    // -------------------------------------------------------------------------------------

    /// <summary>The kind of a chat channel, as Netcode's <c>ChatChannelKind</c>.</summary>
    public enum FakeChatChannelKind
    {
        Zone,
        Party,
        Guild,
        Whisper,
    }

    /// <summary>A channel id. The factories build the join targets the way Netcode's <c>ChatChannelId</c> does.</summary>
    public readonly struct FakeChatChannelId : IEquatable<FakeChatChannelId>
    {
        private FakeChatChannelId(FakeChatChannelKind kind, string target)
        {
            this.Kind   = kind;
            this.Target = target;
        }

        public FakeChatChannelKind Kind { get; }

        /// <summary>The join target. <c>zone.&lt;game&gt;.&lt;map&gt;</c>, <c>party.&lt;game&gt;.&lt;party&gt;</c>, the group id, or <c>whisper.&lt;user&gt;</c>.</summary>
        public string Target { get; }

        public static FakeChatChannelId Zone(string game, string mapId) => new(FakeChatChannelKind.Zone, "zone." + game + "." + mapId);

        public static FakeChatChannelId Party(string game, string partyId) => new(FakeChatChannelKind.Party, "party." + game + "." + partyId);

        public static FakeChatChannelId Guild(string groupId) => new(FakeChatChannelKind.Guild, groupId);

        public static FakeChatChannelId Whisper(string targetUser) => new(FakeChatChannelKind.Whisper, "whisper." + targetUser);

        /// <summary>For a whisper: the user after the <c>whisper.</c> prefix. Empty for every other kind.</summary>
        public string WhisperPeer => this.Kind == FakeChatChannelKind.Whisper ? this.Target.Substring("whisper.".Length) : string.Empty;

        public bool Equals(FakeChatChannelId other) => this.Kind == other.Kind && string.Equals(this.Target, other.Target, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is FakeChatChannelId other && this.Equals(other);

        public override int GetHashCode() => unchecked(((int)this.Kind * 397) ^ (this.Target != null ? StringComparer.Ordinal.GetHashCode(this.Target) : 0));

        public override string ToString() => this.Target ?? string.Empty;
    }

    /// <summary>Why a social call failed, as Netcode's <c>SocialErrorCode</c>.</summary>
    public enum FakeSocialErrorCode
    {
        Unknown,
        NotConnected,
        RateLimited,
        InvalidArgument,
        Refused,
        Muted,
        Banned,
        NotFound,
        Timeout,
    }

    /// <summary>Thrown by the async members of the service on failure, as Netcode's <c>SocialException</c>.</summary>
    public sealed class FakeSocialException : Exception
    {
        public FakeSocialException(FakeSocialErrorCode code, string message) : base(message)
        {
            this.Code = code;
        }

        public FakeSocialErrorCode Code { get; }
    }

    /// <summary>A message as the service delivers it, as Netcode's <c>ChatMessage</c>.</summary>
    public sealed class FakeSocialChatMessage
    {
        public FakeSocialChatMessage(string messageId, FakeChatChannelId channel, string senderUserId, string senderUsername, string text, DateTime createdAtUtc)
        {
            this.MessageId      = messageId;
            this.Channel        = channel;
            this.SenderUserId   = senderUserId;
            this.SenderUsername = senderUsername;
            this.Text           = text;
            this.CreatedAtUtc   = createdAtUtc;
        }

        public string            MessageId      { get; }
        public FakeChatChannelId Channel        { get; }
        public string            SenderUserId   { get; }
        public string            SenderUsername { get; }
        public string            Text           { get; }
        public DateTime          CreatedAtUtc   { get; }
    }

    /// <summary>The members of Netcode's <c>IChatService</c> this sample uses. <c>Task</c> stands in for <c>UniTask</c>.</summary>
    public interface IFakeSocialChatService
    {
        IReadOnlyCollection<FakeChatChannelId> JoinedChannels { get; }

        event Action<FakeSocialChatMessage> MessageReceived;

        Task JoinAsync(FakeChatChannelId channel, CancellationToken cancellationToken = default);

        Task LeaveAsync(FakeChatChannelId channel, CancellationToken cancellationToken = default);

        Task<FakeSocialChatMessage> SendAsync(FakeChatChannelId channel, string text, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// An in-memory service a test drives: it pushes incoming messages per channel and makes the next
    /// send fail or hit a rate limit.
    /// </summary>
    public sealed class FakeSocialChatService : IFakeSocialChatService
    {
        public const string Game    = "cuvara";
        public const string MapId   = "map_01";
        public const string PartyId = "party-1";
        public const string GroupId = "guild-1";

        /// <summary>The wait reported for a forced <see cref="FakeSocialErrorCode.RateLimited"/> failure.</summary>
        public const double ForcedRetryAfterSeconds = 0.5;

        private readonly HashSet<FakeChatChannelId>      joined       = new();
        private readonly List<FakeSocialChatMessage>     accepted     = new();
        private readonly Queue<FakeSocialErrorCode>      failures     = new();
        private          SlidingWindowRateLimiter        limiter;
        private          int                             nextId;

        public static FakeChatChannelId Zone    => FakeChatChannelId.Zone(Game, MapId);
        public static FakeChatChannelId Party   => FakeChatChannelId.Party(Game, PartyId);
        public static FakeChatChannelId Guild   => FakeChatChannelId.Guild(GroupId);

        public string LocalUserId   { get; } = "user-local";
        public string LocalUsername { get; } = "You";

        /// <summary>How many times <see cref="SendAsync"/> was called, accepted or not.</summary>
        public int SendAttempts { get; private set; }

        /// <summary>The messages the service accepted, oldest first.</summary>
        public IReadOnlyList<FakeSocialChatMessage> Accepted => this.accepted;

        /// <summary>The wait the last <see cref="FakeSocialErrorCode.RateLimited"/> failure reported.</summary>
        public double SecondsUntilNextSend { get; private set; }

        public IReadOnlyCollection<FakeChatChannelId> JoinedChannels => this.joined;

        public event Action<FakeSocialChatMessage> MessageReceived;

        public static FakeChatChannelId Whisper(string peer) => FakeChatChannelId.Whisper(peer);

        /// <summary>The next send throws <paramref name="code"/>, once. Calls queue.</summary>
        public void FailNextSend(FakeSocialErrorCode code) => this.failures.Enqueue(code);

        /// <summary>Allows <paramref name="messages"/> accepted sends per <paramref name="windowSeconds"/>; the next one throws RateLimited.</summary>
        public void LimitSends(int messages, double windowSeconds) => this.limiter = new SlidingWindowRateLimiter(messages, windowSeconds);

        /// <summary>Delivers a message from another user, as the server does for a joined channel.</summary>
        public FakeSocialChatMessage Push(FakeChatChannelId channel, string senderUsername, string text)
        {
            var message = new FakeSocialChatMessage(this.NextId(), channel, "user-" + senderUsername, senderUsername, text, DateTime.UtcNow);
            this.MessageReceived?.Invoke(message);
            return message;
        }

        public Task JoinAsync(FakeChatChannelId channel, CancellationToken cancellationToken = default)
        {
            this.joined.Add(channel);
            return Task.CompletedTask;
        }

        public Task LeaveAsync(FakeChatChannelId channel, CancellationToken cancellationToken = default)
        {
            this.joined.Remove(channel);
            return Task.CompletedTask;
        }

        public Task<FakeSocialChatMessage> SendAsync(FakeChatChannelId channel, string text, CancellationToken cancellationToken = default)
        {
            ++this.SendAttempts;

            if (this.failures.Count > 0)
            {
                var code = this.failures.Dequeue();

                if (code == FakeSocialErrorCode.RateLimited) this.SecondsUntilNextSend = ForcedRetryAfterSeconds;

                return Task.FromException<FakeSocialChatMessage>(new FakeSocialException(code, "Forced failure: " + code));
            }

            if (this.limiter != null && !this.limiter.TryAcquire(Time.realtimeSinceStartupAsDouble, out var retryAfter))
            {
                this.SecondsUntilNextSend = retryAfter;
                return Task.FromException<FakeSocialChatMessage>(new FakeSocialException(FakeSocialErrorCode.RateLimited, "Chat send rate limit reached."));
            }

            var message = new FakeSocialChatMessage(this.NextId(), channel, this.LocalUserId, this.LocalUsername, text, DateTime.UtcNow);
            this.accepted.Add(message);

            // The server echoes an accepted send to the channel, so the UI has one path that adds a line.
            this.MessageReceived?.Invoke(message);

            return Task.FromResult(message);
        }

        private string NextId() => "m" + (++this.nextId);
    }
}

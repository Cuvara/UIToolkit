namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    // -------------------------------------------------------------------------------------
    // A fake friends service shaped like the client friends API of the Netcode package
    // (IFriendsService, Friend, FriendState, SocialException, SocialErrorCode). UIToolkit is
    // standalone, so none of those types is referenced: the SHAPE is copied, the types are not.
    // A game that uses Netcode swaps FakeFriendsService for its IFriendsService and keeps the adapter.
    //
    // The error type and codes carry a Friends prefix so the guild and matchmaking fakes in the same
    // test assembly can copy the same Netcode shape without a name clash.
    //
    // Everything completes synchronously, so a test needs no await and no frame to see a result.
    // -------------------------------------------------------------------------------------

    /// <summary>The relationship between the local player and another user, as Netcode's <c>FriendState</c>.</summary>
    public enum FakeFriendState
    {
        InviteSent     = 0,
        InviteReceived = 1,
        Friend         = 2,
        Blocked        = 3,
    }

    /// <summary>Why a friends call failed, as Netcode's <c>SocialErrorCode</c>.</summary>
    public enum FakeFriendsErrorCode
    {
        Unknown         = 0,
        NotConnected    = 1,
        RateLimited     = 2,
        InvalidArgument = 3,
        Refused         = 4,
        Muted           = 5,
        Banned          = 6,
        NotFound        = 7,
        Timeout         = 8,
    }

    /// <summary>Thrown by the async members of the service on failure, as Netcode's <c>SocialException</c>.</summary>
    public sealed class FakeFriendsException : Exception
    {
        public FakeFriendsException(FakeFriendsErrorCode code, string message) : base(message)
        {
            this.Code = code;
        }

        public FakeFriendsErrorCode Code { get; }
    }

    /// <summary>One friend edge as the service delivers it, as Netcode's <c>Friend</c>. Immutable.</summary>
    public sealed class FakeFriend
    {
        public FakeFriend(string userId, string username, FakeFriendState state, DateTime sinceUtc, bool online)
        {
            this.UserId   = userId;
            this.Username = username;
            this.State    = state;
            this.SinceUtc = sinceUtc;
            this.Online   = online;
        }

        public string          UserId   { get; }
        public string          Username { get; }
        public FakeFriendState State    { get; }
        public DateTime        SinceUtc { get; }

        /// <summary>Only meaningful for <see cref="FakeFriendState.Friend"/> edges.</summary>
        public bool Online { get; }
    }

    /// <summary>The members of Netcode's <c>IFriendsService</c>. <c>Task</c> stands in for <c>UniTask</c>.</summary>
    public interface IFakeFriendsService
    {
        /// <summary>Raised when an edge changes because of the other user or the server. A removed edge carries the state it had before.</summary>
        event Action<FakeFriend> FriendChanged;

        /// <summary>Raised when a followed friend goes online or offline: user id, online flag.</summary>
        event Action<string, bool> PresenceChanged;

        Task<IReadOnlyList<FakeFriend>> ListAsync(CancellationToken cancellationToken = default);

        Task AddAsync(string userId, CancellationToken cancellationToken = default);

        Task AcceptAsync(string userId, CancellationToken cancellationToken = default);

        Task RemoveAsync(string userId, CancellationToken cancellationToken = default);

        Task BlockAsync(string userId, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// An in-memory friends service a test drives: it seeds edges, raises an incoming invite as the server
    /// does, flips a friend's presence and makes the next mutating call fail.
    /// </summary>
    /// <remarks>
    /// <para>Like the real service, <see cref="AddAsync"/> on a user who already invited the local player makes
    /// the two invites meet and become a friendship, and a call raises no event for its own change: the caller
    /// knows. <see cref="FriendChanged"/> and <see cref="PresenceChanged"/> report what the other side did.</para>
    /// <para><see cref="FailNext"/> applies to the next add, accept, remove or block. <see cref="ListAsync"/> never consumes it.</para>
    /// </remarks>
    public sealed class FakeFriendsService : IFakeFriendsService
    {
        private readonly Dictionary<string, string>  directory = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Edge>    edges     = new(StringComparer.Ordinal);
        private readonly Queue<(FakeFriendsErrorCode Code, string Message)> failures = new();

        /// <summary>How many times <see cref="AddAsync"/> was called, failed or not.</summary>
        public int AddCalls { get; private set; }

        /// <summary>How many times <see cref="AcceptAsync"/> was called, failed or not.</summary>
        public int AcceptCalls { get; private set; }

        /// <summary>How many times <see cref="RemoveAsync"/> was called, failed or not.</summary>
        public int RemoveCalls { get; private set; }

        public event Action<FakeFriend>   FriendChanged;
        public event Action<string, bool> PresenceChanged;

        /// <summary>The state of the edge to <paramref name="userId"/>, or null when there is none.</summary>
        public FakeFriendState? StateOf(string userId) => this.edges.TryGetValue(userId, out var edge) ? edge.State : null;

        /// <summary>Whether the service holds a friend edge to <paramref name="userId"/> that is online.</summary>
        public bool IsOnline(string userId) => this.edges.TryGetValue(userId, out var edge) && edge.Online;

        /// <summary>How many edges of any state the local player has.</summary>
        public int EdgeCount => this.edges.Count;

        /// <summary>Makes a user known to the server without any edge, so the local player can invite them.</summary>
        public void Know(string userId, string username) => this.directory[userId] = username;

        /// <summary>Adds an edge without raising an event: history that exists before the screen does.</summary>
        public void Seed(string userId, string username, FakeFriendState state, bool online = false)
        {
            this.directory[userId] = username;
            this.edges[userId]     = new Edge(state, online && state == FakeFriendState.Friend, DateTime.UtcNow);
        }

        /// <summary>The other user invites the local player: adds an InviteReceived edge and raises <see cref="FriendChanged"/>.</summary>
        public FakeFriend RaiseInvite(string userId, string username)
        {
            this.directory[userId] = username;
            this.edges[userId]     = new Edge(FakeFriendState.InviteReceived, false, DateTime.UtcNow);

            var friend = this.Snapshot(userId);
            this.FriendChanged?.Invoke(friend);
            return friend;
        }

        /// <summary>The other user removes the edge: it goes away and <see cref="FriendChanged"/> carries the state it had.</summary>
        public void RaiseRemoved(string userId)
        {
            var friend = this.Snapshot(userId);
            this.edges.Remove(userId);
            this.FriendChanged?.Invoke(friend);
        }

        /// <summary>A friend goes online or offline. The user must be a friend: the presence feed follows no one else.</summary>
        public void SetPresence(string userId, bool online)
        {
            if (!this.edges.TryGetValue(userId, out var edge) || edge.State != FakeFriendState.Friend)
                throw new InvalidOperationException($"'{userId}' is not a friend, so the presence feed does not follow them.");

            this.edges[userId] = new Edge(edge.State, online, edge.SinceUtc);
            this.PresenceChanged?.Invoke(userId, online);
        }

        /// <summary>The next add, accept, remove or block throws <paramref name="code"/> with <paramref name="message"/>, once. Calls queue.</summary>
        public void FailNext(FakeFriendsErrorCode code, string message) => this.failures.Enqueue((code, message));

        public Task<IReadOnlyList<FakeFriend>> ListAsync(CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<IReadOnlyList<FakeFriend>>(cancellationToken);

            IReadOnlyList<FakeFriend> list = this.edges.Keys.Select(this.Snapshot).ToList();
            return Task.FromResult(list);
        }

        public Task AddAsync(string userId, CancellationToken cancellationToken = default)
        {
            ++this.AddCalls;

            if (this.Gate(cancellationToken, out var stop)) return stop;

            if (string.IsNullOrWhiteSpace(userId)) return Fail(FakeFriendsErrorCode.InvalidArgument, "A user id is required.");
            if (!this.directory.ContainsKey(userId)) return Fail(FakeFriendsErrorCode.NotFound, $"User '{userId}' does not exist.");

            if (this.edges.TryGetValue(userId, out var edge))
            {
                switch (edge.State)
                {
                    case FakeFriendState.Friend:
                        return Fail(FakeFriendsErrorCode.Refused, "Already friends.");
                    case FakeFriendState.InviteSent:
                        return Fail(FakeFriendsErrorCode.Refused, "Invite already sent.");
                    case FakeFriendState.Blocked:
                        return Fail(FakeFriendsErrorCode.Refused, "User is blocked.");
                    case FakeFriendState.InviteReceived:
                        // Both sides invited each other: the invites meet and become a friendship.
                        this.edges[userId] = new Edge(FakeFriendState.Friend, false, DateTime.UtcNow);
                        return Task.CompletedTask;
                }
            }

            this.edges[userId] = new Edge(FakeFriendState.InviteSent, false, DateTime.UtcNow);
            return Task.CompletedTask;
        }

        public Task AcceptAsync(string userId, CancellationToken cancellationToken = default)
        {
            ++this.AcceptCalls;

            if (this.Gate(cancellationToken, out var stop)) return stop;

            if (!this.edges.TryGetValue(userId ?? string.Empty, out var edge) || edge.State != FakeFriendState.InviteReceived)
                return Fail(FakeFriendsErrorCode.NotFound, $"No pending invite from '{userId}'.");

            this.edges[userId] = new Edge(FakeFriendState.Friend, false, DateTime.UtcNow);
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string userId, CancellationToken cancellationToken = default)
        {
            ++this.RemoveCalls;

            if (this.Gate(cancellationToken, out var stop)) return stop;

            if (!this.edges.Remove(userId ?? string.Empty)) return Fail(FakeFriendsErrorCode.NotFound, $"No edge to '{userId}'.");

            return Task.CompletedTask;
        }

        public Task BlockAsync(string userId, CancellationToken cancellationToken = default)
        {
            if (this.Gate(cancellationToken, out var stop)) return stop;

            if (!this.directory.ContainsKey(userId ?? string.Empty)) return Fail(FakeFriendsErrorCode.NotFound, $"User '{userId}' does not exist.");

            this.edges[userId] = new Edge(FakeFriendState.Blocked, false, DateTime.UtcNow);
            return Task.CompletedTask;
        }

        /// <summary>True, with the task to return, when the call is cancelled or a forced failure is queued.</summary>
        private bool Gate(CancellationToken cancellationToken, out Task stop)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                stop = Task.FromCanceled(cancellationToken);
                return true;
            }

            if (this.failures.Count > 0)
            {
                var (code, message) = this.failures.Dequeue();
                stop = Fail(code, message);
                return true;
            }

            stop = null;
            return false;
        }

        private static Task Fail(FakeFriendsErrorCode code, string message) => Task.FromException(new FakeFriendsException(code, message));

        private FakeFriend Snapshot(string userId)
        {
            var edge = this.edges[userId];
            return new FakeFriend(userId, this.directory[userId], edge.State, edge.SinceUtc, edge.Online);
        }

        private readonly struct Edge
        {
            public readonly FakeFriendState State;
            public readonly bool            Online;
            public readonly DateTime        SinceUtc;

            public Edge(FakeFriendState state, bool online, DateTime sinceUtc)
            {
                this.State    = state;
                this.Online   = online;
                this.SinceUtc = sinceUtc;
            }
        }
    }
}

namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using System;
    using System.Collections.Generic;
    using global::VContainer.Unity;
    using UnityEngine;

    /// <summary>
    /// An in-memory <see cref="IChatSource"/>: per-channel history, simulated incoming messages on a
    /// timer, a local word filter and a sliding-window rate limit. No network, no backend.
    /// </summary>
    /// <remarks>
    /// <para>It is an <see cref="ITickable"/> so VContainer's player loop drives the timer. Replace the
    /// registration with a source over your own chat backend and the screen does not change.</para>
    ///
    /// <para>The limits are deliberately easy to hit: <see cref="RateLimitMessages"/> messages per
    /// <see cref="RateLimitWindowSeconds"/> seconds, and a four-word list.</para>
    /// </remarks>
    public sealed class FakeChatSource : IChatSource, ITickable
    {
        /// <summary>Messages allowed per window.</summary>
        public const int RateLimitMessages = 5;

        /// <summary>The window, in seconds.</summary>
        public const double RateLimitWindowSeconds = 10.0;

        /// <summary>The first whisper peer, so the Whisper tab has a conversation to show.</summary>
        public const string DefaultPeer = "Mira";

        private const int HistoryCap = 200;

        private static readonly string[] BannedWords = { "darn", "heck", "gosh", "badword" };

        private static readonly string[] Names = { "Tobin", "Rue", "Kestrel", "Ash", "Vale", "Brindle" };

        private static readonly string[] WhisperPeers = { DefaultPeer, "Tobin", "Rue" };

        private static readonly string[] ZoneLines =
        {
            "Anyone seen the merchant near the north gate?",
            "LFG for the crypt, need a healer.",
            "The bridge is out again.",
            "Selling iron ore, 4 gold each.",
            "What the d*** was that boss?",
        };

        private static readonly string[] PartyLines =
        {
            "Pull the left group first.",
            "Healer is low on mana.",
            "Ready check.",
            "I will take the next door.",
        };

        private static readonly string[] GuildLines =
        {
            "Guild bank has new potions.",
            "Raid tonight at 20:00.",
            "Welcome to the new recruits!",
            "Who has the crafting recipe?",
        };

        private static readonly string[] WhisperLines =
        {
            "Hey, are you free for a run?",
            "Thanks for the help earlier!",
            "Do you still have the spare key?",
        };

        private static readonly string[] ReplyLines = { "Got it.", "Sure, give me a minute.", "Ha, nice one.", "On my way." };

        private readonly SlidingWindowRateLimiter limiter = new(RateLimitMessages, RateLimitWindowSeconds);
        private readonly ChatWordFilter           filter  = new(BannedWords);
        private readonly System.Random            random  = new(7);

        private readonly Dictionary<ChatChannel, List<ChatMessage>> channelHistory = new();
        private readonly Dictionary<string, List<ChatMessage>>      whisperHistory = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<PendingReply>                         replies        = new();

        private double nextIncoming;

        public FakeChatSource()
        {
            this.channelHistory[ChatChannel.Zone]  = new List<ChatMessage>();
            this.channelHistory[ChatChannel.Party] = new List<ChatMessage>();
            this.channelHistory[ChatChannel.Guild] = new List<ChatMessage>();

            this.Append(new ChatMessage(ChatChannel.Zone, "Tobin", string.Empty, "Welcome to the fake chat. Messages arrive on a timer.", DateTime.Now, false, false));
            this.Append(new ChatMessage(ChatChannel.Party, "Rue", string.Empty, "Party chat. Try sending six messages in a row.", DateTime.Now, false, false));
            this.Append(new ChatMessage(ChatChannel.Guild, "Ash", string.Empty, "Guild chat. The word list masks darn, heck, gosh and badword.", DateTime.Now, false, false));
            this.Append(new ChatMessage(ChatChannel.Whisper, DefaultPeer, DefaultPeer, "Whisper tab: change the peer name to talk to someone else.", DateTime.Now, false, false));

            this.nextIncoming = Now + 3.0;
        }

        public string LocalName => "You";

        public string DefaultWhisperPeer => DefaultPeer;

        public event Action<ChatMessage> MessageReceived;

        private static double Now => Time.realtimeSinceStartupAsDouble;

        public IReadOnlyList<ChatMessage> GetHistory(ChatChannel channel, string whisperPeer = null)
        {
            if (channel == ChatChannel.Whisper)
            {
                var peer = (whisperPeer ?? string.Empty).Trim();
                if (peer.Length > 0 && this.whisperHistory.TryGetValue(peer, out var conversation)) return conversation;

                return Array.Empty<ChatMessage>();
            }

            return this.channelHistory[channel];
        }

        public ChatSendResult Send(ChatChannel channel, string text, string whisperPeer = null)
        {
            // Cheap checks first, and none of them spends a rate-limit slot: a refused message
            // is not a message.
            if (string.IsNullOrWhiteSpace(text)) return new ChatSendResult(ChatSendStatus.Empty);

            if (text.Length > ChatLimits.MaxMessageLength) return new ChatSendResult(ChatSendStatus.TooLong);

            var peer = (whisperPeer ?? string.Empty).Trim();

            if (channel == ChatChannel.Whisper && peer.Length == 0) return new ChatSendResult(ChatSendStatus.NoRecipient);

            if (!this.limiter.TryAcquire(Now, out var retryAfter)) return new ChatSendResult(ChatSendStatus.RateLimited, null, retryAfter);

            var masked = this.filter.Mask(text, out var wasFiltered);

            var message = new ChatMessage(
                channel,
                this.LocalName,
                channel == ChatChannel.Whisper ? peer : string.Empty,
                masked,
                DateTime.Now,
                true,
                wasFiltered);

            this.Deliver(message);

            if (channel == ChatChannel.Whisper) this.replies.Add(new PendingReply(peer, Now + 1.5 + this.random.NextDouble() * 1.5));

            return new ChatSendResult(wasFiltered ? ChatSendStatus.Filtered : ChatSendStatus.Sent, message);
        }

        public void Tick()
        {
            var now = Now;

            for (var i = this.replies.Count - 1; i >= 0; --i)
            {
                if (now < this.replies[i].Due) continue;

                var peer = this.replies[i].Peer;
                this.replies.RemoveAt(i);
                this.Deliver(new ChatMessage(ChatChannel.Whisper, peer, peer, this.Pick(ReplyLines), DateTime.Now, false, false));
            }

            if (now < this.nextIncoming) return;

            this.nextIncoming = now + 2.5 + this.random.NextDouble() * 3.5;
            this.Deliver(this.NextIncoming());
        }

        private ChatMessage NextIncoming()
        {
            // Zone is the busiest, whispers the rarest, so the unread badges move at different speeds.
            var roll = this.random.Next(10);

            if (roll < 4) return new ChatMessage(ChatChannel.Zone, this.Pick(Names), string.Empty, this.Pick(ZoneLines), DateTime.Now, false, false);
            if (roll < 6) return new ChatMessage(ChatChannel.Party, this.Pick(Names), string.Empty, this.Pick(PartyLines), DateTime.Now, false, false);
            if (roll < 8) return new ChatMessage(ChatChannel.Guild, this.Pick(Names), string.Empty, this.Pick(GuildLines), DateTime.Now, false, false);

            var peer = this.Pick(WhisperPeers);
            return new ChatMessage(ChatChannel.Whisper, peer, peer, this.Pick(WhisperLines), DateTime.Now, false, false);
        }

        private void Deliver(ChatMessage message)
        {
            this.Append(message);
            this.MessageReceived?.Invoke(message);
        }

        private void Append(ChatMessage message)
        {
            List<ChatMessage> list;

            if (message.Channel == ChatChannel.Whisper)
            {
                if (!this.whisperHistory.TryGetValue(message.Peer, out list)) this.whisperHistory[message.Peer] = list = new List<ChatMessage>();
            }
            else
            {
                list = this.channelHistory[message.Channel];
            }

            list.Add(message);
            if (list.Count > HistoryCap) list.RemoveAt(0);
        }

        private string Pick(string[] options) => options[this.random.Next(options.Length)];

        private readonly struct PendingReply
        {
            public readonly string Peer;
            public readonly double Due;

            public PendingReply(string peer, double due)
            {
                this.Peer = peer;
                this.Due  = due;
            }
        }
    }
}

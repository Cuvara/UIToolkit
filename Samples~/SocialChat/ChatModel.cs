namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using System;
    using System.Collections.Generic;

    /// <summary>The four chat channels. Whisper is one-to-one and is keyed by the peer's name.</summary>
    public enum ChatChannel
    {
        Zone,
        Party,
        Guild,
        Whisper,
    }

    /// <summary>The numbers the screen and the fake source agree on.</summary>
    public static class ChatLimits
    {
        /// <summary>
        /// The longest message a client may send, in UTF-16 code units: exactly
        /// <see cref="string.Length"/>. The same limit the real chat contract states.
        /// </summary>
        public const int MaxMessageLength = 200;

        /// <summary>The mask character a filter writes over a banned word.</summary>
        public const char MaskChar = '*';
    }

    /// <summary>One chat line. Immutable.</summary>
    public sealed class ChatMessage
    {
        public ChatMessage(ChatChannel channel, string sender, string peer, string text, DateTime time, bool isLocal, bool wasFiltered)
        {
            this.Channel     = channel;
            this.Sender      = sender ?? string.Empty;
            this.Peer        = peer ?? string.Empty;
            this.Text        = text ?? string.Empty;
            this.Time        = time;
            this.IsLocal     = isLocal;
            this.WasFiltered = wasFiltered;
        }

        public ChatChannel Channel { get; }

        /// <summary>Who wrote it. The local player's name for a message this client sent.</summary>
        public string Sender { get; }

        /// <summary>For <see cref="ChatChannel.Whisper"/>: the other side of the conversation. Empty otherwise.</summary>
        public string Peer { get; }

        /// <summary>The text as everyone sees it: already masked when it was filtered.</summary>
        public string Text { get; }

        public DateTime Time { get; }

        /// <summary>True for a message this client sent (an echo from the source, as a server would send).</summary>
        public bool IsLocal { get; }

        /// <summary>True when the filter masked part of the text.</summary>
        public bool WasFiltered { get; }
    }

    /// <summary>What happened to one <see cref="IChatSource.Send"/> call.</summary>
    public enum ChatSendStatus
    {
        /// <summary>Accepted and delivered unchanged.</summary>
        Sent,

        /// <summary>Accepted and delivered, but the filter masked part of the text.</summary>
        Filtered,

        /// <summary>Refused: too many messages in the window. See <see cref="ChatSendResult.RetryAfterSeconds"/>.</summary>
        RateLimited,

        /// <summary>Refused: longer than <see cref="ChatLimits.MaxMessageLength"/>.</summary>
        TooLong,

        /// <summary>Refused: nothing to send.</summary>
        Empty,

        /// <summary>Refused: a whisper without a peer name.</summary>
        NoRecipient,
    }

    /// <summary>The outcome of a send: a status, and when it applies, the delivered message or the wait.</summary>
    public readonly struct ChatSendResult
    {
        public ChatSendResult(ChatSendStatus status, ChatMessage delivered = null, double retryAfterSeconds = 0)
        {
            this.Status            = status;
            this.Delivered         = delivered;
            this.RetryAfterSeconds = retryAfterSeconds;
        }

        public ChatSendStatus Status { get; }

        /// <summary>The message as delivered (masked if filtered). Null when the send was refused.</summary>
        public ChatMessage Delivered { get; }

        /// <summary>Seconds until a send can succeed again. Set only for <see cref="ChatSendStatus.RateLimited"/>.</summary>
        public double RetryAfterSeconds { get; }

        /// <summary>True when the message left this client.</summary>
        public bool WasDelivered => this.Status == ChatSendStatus.Sent || this.Status == ChatSendStatus.Filtered;
    }

    /// <summary>
    /// The one seam between the chat screen and wherever messages come from.
    /// </summary>
    /// <remarks>
    /// <para>The screen knows nothing else. <see cref="FakeChatSource"/> implements it in memory; a
    /// game implements it over its own chat backend and registers it in place of the fake.</para>
    ///
    /// <para>Sent messages come back through <see cref="MessageReceived"/> as well, the way a server
    /// echoes them, so the screen has a single path that adds a line.</para>
    /// </remarks>
    public interface IChatSource
    {
        /// <summary>The name the local player sends under.</summary>
        string LocalName { get; }

        /// <summary>The initial peer to show when the Whisper tab opens. Empty when the backend has no default.</summary>
        string DefaultWhisperPeer { get; }

        /// <summary>Raised for every message to show: incoming, and the echo of a delivered send.</summary>
        event Action<ChatMessage> MessageReceived;

        /// <summary>The history of one channel, oldest first. For whispers, the conversation with <paramref name="whisperPeer"/>.</summary>
        IReadOnlyList<ChatMessage> GetHistory(ChatChannel channel, string whisperPeer = null);

        /// <summary>Validates, rate-limits, filters and delivers one message.</summary>
        ChatSendResult Send(ChatChannel channel, string text, string whisperPeer = null);
    }
}

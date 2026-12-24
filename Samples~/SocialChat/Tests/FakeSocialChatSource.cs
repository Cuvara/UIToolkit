namespace Cuvara.UIToolkit.Samples.SocialChat.Tests
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// An <see cref="IChatSource"/> over a social chat service: the piece a game writes to put its own
    /// chat backend behind the sample's screen. Here the service is the fake, so a test replaces
    /// <see cref="FakeChatSource"/> without touching the screen.
    /// </summary>
    /// <remarks>
    /// <para>It runs the client-side checks in the order Netcode's <c>ChatSendGuard</c> does (empty, too
    /// long, filter) and leaves the rate limit to the service, which reports it as a RateLimited error.
    /// Service errors map to the sample's <see cref="ChatSendStatus"/>:</para>
    /// <list type="bullet">
    /// <item><description>RateLimited: <see cref="ChatSendStatus.RateLimited"/> with the service's wait.</description></item>
    /// <item><description>NotFound: <see cref="ChatSendStatus.NoRecipient"/> (the peer does not exist).</description></item>
    /// <item><description>InvalidArgument: <see cref="ChatSendStatus.TooLong"/> or <see cref="ChatSendStatus.Empty"/>.</description></item>
    /// <item><description>Any other code (Refused, Muted, Banned, NotConnected, Timeout, Unknown):
    /// <see cref="ChatSendStatus.Empty"/>. The sample has no status for a transport failure, so this is the
    /// closest the screen can show; it is a limit of the sample, noted in the tests.</description></item>
    /// </list>
    /// <para><see cref="IChatSource.Send"/> is synchronous and the service is async. The fake completes inline,
    /// so the adapter reads the task result directly. A real adapter would track the pending send instead.</para>
    /// </remarks>
    public sealed class FakeSocialChatSource : IChatSource, IDisposable
    {
        private readonly FakeSocialChatService service;
        private readonly ChatWordFilter        filter;

        // The service echoes a send without knowing it was masked locally; the adapter remembers it for the echo.
        private bool echoWasFiltered;

        private readonly Dictionary<ChatChannel, List<ChatMessage>> channelHistory = new();
        private readonly Dictionary<string, List<ChatMessage>>      whisperHistory = new(StringComparer.OrdinalIgnoreCase);

        public FakeSocialChatSource(FakeSocialChatService service, ChatWordFilter filter = null, string defaultWhisperPeer = "Mira")
        {
            this.service            = service ?? throw new ArgumentNullException(nameof(service));
            this.filter             = filter ?? new ChatWordFilter(new[] { "darn", "heck" });
            this.DefaultWhisperPeer = defaultWhisperPeer;

            this.channelHistory[ChatChannel.Zone]  = new List<ChatMessage>();
            this.channelHistory[ChatChannel.Party] = new List<ChatMessage>();
            this.channelHistory[ChatChannel.Guild] = new List<ChatMessage>();

            this.service.MessageReceived += this.OnServiceMessage;

            // Joined before any message can arrive, so nothing is lost between boot and the first tab.
            this.service.JoinAsync(FakeSocialChatService.Zone);
            this.service.JoinAsync(FakeSocialChatService.Party);
            this.service.JoinAsync(FakeSocialChatService.Guild);
        }

        public string LocalName => this.service.LocalUsername;

        public string DefaultWhisperPeer { get; }

        public event Action<ChatMessage> MessageReceived;

        public void Dispose()
        {
            this.service.MessageReceived -= this.OnServiceMessage;
        }

        public IReadOnlyList<ChatMessage> GetHistory(ChatChannel channel, string whisperPeer = null)
        {
            if (channel != ChatChannel.Whisper) return this.channelHistory[channel];

            var peer = (whisperPeer ?? string.Empty).Trim();

            return peer.Length > 0 && this.whisperHistory.TryGetValue(peer, out var conversation)
                ? conversation
                : Array.Empty<ChatMessage>();
        }

        public ChatSendResult Send(ChatChannel channel, string text, string whisperPeer = null)
        {
            if (string.IsNullOrWhiteSpace(text)) return new ChatSendResult(ChatSendStatus.Empty);

            if (text.Length > ChatLimits.MaxMessageLength) return new ChatSendResult(ChatSendStatus.TooLong);

            var peer = (whisperPeer ?? string.Empty).Trim();

            if (channel == ChatChannel.Whisper && peer.Length == 0) return new ChatSendResult(ChatSendStatus.NoRecipient);

            var masked = this.filter.Mask(text, out var wasFiltered);

            FakeSocialChatMessage sent;

            this.echoWasFiltered = wasFiltered;

            try
            {
                // Inline: the fake completes the task before returning it.
                sent = this.service.SendAsync(ToChannelId(channel, peer), masked).GetAwaiter().GetResult();
            }
            catch (FakeSocialException error)
            {
                return this.MapFailure(error, text);
            }
            finally
            {
                this.echoWasFiltered = false;
            }

            return new ChatSendResult(wasFiltered ? ChatSendStatus.Filtered : ChatSendStatus.Sent, this.ToChatMessage(sent, wasFiltered));
        }

        private ChatSendResult MapFailure(FakeSocialException error, string text)
        {
            switch (error.Code)
            {
                case FakeSocialErrorCode.RateLimited:
                    return new ChatSendResult(ChatSendStatus.RateLimited, null, this.service.SecondsUntilNextSend);

                case FakeSocialErrorCode.NotFound:
                    return new ChatSendResult(ChatSendStatus.NoRecipient);

                case FakeSocialErrorCode.InvalidArgument:
                    return new ChatSendResult(text.Length > ChatLimits.MaxMessageLength ? ChatSendStatus.TooLong : ChatSendStatus.Empty);

                default:
                    return new ChatSendResult(ChatSendStatus.Empty);
            }
        }

        private static FakeChatChannelId ToChannelId(ChatChannel channel, string peer)
        {
            switch (channel)
            {
                case ChatChannel.Zone:  return FakeSocialChatService.Zone;
                case ChatChannel.Party: return FakeSocialChatService.Party;
                case ChatChannel.Guild: return FakeSocialChatService.Guild;
                default:                return FakeChatChannelId.Whisper(peer);
            }
        }

        private void OnServiceMessage(FakeSocialChatMessage message)
        {
            var chat = this.ToChatMessage(message, this.echoWasFiltered && message.SenderUserId == this.service.LocalUserId);

            List<ChatMessage> list;

            if (chat.Channel == ChatChannel.Whisper)
            {
                if (!this.whisperHistory.TryGetValue(chat.Peer, out list)) this.whisperHistory[chat.Peer] = list = new List<ChatMessage>();
            }
            else
            {
                list = this.channelHistory[chat.Channel];
            }

            list.Add(chat);
            this.MessageReceived?.Invoke(chat);
        }

        private ChatMessage ToChatMessage(FakeSocialChatMessage message, bool wasFiltered)
        {
            var channel = message.Channel.Kind switch
            {
                FakeChatChannelKind.Zone  => ChatChannel.Zone,
                FakeChatChannelKind.Party => ChatChannel.Party,
                FakeChatChannelKind.Guild => ChatChannel.Guild,
                _                         => ChatChannel.Whisper,
            };

            var isLocal = message.SenderUserId == this.service.LocalUserId;

            return new ChatMessage(
                channel,
                message.SenderUsername,
                message.Channel.WhisperPeer,
                message.Text,
                message.CreatedAtUtc.ToLocalTime(),
                isLocal,
                wasFiltered);
        }
    }
}

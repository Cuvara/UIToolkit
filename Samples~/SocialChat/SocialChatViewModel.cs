namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using System;
    using System.Globalization;
    using System.Threading;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.ViewModel;
    using Cysharp.Threading.Tasks;
    using Unity.Properties;
    using UnityEngine;

    // -------------------------------------------------------------------------------------
    // The chat panel's ViewModel: every piece of state and every rule the screen has. It knows
    // the source only as IChatSource and holds no UI Toolkit element, so it can be driven and
    // asserted in a plain test. SocialChatView (SocialChatScreen.cs) only binds to it.
    // -------------------------------------------------------------------------------------

    /// <summary>How the feedback line is coloured. <see cref="None"/> hides it.</summary>
    public enum ChatFeedbackKind
    {
        None,
        Info,
        Warn,
        Error,
    }

    /// <summary>One message row of the list. Immutable: a new row ViewModel is made for every history refresh.</summary>
    public sealed class ChatLineViewModel : BindableViewModel
    {
        public ChatLineViewModel(ChatMessage message)
        {
            var outgoingWhisper = message.IsLocal && message.Channel == ChatChannel.Whisper;

            this.SenderText  = outgoingWhisper ? $"{message.Sender} to {message.Peer}" : message.Sender;
            this.TimeText    = message.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            this.Text        = message.Text;
            this.IsLocal     = message.IsLocal;
            this.WasFiltered = message.WasFiltered;
        }

        [CreateProperty]
        public string SenderText { get; }

        [CreateProperty]
        public string TimeText { get; }

        [CreateProperty]
        public string Text { get; }

        public bool IsLocal { get; }

        public bool WasFiltered { get; }
    }

    /// <summary>One channel tab: its unread count and whether it is the one on screen.</summary>
    public sealed class ChatTabViewModel : BindableViewModel
    {
        private bool isActive;
        private int  unread;

        public ChatTabViewModel(ChatChannel channel)
        {
            this.Channel = channel;
        }

        public ChatChannel Channel { get; }

        [CreateProperty]
        public bool IsActive
        {
            get => this.isActive;
            set => this.Set(ref this.isActive, value, this.NotifyBadge);
        }

        public int Unread
        {
            get => this.unread;
            set => this.Set(ref this.unread, value, this.NotifyBadge);
        }

        /// <summary>A badge only exists on a tab you are not looking at.</summary>
        [CreateProperty]
        public bool HasBadge => !this.isActive && this.unread > 0;

        [CreateProperty]
        public string BadgeText
        {
            get
            {
                var shown = this.isActive ? 0 : this.unread;
                return shown > 99 ? "99+" : shown.ToString(CultureInfo.InvariantCulture);
            }
        }

        private void NotifyBadge() => this.NotifyAlso(nameof(this.HasBadge), nameof(this.BadgeText));
    }

    /// <summary>
    /// The chat screen's state: tabs, message list, input, counter, feedback line and the rate-limit cooldown.
    /// </summary>
    /// <remarks>
    /// <para><b>Feedback states.</b> Rate-limited: the source refuses, the ViewModel disables the input and Send
    /// and counts the wait down until it ends. Filtered: the source delivers the masked text and the ViewModel tells
    /// the sender. Too long: refused here, before the source is asked.</para>
    ///
    /// <para>The cooldown is a UniTask delay loop bound to <c>Lifetime</c>, so closing the screen stops it. The
    /// source subscription is released through <see cref="ScreenSubscriptions"/>. The ViewModel has no <c>Dispose</c>.</para>
    ///
    /// <para>Things only the view can do (focus the input, scroll the list) are requests: a counter property the
    /// view observes, never a call into the view.</para>
    /// </remarks>
    public sealed class SocialChatViewModel : BaseScreenViewModel
    {
        private static readonly ChatChannel[] Channels = { ChatChannel.Zone, ChatChannel.Party, ChatChannel.Guild, ChatChannel.Whisper };

        private readonly IChatSource             source;
        private readonly SocialChatThemeSwitcher themes;
        private readonly ChatTabViewModel[]      tabs = new ChatTabViewModel[4];

        private ChatChannel      active = ChatChannel.Zone;
        private string           peerName;
        private string           inputText = string.Empty;
        private string           feedbackText = string.Empty;
        private ChatFeedbackKind feedbackKind;
        private string           themeButtonText;
        private bool             coolingDown;
        private double           cooldownEnd;
        private int              focusRequest;
        private int              scrollRequest;

        public SocialChatViewModel(IChatSource source, SocialChatThemeSwitcher themes)
        {
            this.source          = source;
            this.themes          = themes;
            this.peerName        = source.DefaultWhisperPeer ?? string.Empty;
            this.themeButtonText = this.ThemeButtonLabel();

            foreach (var channel in Channels) this.tabs[(int)channel] = new ChatTabViewModel(channel);

            this.Messages        = new BindableList<ChatLineViewModel>();
            this.SelectTab       = new UICommand<ChatChannel>(this.SwitchTab);
            this.Send            = new UICommand(this.SendFromInput, () => !this.coolingDown);
            this.ToggleTheme     = new UICommand(this.OnToggleTheme);
            this.FillBannedWord  = new UICommand(() => this.FillInput("Well darn, that was a heck of a fight"));
            this.FillTooLong     = new UICommand(() => this.FillInput(new string('x', ChatLimits.MaxMessageLength + 30)));
            this.Flood           = new UICommand(this.OnFlood);
        }

        private static double Now => Time.realtimeSinceStartupAsDouble;

        // ---- Collections and commands the view binds to ----

        public BindableList<ChatLineViewModel> Messages { get; }

        public UICommand<ChatChannel> SelectTab { get; }

        public UICommand Send { get; }

        public UICommand ToggleTheme { get; }

        public UICommand FillBannedWord { get; }

        public UICommand FillTooLong { get; }

        public UICommand Flood { get; }

        public ChatTabViewModel Tab(ChatChannel channel) => this.tabs[(int)channel];

        // ---- Bindable state ----

        [CreateProperty]
        public ChatChannel ActiveChannel => this.active;

        /// <summary>The whisper conversation being viewed. Editing it switches the conversation.</summary>
        [CreateProperty]
        public string PeerName
        {
            get => this.peerName;
            set => this.Set(ref this.peerName, value ?? string.Empty, this.OnPeerChanged);
        }

        [CreateProperty]
        public string InputText
        {
            get => this.inputText;
            set => this.Set(ref this.inputText, value ?? string.Empty, () => this.NotifyAlso(nameof(this.CounterText), nameof(this.IsOverLimit)));
        }

        [CreateProperty]
        public string CounterText => $"{this.inputText.Length}/{ChatLimits.MaxMessageLength}";

        [CreateProperty]
        public bool IsOverLimit => this.inputText.Length > ChatLimits.MaxMessageLength;

        [CreateProperty]
        public string FeedbackText
        {
            get => this.feedbackText;
            private set => this.Set(ref this.feedbackText, value);
        }

        [CreateProperty]
        public ChatFeedbackKind FeedbackKind
        {
            get => this.feedbackKind;
            private set => this.Set(ref this.feedbackKind, value);
        }

        /// <summary>False while the rate limit holds the input. Bound to the input field's enabled state.</summary>
        [CreateProperty]
        public bool InputEnabled => !this.coolingDown;

        [CreateProperty]
        public string ThemeButtonText
        {
            get => this.themeButtonText;
            private set => this.Set(ref this.themeButtonText, value);
        }

        /// <summary>Raised by one each time the view should focus the input.</summary>
        [CreateProperty]
        public int FocusRequest
        {
            get => this.focusRequest;
            private set => this.Set(ref this.focusRequest, value);
        }

        /// <summary>Raised by one each time the list was refreshed and the view should scroll to the newest line.</summary>
        [CreateProperty]
        public int ScrollRequest
        {
            get => this.scrollRequest;
            private set => this.Set(ref this.scrollRequest, value);
        }

        // ---- Flow ----

        protected override UniTask OnInitializeAsync(ScreenSubscriptions subs, CancellationToken ct)
        {
            // The source. The subscription is released with the screen.
            this.source.MessageReceived += this.OnMessage;
            subs.AddAction(() => this.source.MessageReceived -= this.OnMessage);

            this.SwitchTab(ChatChannel.Zone);
            return UniTask.CompletedTask;
        }

        // ---- Tabs and list ----

        private void SwitchTab(ChatChannel channel)
        {
            this.active = channel;
            this.Notify(nameof(this.ActiveChannel));

            foreach (var tab in this.tabs) tab.IsActive = tab.Channel == channel;

            this.tabs[(int)channel].Unread = 0;
            this.RefreshList();

            // A rate-limit message belongs to the whole input, not to a tab, so it stays. Anything else is stale.
            if (!this.coolingDown) this.SetFeedback(ChatFeedbackKind.None, string.Empty);
        }

        private void OnPeerChanged()
        {
            if (this.active != ChatChannel.Whisper) return;

            // Editing the peer makes that conversation the one being viewed, so any whisper
            // accumulated for the old conversation is no longer unread.
            this.tabs[(int)ChatChannel.Whisper].Unread = 0;
            this.RefreshList();
        }

        private void RefreshList()
        {
            var history = this.source.GetHistory(this.active, this.peerName);
            var rows    = new ChatLineViewModel[history.Count];

            for (var i = 0; i < rows.Length; ++i) rows[i] = new ChatLineViewModel(history[i]);

            this.Messages.ReplaceAll(rows);
            ++this.ScrollRequest;
        }

        private void OnMessage(ChatMessage message)
        {
            if (this.IsVisible(message))
            {
                this.RefreshList();
                return;
            }

            if (message.IsLocal) return;

            ++this.tabs[(int)message.Channel].Unread;

            // Whispers from someone other than the peer on screen would otherwise be easy to miss.
            if (message.Channel == ChatChannel.Whisper && this.active == ChatChannel.Whisper && !this.coolingDown)
            {
                this.SetFeedback(ChatFeedbackKind.Info, $"New whisper from {message.Peer}. Type their name in the peer field to read it.");
            }
        }

        private bool IsVisible(ChatMessage message)
        {
            if (message.Channel != this.active) return false;

            return message.Channel != ChatChannel.Whisper
                || string.Equals(message.Peer, this.peerName.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // ---- Sending ----

        private void SendFromInput()
        {
            this.Submit(this.inputText, true);
        }

        private void FillInput(string text)
        {
            if (this.coolingDown) return;

            this.InputText = text;
            ++this.FocusRequest;
        }

        private void OnFlood()
        {
            // Six sends in a row against a limit of five per ten seconds: the last one is refused.
            for (var i = 1; i <= 6 && !this.coolingDown; ++i) this.Submit($"Flood message {i}", false);
        }

        private void Submit(string text, bool fromInput)
        {
            if (this.coolingDown) return;

            // Too long is refused here, before the source is asked: the limit is a client-side rule
            // as well as a server-side one, and a refused message costs nothing.
            if (text.Length > ChatLimits.MaxMessageLength)
            {
                this.ShowTooLong(text.Length);
                return;
            }

            var result = this.source.Send(this.active, text, this.peerName);

            switch (result.Status)
            {
                case ChatSendStatus.Sent:
                    this.AfterDelivered(fromInput);
                    this.SetFeedback(ChatFeedbackKind.None, string.Empty);
                    break;

                case ChatSendStatus.Filtered:
                    this.AfterDelivered(fromInput);
                    this.SetFeedback(
                        ChatFeedbackKind.Warn,
                        $"Message filtered: banned words were masked with {ChatLimits.MaskChar}. Everyone sees the masked text.");
                    break;

                case ChatSendStatus.RateLimited:
                    this.StartCooldown(result.RetryAfterSeconds);
                    break;

                case ChatSendStatus.TooLong:
                    this.ShowTooLong(text.Length);
                    break;

                case ChatSendStatus.NoRecipient:
                    this.SetFeedback(ChatFeedbackKind.Warn, "Whisper needs a peer name. Type one in the peer field.");
                    break;

                default:
                    this.SetFeedback(ChatFeedbackKind.Info, "Type a message first.");
                    break;
            }
        }

        private void AfterDelivered(bool fromInput)
        {
            if (fromInput) this.InputText = string.Empty;
        }

        private void ShowTooLong(int length)
        {
            this.SetFeedback(
                ChatFeedbackKind.Error,
                $"Message too long: {length}/{ChatLimits.MaxMessageLength}. Remove {length - ChatLimits.MaxMessageLength} characters to send it.");
        }

        private void SetFeedback(ChatFeedbackKind kind, string text)
        {
            this.FeedbackText = kind == ChatFeedbackKind.None ? string.Empty : text;
            this.FeedbackKind = kind;
        }

        // ---- Rate-limit cooldown ----

        private void StartCooldown(double seconds)
        {
            this.cooldownEnd = Now + seconds;
            this.SetCoolingDown(true);
            this.UpdateCooldown();

            this.CooldownLoop(this.Lifetime).Forget();
        }

        // Polled on a delay loop bound to the screen's lifetime, so closing the screen stops it.
        private async UniTaskVoid CooldownLoop(CancellationToken ct)
        {
            while (this.coolingDown)
            {
                var cancelled = await UniTask.Delay(100, ignoreTimeScale: true, cancellationToken: ct).SuppressCancellationThrow();

                if (cancelled) return;

                this.UpdateCooldown();
            }
        }

        private void UpdateCooldown()
        {
            if (!this.coolingDown) return;

            var remaining = this.cooldownEnd - Now;

            if (remaining > 0)
            {
                this.SetFeedback(
                    ChatFeedbackKind.Error,
                    $"Rate limited: wait {remaining.ToString("0.0", CultureInfo.InvariantCulture)} s before sending again.");
                return;
            }

            this.SetCoolingDown(false);
            this.SetFeedback(ChatFeedbackKind.None, string.Empty);
            ++this.FocusRequest;
        }

        private void SetCoolingDown(bool value)
        {
            if (this.coolingDown == value) return;

            this.coolingDown = value;
            this.Notify(nameof(this.InputEnabled));
            this.Send.RaiseCanExecuteChanged();
        }

        // ---- Theme ----

        private void OnToggleTheme()
        {
            this.themes.Toggle();
            this.ThemeButtonText = this.ThemeButtonLabel();
        }

        private string ThemeButtonLabel() => this.themes.IsDark ? "Light mode" : "Dark mode";
    }
}

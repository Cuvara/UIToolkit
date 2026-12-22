namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using System;
    using System.Globalization;
    using System.Threading;
    using Cuvara.UIToolkit.Collections;
    using Cuvara.UIToolkit.Core;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.View;
    using Cysharp.Threading.Tasks;
    using UnityEngine;
    using UnityEngine.UIElements;

    // -------------------------------------------------------------------------------------
    // The chat panel as a screen: a view that queries named elements, a presenter that binds
    // them to an IChatSource, and a row view/presenter pair for the message list.
    //
    // The presenter knows the source only as IChatSource. Everything the sample fakes lives
    // behind that interface; nothing in this file changes when a real backend replaces it.
    // -------------------------------------------------------------------------------------

    #region Message row

    /// <summary>One row of the message list: the elements of <c>ChatLine.uxml</c>.</summary>
    public sealed class ChatLineView : IUIToolkitItemView
    {
        public VisualElement Root   { get; }
        public VisualElement Row    { get; }
        public Label         Sender { get; }
        public Label         Time   { get; }
        public Label         Flag   { get; }
        public Label         Text   { get; }

        // The (VisualElement) constructor is the one the collection adapter calls.
        public ChatLineView(VisualElement root)
        {
            this.Root   = root;
            this.Row    = root.Q<VisualElement>("line-root");
            this.Sender = root.Q<Label>("line-sender");
            this.Time   = root.Q<Label>("line-time");
            this.Flag   = root.Q<Label>("line-flag");
            this.Text   = root.Q<Label>("line-text");
        }
    }

    public sealed class ChatLinePresenter : BaseUIToolkitItemPresenter<ChatLineView, ChatMessage>
    {
        private const string OwnClass        = "cuvara-chat-line--own";
        private const string FlagHiddenClass = "cuvara-chat-line__flag--hidden";

        public override void BindData(ChatMessage message)
        {
            // A row is recycled, so every field is written on every bind: nothing from the
            // previous message may survive.
            var outgoingWhisper = message.IsLocal && message.Channel == ChatChannel.Whisper;

            this.View.Sender.text = outgoingWhisper ? $"{message.Sender} to {message.Peer}" : message.Sender;
            this.View.Time.text   = message.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            this.View.Text.text   = message.Text;

            this.View.Row.EnableInClassList(OwnClass, message.IsLocal);
            this.View.Flag.EnableInClassList(FlagHiddenClass, !message.WasFiltered);
        }
    }

    #endregion

    #region The screen

    /// <summary>How the feedback line is coloured. <see cref="None"/> hides it.</summary>
    public enum ChatFeedbackKind
    {
        None,
        Info,
        Warn,
        Error,
    }

    public interface ISocialChatView : IUIToolkitView
    {
        Button      ThemeButton      { get; }
        Button      SendButton       { get; }
        Button      DemoFilterButton { get; }
        Button      DemoLongButton   { get; }
        Button      DemoFloodButton  { get; }
        TextField   Input            { get; }
        TextField   PeerField        { get; }
        ListView    MessageList      { get; }

        /// <summary>The tab element of one channel, the target of its click.</summary>
        VisualElement Tab(ChatChannel channel);

        /// <summary>Marks one tab active and shows the peer field only for Whisper.</summary>
        void SetActiveTab(ChatChannel channel);

        /// <summary>Shows an unread count on a tab. Zero hides the badge.</summary>
        void SetBadge(ChatChannel channel, int unread);

        /// <summary>Shows the typed length against the maximum, red when over.</summary>
        void SetCounter(int length);

        /// <summary>Shows one line of feedback under the list, or hides it for <see cref="ChatFeedbackKind.None"/>.</summary>
        void SetFeedback(ChatFeedbackKind kind, string text);

        /// <summary>Enables or disables the input and the Send button together.</summary>
        void SetInputEnabled(bool enabled);
    }

    public sealed class SocialChatView : BaseUIToolkitView, ISocialChatView
    {
        private const string ActiveTabClass     = "cuvara-chat-tab--active";
        private const string BadgeHiddenClass   = "cuvara-chat-tab__badge--hidden";
        private const string PeerRowHiddenClass = "cuvara-chat-peer-row--hidden";
        private const string FeedbackHidden     = "cuvara-chat-feedback--hidden";
        private const string CounterOverClass   = "cuvara-chat-counter--over";

        private readonly VisualElement[] tabs   = new VisualElement[4];
        private readonly Label[]         badges = new Label[4];
        private readonly VisualElement   peerRow;
        private readonly Label           counter;
        private readonly Label           feedback;

        public Button    ThemeButton      { get; }
        public Button    SendButton       { get; }
        public Button    DemoFilterButton { get; }
        public Button    DemoLongButton   { get; }
        public Button    DemoFloodButton  { get; }
        public TextField Input            { get; }
        public TextField PeerField        { get; }
        public ListView  MessageList      { get; }

        public SocialChatView(VisualTreeAsset asset) : base(asset)
        {
            this.StretchToParent();

            this.tabs[(int)ChatChannel.Zone]    = this.Root.Q<VisualElement>("tab-zone");
            this.tabs[(int)ChatChannel.Party]   = this.Root.Q<VisualElement>("tab-party");
            this.tabs[(int)ChatChannel.Guild]   = this.Root.Q<VisualElement>("tab-guild");
            this.tabs[(int)ChatChannel.Whisper] = this.Root.Q<VisualElement>("tab-whisper");

            this.badges[(int)ChatChannel.Zone]    = this.Root.Q<Label>("tab-zone-badge");
            this.badges[(int)ChatChannel.Party]   = this.Root.Q<Label>("tab-party-badge");
            this.badges[(int)ChatChannel.Guild]   = this.Root.Q<Label>("tab-guild-badge");
            this.badges[(int)ChatChannel.Whisper] = this.Root.Q<Label>("tab-whisper-badge");

            this.peerRow  = this.Root.Q<VisualElement>("peer-row");
            this.counter  = this.Root.Q<Label>("char-counter");
            this.feedback = this.Root.Q<Label>("feedback");

            this.ThemeButton      = this.Root.Q<Button>("btn-theme");
            this.SendButton       = this.Root.Q<Button>("btn-send");
            this.DemoFilterButton = this.Root.Q<Button>("demo-filter");
            this.DemoLongButton   = this.Root.Q<Button>("demo-long");
            this.DemoFloodButton  = this.Root.Q<Button>("demo-flood");
            this.Input            = this.Root.Q<TextField>("chat-input");
            this.PeerField        = this.Root.Q<TextField>("peer-field");
            this.MessageList      = this.Root.Q<ListView>("message-list");
        }

        public VisualElement Tab(ChatChannel channel) => this.tabs[(int)channel];

        public void SetActiveTab(ChatChannel channel)
        {
            for (var i = 0; i < this.tabs.Length; ++i) this.tabs[i].EnableInClassList(ActiveTabClass, i == (int)channel);

            this.peerRow.EnableInClassList(PeerRowHiddenClass, channel != ChatChannel.Whisper);
        }

        public void SetBadge(ChatChannel channel, int unread)
        {
            var badge = this.badges[(int)channel];

            badge.text = unread > 99 ? "99+" : unread.ToString(CultureInfo.InvariantCulture);
            badge.EnableInClassList(BadgeHiddenClass, unread <= 0);
        }

        public void SetCounter(int length)
        {
            this.counter.text = $"{length}/{ChatLimits.MaxMessageLength}";
            this.counter.EnableInClassList(CounterOverClass, length > ChatLimits.MaxMessageLength);
        }

        public void SetFeedback(ChatFeedbackKind kind, string text)
        {
            this.feedback.text = kind == ChatFeedbackKind.None ? string.Empty : text;
            this.feedback.EnableInClassList(FeedbackHidden, kind == ChatFeedbackKind.None);
            this.feedback.EnableInClassList("cuvara-chat-feedback--info", kind == ChatFeedbackKind.Info);
            this.feedback.EnableInClassList("cuvara-chat-feedback--warn", kind == ChatFeedbackKind.Warn);
            this.feedback.EnableInClassList("cuvara-chat-feedback--error", kind == ChatFeedbackKind.Error);
        }

        public void SetInputEnabled(bool enabled)
        {
            this.Input.SetEnabled(enabled);
            this.SendButton.SetEnabled(enabled);
        }
    }

    /// <summary>
    /// Binds the chat view to an <see cref="IChatSource"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>Feedback states.</b> Rate-limited: the source refuses, the presenter disables the input and counts
    /// the wait down until it ends. Filtered: the source delivers the masked text and the presenter tells the sender.
    /// Too long: refused here, before the source is asked.</para>
    ///
    /// <para>Everything hooked up in <see cref="OnBindAsync"/> goes through <see cref="ScreenSubscriptions"/>, so
    /// closing the screen releases the source subscription, the click handlers, the list adapter and the cooldown
    /// timer together. The presenter has no <c>Dispose</c>.</para>
    /// </remarks>
    public sealed class SocialChatPresenter : BaseUIToolkitScreenPresenter<ISocialChatView>
    {
        private static readonly ChatChannel[] Channels = { ChatChannel.Zone, ChatChannel.Party, ChatChannel.Guild, ChatChannel.Whisper };

        private readonly IChatSource                 source;
        private readonly IVisualTreeAssetLoader      loader;
        private readonly SocialChatThemeSwitcher     themes;
        private readonly int[]                       unread = new int[4];

        private UIToolkitListAdapter<ChatMessage, ChatLineView, ChatLinePresenter> adapter;
        private IVisualElementScheduledItem                                         cooldownTimer;
        private ChatChannel                                                         active = ChatChannel.Zone;
        private double                                                              cooldownEnd;
        private bool                                                                coolingDown;

        public SocialChatPresenter(IChatSource source, IVisualTreeAssetLoader loader, SocialChatThemeSwitcher themes)
        {
            this.source = source;
            this.loader = loader;
            this.themes = themes;
        }

        private static double Now => Time.realtimeSinceStartupAsDouble;

        protected override async UniTask OnBindAsync(ScreenSubscriptions subs, CancellationToken ct)
        {
            var rowTemplate = await this.loader.LoadAsync(SocialChatAssets.Line);

            ct.ThrowIfCancellationRequested();

            this.adapter = new UIToolkitListAdapter<ChatMessage, ChatLineView, ChatLinePresenter>(this.View.MessageList, rowTemplate);
            subs.Add(this.adapter);

            // Tabs. A tab is a plain element, so its click is a ClickEvent rather than Button.clicked.
            foreach (var channel in Channels)
            {
                var captured = channel;
                subs.On<ClickEvent>(this.View.Tab(captured), _ => this.SwitchTab(captured));
            }

            // Input.
            subs.On<ChangeEvent<string>>(this.View.Input, evt => this.View.SetCounter(evt.newValue?.Length ?? 0));
            subs.On<KeyDownEvent>(this.View.Input, this.OnInputKey, TrickleDown.TrickleDown);
            subs.Clicked(this.View.SendButton, this.SendFromInput);

            // The peer field decides which whisper conversation the list shows.
            this.View.PeerField.SetValueWithoutNotify(this.source.DefaultWhisperPeer ?? string.Empty);
            subs.On<ChangeEvent<string>>(this.View.PeerField, _ =>
            {
                if (this.active != ChatChannel.Whisper) return;

                // Editing the peer field makes that conversation the one being viewed, so any
                // whisper accumulated for the old conversation is no longer unread.
                this.unread[(int)ChatChannel.Whisper] = 0;
                this.RefreshBadges();
                this.RefreshList();
            });

            // Theme.
            this.View.ThemeButton.text = this.ThemeButtonText();
            subs.Clicked(this.View.ThemeButton, () =>
            {
                this.themes.Toggle();
                this.View.ThemeButton.text = this.ThemeButtonText();
            });

            // Demo buttons: each puts the screen in one feedback state on demand.
            subs.Clicked(this.View.DemoFilterButton, () => this.FillInput("Well darn, that was a heck of a fight"));
            subs.Clicked(this.View.DemoLongButton, () => this.FillInput(new string('x', ChatLimits.MaxMessageLength + 30)));
            subs.Clicked(this.View.DemoFloodButton, this.Flood);

            // The source. The subscription is released with the screen.
            this.source.MessageReceived += this.OnMessage;
            subs.AddAction(() => this.source.MessageReceived -= this.OnMessage);

            subs.AddAction(() => this.cooldownTimer?.Pause());

            this.View.SetCounter(0);
            this.SwitchTab(ChatChannel.Zone);
        }

        #region Tabs and list

        private void SwitchTab(ChatChannel channel)
        {
            this.active = channel;
            this.unread[(int)channel] = 0;

            this.View.SetActiveTab(channel);
            this.RefreshBadges();
            this.RefreshList();

            // A rate-limit message belongs to the whole input, not to a tab, so it stays. Anything else is stale.
            if (!this.coolingDown) this.View.SetFeedback(ChatFeedbackKind.None, string.Empty);
        }

        private void RefreshBadges()
        {
            foreach (var channel in Channels)
            {
                // A badge only exists on a tab you are not looking at.
                this.View.SetBadge(channel, channel == this.active ? 0 : this.unread[(int)channel]);
            }
        }

        private void RefreshList()
        {
            var history = this.source.GetHistory(this.active, this.View.PeerField.value);

            this.adapter.SetItems(history);

            // DynamicHeight rows have no height until layout runs, so scroll on the next pass.
            this.View.MessageList.schedule.Execute(() => this.View.MessageList.ScrollToItem(-1));
        }

        private void OnMessage(ChatMessage message)
        {
            if (this.IsVisible(message))
            {
                this.RefreshList();
                return;
            }

            if (message.IsLocal) return;

            ++this.unread[(int)message.Channel];
            this.RefreshBadges();

            // Whispers from someone other than the peer on screen would otherwise be easy to miss.
            if (message.Channel == ChatChannel.Whisper && this.active == ChatChannel.Whisper && !this.coolingDown)
            {
                this.View.SetFeedback(ChatFeedbackKind.Info, $"New whisper from {message.Peer}. Type their name in the peer field to read it.");
            }
        }

        private bool IsVisible(ChatMessage message)
        {
            if (message.Channel != this.active) return false;

            return message.Channel != ChatChannel.Whisper
                || string.Equals(message.Peer, (this.View.PeerField.value ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
        }

        #endregion

        #region Sending

        private void OnInputKey(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;

            evt.StopPropagation();
            this.SendFromInput();
        }

        private void SendFromInput()
        {
            this.Submit(this.View.Input.value ?? string.Empty, true);
        }

        private void FillInput(string text)
        {
            if (this.coolingDown) return;

            this.View.Input.value = text;
            this.View.Input.Focus();
        }

        private void Flood()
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

            var result = this.source.Send(this.active, text, this.View.PeerField.value);

            switch (result.Status)
            {
                case ChatSendStatus.Sent:
                    this.AfterDelivered(fromInput);
                    this.View.SetFeedback(ChatFeedbackKind.None, string.Empty);
                    break;

                case ChatSendStatus.Filtered:
                    this.AfterDelivered(fromInput);
                    this.View.SetFeedback(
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
                    this.View.SetFeedback(ChatFeedbackKind.Warn, "Whisper needs a peer name. Type one in the peer field.");
                    break;

                default:
                    this.View.SetFeedback(ChatFeedbackKind.Info, "Type a message first.");
                    break;
            }
        }

        private void AfterDelivered(bool fromInput)
        {
            if (fromInput) this.View.Input.value = string.Empty;
        }

        private void ShowTooLong(int length)
        {
            this.View.SetFeedback(
                ChatFeedbackKind.Error,
                $"Message too long: {length}/{ChatLimits.MaxMessageLength}. Remove {length - ChatLimits.MaxMessageLength} characters to send it.");
        }

        #endregion

        #region Rate-limit cooldown

        private void StartCooldown(double seconds)
        {
            this.cooldownEnd = Now + seconds;
            this.coolingDown = true;

            this.View.SetInputEnabled(false);
            this.UpdateCooldown();

            // Polled on a UI Toolkit schedule rather than an Update: the timer lives and dies with the view.
            this.cooldownTimer ??= this.View.Root.schedule.Execute(this.UpdateCooldown).Every(100);
            this.cooldownTimer.Resume();
        }

        private void UpdateCooldown()
        {
            if (!this.coolingDown) return;

            var remaining = this.cooldownEnd - Now;

            if (remaining > 0)
            {
                this.View.SetFeedback(
                    ChatFeedbackKind.Error,
                    $"Rate limited: wait {remaining.ToString("0.0", CultureInfo.InvariantCulture)} s before sending again.");
                return;
            }

            this.coolingDown = false;
            this.cooldownTimer?.Pause();

            this.View.SetFeedback(ChatFeedbackKind.None, string.Empty);
            this.View.SetInputEnabled(true);
            this.View.Input.Focus();
        }

        #endregion

        private string ThemeButtonText() => this.themes.IsDark ? "Light mode" : "Dark mode";
    }

    #endregion
}

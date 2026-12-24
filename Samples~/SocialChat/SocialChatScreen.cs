namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using System;
    using Cuvara.UIToolkit.Collections;
    using Cuvara.UIToolkit.View;
    using UnityEngine;
    using UnityEngine.UIElements;

    // -------------------------------------------------------------------------------------
    // The chat panel's views. They query named elements and declare bindings to
    // SocialChatViewModel; they hold no chat rules. Key handling and the two view-only chores
    // (focusing the input, scrolling the list) live here because they need elements.
    // -------------------------------------------------------------------------------------

    #region Message row

    /// <summary>One row of the message list: the elements of <c>ChatLine.uxml</c>.</summary>
    public sealed class ChatLineView : BaseBindableItemView<ChatLineViewModel>
    {
        private const string OwnClass        = "cuvara-chat-line--own";
        private const string FlagHiddenClass = "cuvara-chat-line__flag--hidden";

        private static VisualTreeAsset template;

        private readonly VisualElement row;
        private readonly Label         sender;
        private readonly Label         time;
        private readonly Label         flag;
        private readonly Label         text;

        // The row template comes from Resources, as the rest of the sample does: the screen's
        // view is built from one asset, so a row cannot be handed a second one.
        public ChatLineView() : base(LoadTemplate())
        {
            this.row    = this.Root.Q<VisualElement>("line-root");
            this.sender = this.Root.Q<Label>("line-sender");
            this.time   = this.Root.Q<Label>("line-time");
            this.flag   = this.Root.Q<Label>("line-flag");
            this.text   = this.Root.Q<Label>("line-text");
        }

        protected override void OnBind(ViewBindings b)
        {
            // Paths are relative to the row ViewModel; a recycled row is rebound to the next one.
            b.Text(this.sender, nameof(ChatLineViewModel.SenderText));
            b.Text(this.time,   nameof(ChatLineViewModel.TimeText));
            b.Text(this.text,   nameof(ChatLineViewModel.Text));
        }

        protected override void OnItemBound(ChatLineViewModel item)
        {
            // A row is recycled, so both classes are written on every bind: nothing from the
            // previous message may survive.
            this.row.EnableInClassList(OwnClass, item.IsLocal);
            this.flag.EnableInClassList(FlagHiddenClass, !item.WasFiltered);
        }

        private static VisualTreeAsset LoadTemplate()
        {
            if (template == null) template = Resources.Load<VisualTreeAsset>(SocialChatAssets.Line);

            return template != null
                ? template
                : throw new InvalidOperationException($"No VisualTreeAsset in Resources for key '{SocialChatAssets.Line}'.");
        }
    }

    #endregion

    #region The screen

    public sealed class SocialChatView : BaseBindableView<SocialChatViewModel>
    {
        private const string ActiveTabClass     = "cuvara-chat-tab--active";
        private const string BadgeHiddenClass   = "cuvara-chat-tab__badge--hidden";
        private const string PeerRowHiddenClass = "cuvara-chat-peer-row--hidden";
        private const string FeedbackHidden     = "cuvara-chat-feedback--hidden";
        private const string CounterOverClass   = "cuvara-chat-counter--over";

        private static readonly ChatChannel[] Channels = { ChatChannel.Zone, ChatChannel.Party, ChatChannel.Guild, ChatChannel.Whisper };

        private readonly VisualElement[] tabs   = new VisualElement[4];
        private readonly Label[]         badges = new Label[4];
        private readonly VisualElement   peerRow;
        private readonly Label           counter;
        private readonly Label           feedback;
        private readonly Button          themeButton;
        private readonly Button          sendButton;
        private readonly Button          demoFilterButton;
        private readonly Button          demoLongButton;
        private readonly Button          demoFloodButton;
        private readonly TextField       input;
        private readonly TextField       peerField;
        private readonly ListView        messageList;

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

            this.themeButton      = this.Root.Q<Button>("btn-theme");
            this.sendButton       = this.Root.Q<Button>("btn-send");
            this.demoFilterButton = this.Root.Q<Button>("demo-filter");
            this.demoLongButton   = this.Root.Q<Button>("demo-long");
            this.demoFloodButton  = this.Root.Q<Button>("demo-flood");
            this.input            = this.Root.Q<TextField>("chat-input");
            this.peerField        = this.Root.Q<TextField>("peer-field");
            this.messageList      = this.Root.Q<ListView>("message-list");
        }

        protected override void OnBind(SocialChatViewModel vm, ViewBindings b)
        {
            // Tabs. A tab is a plain element, so its click is a ClickEvent rather than Button.clicked.
            // Each tab element takes its tab ViewModel as data source, so its badge binds relative to it.
            foreach (var channel in Channels)
            {
                var captured = channel;
                var tabVm    = vm.Tab(captured);
                var tab      = this.tabs[(int)captured];
                var badge    = this.badges[(int)captured];

                tab.dataSource = tabVm;
                b.On<ClickEvent>(tab, _ => vm.SelectTab.Execute(captured));

                b.ClassToggle(tab, ActiveTabClass, tabVm, nameof(ChatTabViewModel.IsActive), () => tabVm.IsActive);
                b.Text(badge, nameof(ChatTabViewModel.BadgeText));
                b.ClassToggle(badge, BadgeHiddenClass, tabVm, nameof(ChatTabViewModel.HasBadge), () => !tabVm.HasBadge);
            }

            // The peer field decides which whisper conversation the list shows; it only exists for Whisper.
            b.Value(this.peerField, nameof(SocialChatViewModel.PeerName));
            b.ClassToggle(this.peerRow, PeerRowHiddenClass, vm, nameof(SocialChatViewModel.ActiveChannel), () => vm.ActiveChannel != ChatChannel.Whisper);

            // The message list.
            b.List(this.messageList, vm.Messages, () => new ChatLineView());

            // DynamicHeight rows have no height until layout runs, so scroll on the next pass.
            b.Observe(vm, nameof(SocialChatViewModel.ScrollRequest), () => this.messageList.schedule.Execute(() => this.messageList.ScrollToItem(-1)));

            // Input, counter and Send.
            b.Value(this.input, nameof(SocialChatViewModel.InputText));
            b.Enabled(this.input, nameof(SocialChatViewModel.InputEnabled));
            b.Text(this.counter, nameof(SocialChatViewModel.CounterText));
            b.ClassToggle(this.counter, CounterOverClass, vm, nameof(SocialChatViewModel.IsOverLimit), () => vm.IsOverLimit);
            b.Command(this.sendButton, vm.Send);
            b.On<KeyDownEvent>(this.input, evt => this.OnInputKey(evt, vm), TrickleDown.TrickleDown);

            var firstFocus = true;
            b.Observe(vm, nameof(SocialChatViewModel.FocusRequest), () =>
            {
                // The initial call only reads the current value; a request is a later change.
                if (firstFocus)
                {
                    firstFocus = false;
                    return;
                }

                this.input.Focus();
            });

            // Feedback line.
            b.Text(this.feedback, nameof(SocialChatViewModel.FeedbackText));
            b.Observe(vm, nameof(SocialChatViewModel.FeedbackKind), () =>
            {
                var kind = vm.FeedbackKind;

                this.feedback.EnableInClassList(FeedbackHidden, kind == ChatFeedbackKind.None);
                this.feedback.EnableInClassList("cuvara-chat-feedback--info", kind == ChatFeedbackKind.Info);
                this.feedback.EnableInClassList("cuvara-chat-feedback--warn", kind == ChatFeedbackKind.Warn);
                this.feedback.EnableInClassList("cuvara-chat-feedback--error", kind == ChatFeedbackKind.Error);
            });

            // Theme and the demo buttons: each demo button puts the screen in one feedback state on demand.
            b.Text(this.themeButton, nameof(SocialChatViewModel.ThemeButtonText));
            b.Command(this.themeButton, vm.ToggleTheme);
            b.Command(this.demoFilterButton, vm.FillBannedWord);
            b.Command(this.demoLongButton, vm.FillTooLong);
            b.Command(this.demoFloodButton, vm.Flood);
        }

        protected override void OnUnbind(SocialChatViewModel viewModel)
        {
            foreach (var tab in this.tabs) tab.dataSource = null;
        }

        private void OnInputKey(KeyDownEvent evt, SocialChatViewModel vm)
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;

            evt.StopPropagation();
            vm.Send.Execute();
        }
    }

    #endregion
}

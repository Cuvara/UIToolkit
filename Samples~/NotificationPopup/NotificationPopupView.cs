namespace Cuvara.UIToolkit.Samples.NotificationPopup
{
    using System;
    using Cuvara.UIToolkit.View;
    using Cuvara.UIToolkit.ViewModel;
    using Unity.Properties;
    using UnityEngine.UIElements;

    /// <summary>Which button row a <see cref="NotificationPopupView"/> shows.</summary>
    public enum NotificationType
    {
        /// <summary>One OK button.</summary>
        Close,

        /// <summary>Cancel and OK.</summary>
        Option,
    }

    /// <summary>
    /// What the popup says and what its buttons do. Plain C#: it never sees a
    /// <c>VisualElement</c>, so it can be built and driven in a test with no UI at all.
    /// </summary>
    /// <remarks>
    /// <para>The two actions arrive as callbacks and leave as commands. Whoever creates the
    /// ViewModel decides what "confirm" and "cancel" mean — quit the game, close a panel,
    /// forward to a signal bus — and the view only presses the commands.</para>
    /// </remarks>
    public sealed class NotificationPopupViewModel : BindableViewModel
    {
        private string title = string.Empty;
        private string content = string.Empty;
        private NotificationType type;

        public NotificationPopupViewModel(Action onConfirmed, Action onCancelled)
        {
            // Get-only and created here: the view binds to them as soon as it is bound.
            this.Confirm = new UICommand(onConfirmed ?? (() => { }));
            this.Cancel  = new UICommand(onCancelled ?? (() => { }));
        }

        public UICommand Confirm { get; }

        public UICommand Cancel { get; }

        [CreateProperty]
        public string Title
        {
            get => this.title;
            set => this.Set(ref this.title, value);
        }

        [CreateProperty]
        public string Content
        {
            get => this.content;
            set => this.Set(ref this.content, value);
        }

        /// <summary>Which button row is shown. Setting it updates both row flags.</summary>
        public NotificationType Type
        {
            get => this.type;
            set
            {
                if (this.Set(ref this.type, value)) this.NotifyAlso(nameof(this.ShowsCloseRow), nameof(this.ShowsOptionRow));
            }
        }

        /// <summary>True while the single-OK row is the one to show.</summary>
        [CreateProperty]
        public bool ShowsCloseRow => this.type == NotificationType.Close;

        /// <summary>True while the Cancel + OK row is the one to show.</summary>
        [CreateProperty]
        public bool ShowsOptionRow => this.type == NotificationType.Option;

        /// <summary>Sets the two texts and picks which button row is shown.</summary>
        public void SetContent(string titleText, string contentText, NotificationType notificationType)
        {
            this.Title   = titleText;
            this.Content = contentText;
            this.Type    = notificationType;
        }
    }

    /// <summary>
    /// The smallest complete MVVM screen this package can express: a UXML popup bound to a
    /// ViewModel, with no host framework involved at any point.
    /// </summary>
    /// <remarks>
    /// <para>This is a SAMPLE, and its job is to be readable rather than to be reused. Copy
    /// it into your project and change it; it is not compiled as part of the package
    /// (<c>Samples~</c> is invisible to Unity until imported through the Package Manager).</para>
    ///
    /// <para>Note what is NOT here, because that is the point of the package's shape:</para>
    /// <list type="bullet">
    /// <item>No presenter, no view interface, no C# events on the view. Values reach the
    /// elements through bindings and the buttons press commands on the
    /// <see cref="NotificationPopupViewModel"/>.</item>
    /// <item>No dependency injection and no navigator. The view is hosted by hand, so the
    /// host calls <c>Bind</c> and <c>Unbind</c> itself; inside a screen flow the navigator
    /// does it.</item>
    /// <item>No audio, no analytics, no logging. All three are host concerns and all three
    /// were dependencies in the framework this was extracted from.</item>
    /// </list>
    ///
    /// <para><b>The two button rows are toggled with <c>display</c>, not <c>visibility</c>.</b>
    /// <c>ViewBindings.Visible</c> does exactly that: a hidden element still occupies its space
    /// in the layout, so the panel would keep a gap the exact size of the row that is not
    /// showing.</para>
    /// </remarks>
    public sealed class NotificationPopupView : BaseBindableView<NotificationPopupViewModel>
    {
        private readonly Label  title;
        private readonly Label  content;
        private readonly Button okButton;
        private readonly Button okNoticeButton;
        private readonly Button cancelButton;

        private readonly VisualElement closeGroup;
        private readonly VisualElement noticeGroup;

        public NotificationPopupView(VisualTreeAsset visualTreeAsset) : base(visualTreeAsset)
        {
            // CloneTree returns a TemplateContainer with no size of its own, and a popup is
            // meant to cover the layer it is parented into.
            this.StretchToParent();

            // Queried once, in the constructor, and held. The hierarchy already exists by
            // now — CloneTree is synchronous — so there is no "wait until ready" step.
            this.title          = this.Root.Q<Label>("txt-title");
            this.content        = this.Root.Q<Label>("txt-content");
            this.okButton       = this.Root.Q<Button>("btn-ok");
            this.okNoticeButton = this.Root.Q<Button>("btn-ok-notice");
            this.cancelButton   = this.Root.Q<Button>("btn-cancel");
            this.closeGroup     = this.Root.Q<VisualElement>("close-group");
            this.noticeGroup    = this.Root.Q<VisualElement>("notice-group");
        }

        protected override void OnBind(NotificationPopupViewModel viewModel, ViewBindings bindings)
        {
            bindings.Text(this.title, nameof(NotificationPopupViewModel.Title));
            bindings.Text(this.content, nameof(NotificationPopupViewModel.Content));

            bindings.Visible(this.closeGroup, nameof(NotificationPopupViewModel.ShowsCloseRow));
            bindings.Visible(this.noticeGroup, nameof(NotificationPopupViewModel.ShowsOptionRow));

            // Both OK buttons confirm; which one is on screen is the ViewModel's Type.
            bindings.Command(this.okButton, viewModel.Confirm);
            bindings.Command(this.okNoticeButton, viewModel.Confirm);
            bindings.Command(this.cancelButton, viewModel.Cancel);
        }
    }
}

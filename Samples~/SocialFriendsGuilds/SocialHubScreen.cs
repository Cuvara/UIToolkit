namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System.Collections.Generic;
    using System.Threading;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.View;
    using Cuvara.UIToolkit.ViewModel;
    using Cysharp.Threading.Tasks;
    using Unity.Properties;
    using UnityEngine;
    using UnityEngine.UIElements;

    /// <summary>
    /// The hub screen's ViewModel: the selected tab, the theme toggle, and the three panel ViewModels it hosts.
    /// </summary>
    /// <remarks>
    /// The panel ViewModels are scoped, so each open of the hub gets fresh ones. They are plain objects the hub
    /// view hands to the panel views; the hub starts them (their source subscriptions end with the screen).
    /// </remarks>
    public sealed class SocialHubViewModel : BaseScreenViewModel
    {
        private readonly SocialFriendsGuildsThemeSwitcher themes;
        private int selectedTab;
        private string themeButtonText;

        public SocialHubViewModel(
            FriendsPanelViewModel friends,
            GuildPanelViewModel guild,
            MatchmakingViewModel matchmaking,
            SocialFriendsGuildsThemeSwitcher themes)
        {
            this.Friends = friends;
            this.Guild = guild;
            this.Matchmaking = matchmaking;
            this.themes = themes;
            this.themeButtonText = this.ThemeText();

            this.Tabs = new[] { friends.Title, guild.Title };
            this.SelectTab = new UICommand<int>(index => this.SelectedTab = index);
            this.ToggleTheme = new UICommand(() =>
            {
                this.themes.Toggle();
                this.ThemeButtonText = this.ThemeText();
            });
        }

        public FriendsPanelViewModel Friends { get; }

        public GuildPanelViewModel Guild { get; }

        public MatchmakingViewModel Matchmaking { get; }

        /// <summary>The tab titles, in order. The view builds one button and one host per entry.</summary>
        public IReadOnlyList<string> Tabs { get; }

        [CreateProperty]
        public int SelectedTab
        {
            get => this.selectedTab;
            private set => this.Set(ref this.selectedTab, value);
        }

        [CreateProperty]
        public string ThemeButtonText
        {
            get => this.themeButtonText;
            private set => this.Set(ref this.themeButtonText, value);
        }

        public UICommand<int> SelectTab { get; }

        public UICommand ToggleTheme { get; }

        protected override UniTask OnInitializeAsync(ScreenSubscriptions subs, CancellationToken ct)
        {
            this.Friends.Start(subs, ct);
            this.Guild.Start(subs, ct);
            this.Matchmaking.Start(subs, ct);
            return UniTask.CompletedTask;
        }

        private string ThemeText() => this.themes.IsDark ? "Light mode" : "Dark mode";
    }

    /// <summary>
    /// The hub view: header, tab strip, content area and dock. The panels are bound views hosted by hand: this view
    /// binds each to its ViewModel in <see cref="OnBind"/> and unbinds it with the screen.
    /// </summary>
    /// <remarks>
    /// The panel UXML is read from <c>Resources</c> directly, because a screen view is constructed from its own
    /// asset only. The sample keeps all of its assets there.
    /// </remarks>
    public sealed class SocialHubView : BaseBindableView<SocialHubViewModel>
    {
        private readonly Button themeButton;
        private readonly VisualElement tabs;
        private readonly VisualElement dock;

        private readonly FriendsPanelView friendsView;
        private readonly GuildPanelView guildView;
        private readonly MatchmakingView matchmakingView;

        private readonly List<Button> tabButtons = new();
        private readonly List<VisualElement> tabHosts = new();

        public SocialHubView(VisualTreeAsset asset) : base(asset)
        {
            this.StretchToParent();
            this.themeButton = this.Root.Q<Button>("btn-theme");
            this.tabs = this.Root.Q<VisualElement>("hub-tabs");
            var content = this.Root.Q<VisualElement>("hub-content");
            this.dock = this.Root.Q<VisualElement>("hub-dock");

            this.friendsView = new FriendsPanelView(LoadAsset(FriendsPanelView.Key));
            this.guildView = new GuildPanelView(LoadAsset(GuildPanelView.Key));
            this.matchmakingView = new MatchmakingView(LoadAsset(MatchmakingView.Key));

            // A hand-hosted view starts transparent; show each one once it is in its host.
            this.AddTab(content, "Friends", this.friendsView);
            this.AddTab(content, "Guild", this.guildView);
            this.AddHost(this.dock, this.matchmakingView);
        }

        protected override void OnBind(SocialHubViewModel vm, ViewBindings b)
        {
            b.Text(this.themeButton, nameof(SocialHubViewModel.ThemeButtonText));
            b.Command(this.themeButton, vm.ToggleTheme);

            for (var i = 0; i < this.tabButtons.Count; ++i)
            {
                var index = i;
                this.tabButtons[i].text = vm.Tabs[i];
                b.Clicked(this.tabButtons[i], () => vm.SelectTab.Execute(index));
            }

            b.Observe(vm, nameof(SocialHubViewModel.SelectedTab), () => this.ShowTab(vm.SelectedTab));

            this.friendsView.Bind(vm.Friends);
            this.guildView.Bind(vm.Guild);
            this.matchmakingView.Bind(vm.Matchmaking);
        }

        protected override void OnUnbind(SocialHubViewModel vm)
        {
            this.friendsView.Unbind();
            this.guildView.Unbind();
            this.matchmakingView.Unbind();
        }

        protected override void OnDestroyView()
        {
            this.friendsView.DestroySelf();
            this.guildView.DestroySelf();
            this.matchmakingView.DestroySelf();
        }

        private static VisualTreeAsset LoadAsset(string key)
        {
            var asset = Resources.Load<VisualTreeAsset>(key);
            if (asset == null) throw new KeyNotFoundException($"No VisualTreeAsset in Resources for key '{key}'.");
            return asset;
        }

        private void AddTab(VisualElement content, string title, BaseUIToolkitView panel)
        {
            var button = new Button { text = title };
            button.AddToClassList("cuvara-social-tab");
            this.tabs.Add(button);
            this.tabButtons.Add(button);
            this.tabHosts.Add(this.AddHost(content, panel));
        }

        private VisualElement AddHost(VisualElement parent, BaseUIToolkitView panel)
        {
            var host = new VisualElement();
            host.AddToClassList("cuvara-social-panel-host");
            parent.Add(host);

            panel.Root.style.flexGrow = 1;
            host.Add(panel.Root);
            panel.Show();
            return host;
        }

        private void ShowTab(int index)
        {
            for (var i = 0; i < this.tabHosts.Count; ++i)
            {
                this.tabHosts[i].style.display = i == index ? DisplayStyle.Flex : DisplayStyle.None;
                this.tabButtons[i].EnableInClassList("cuvara-social-tab--active", i == index);
            }
        }
    }
}

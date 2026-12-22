namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using Cuvara.UIToolkit.Core;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.View;
    using Cysharp.Threading.Tasks;
    using UnityEngine.UIElements;

    public sealed class SocialHubView : BaseUIToolkitView
    {
        public Button ThemeButton { get; }
        public VisualElement Tabs { get; }
        public VisualElement Content { get; }
        public VisualElement Dock { get; }

        public SocialHubView(VisualTreeAsset asset) : base(asset)
        {
            this.StretchToParent();
            this.ThemeButton = this.Root.Q<Button>("btn-theme");
            this.Tabs = this.Root.Q<VisualElement>("hub-tabs");
            this.Content = this.Root.Q<VisualElement>("hub-content");
            this.Dock = this.Root.Q<VisualElement>("hub-dock");
        }
    }

    public sealed class SocialHubPresenter : BaseUIToolkitScreenPresenter<SocialHubView>
    {
        private readonly IReadOnlyList<ISocialPanel> panels;
        private readonly IVisualTreeAssetLoader loader;
        private readonly SocialFriendsGuildsThemeSwitcher themes;

        public SocialHubPresenter(IReadOnlyList<ISocialPanel> panels, IVisualTreeAssetLoader loader, SocialFriendsGuildsThemeSwitcher themes)
        {
            this.panels = panels;
            this.loader = loader;
            this.themes = themes;
        }

        protected override async UniTask OnBindAsync(ScreenSubscriptions subs, CancellationToken ct)
        {
            // Register cleanup before awaiting so a failed or cancelled load releases every panel too.
            foreach (var panel in this.panels) subs.Add(panel);
            subs.AddAction(() => { this.View.Tabs.Clear(); this.View.Content.Clear(); this.View.Dock.Clear(); });
            this.View.ThemeButton.text = this.ThemeButtonText();
            subs.Clicked(this.View.ThemeButton, () =>
            {
                this.themes.Toggle();
                this.View.ThemeButton.text = this.ThemeButtonText();
            });

            var buttons = new List<Button>();
            var hosts = new List<VisualElement>();
            foreach (var panel in this.panels.Where(p => p.Slot == SocialPanelSlot.Tab).OrderBy(p => p.Order))
            {
                var button = new Button { text = panel.Title };
                button.AddToClassList("cuvara-social-tab");
                this.View.Tabs.Add(button);
                buttons.Add(button);
                var host = this.CreateHost(this.View.Content);
                hosts.Add(host);
                var index = hosts.Count - 1;
                subs.Clicked(button, () => SelectTab(index, buttons, hosts));
                await this.AttachAsync(panel, host, ct);
            }

            SelectTab(0, buttons, hosts);
            foreach (var panel in this.panels.Where(p => p.Slot == SocialPanelSlot.Dock).OrderBy(p => p.Order))
                await this.AttachAsync(panel, this.CreateHost(this.View.Dock), ct);
        }

        private VisualElement CreateHost(VisualElement parent)
        {
            var host = new VisualElement();
            host.AddToClassList("cuvara-social-panel-host");
            parent.Add(host);
            return host;
        }

        private async UniTask AttachAsync(ISocialPanel panel, VisualElement host, CancellationToken ct)
        {
            var asset = await this.loader.LoadAsync(panel.UxmlKey);
            ct.ThrowIfCancellationRequested();
            var instance = asset.Instantiate();
            instance.style.flexGrow = 1;
            host.Add(instance);
            panel.Attach(instance);
        }

        private static void SelectTab(int index, List<Button> buttons, List<VisualElement> hosts)
        {
            for (var i = 0; i < hosts.Count; ++i)
            {
                hosts[i].style.display = i == index ? DisplayStyle.Flex : DisplayStyle.None;
                buttons[i].EnableInClassList("cuvara-social-tab--active", i == index);
            }
        }

        private string ThemeButtonText() => this.themes.IsDark ? "Light mode" : "Dark mode";
    }
}

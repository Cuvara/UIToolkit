namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Threading;
    using Cuvara.UIToolkit.Core;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.Managers;
    using Cuvara.UIToolkit.VContainer;
    using Cysharp.Threading.Tasks;
    using global::VContainer;
    using global::VContainer.Unity;

    /// <summary>Composes the package screen flow and the sample's independent feature panels.</summary>
    public sealed class SocialFriendsGuildsSampleScope : LifetimeScope
    {
        protected override void Configure(IContainerBuilder builder)
        {
            builder.RegisterUIToolkit();
            builder.RegisterInstance<IVisualTreeAssetLoader>(new SocialFriendsGuildsResourcesLoader());
            builder.RegisterScreenFlow();
            builder.Register<SocialFriendsGuildsThemeSwitcher>(Lifetime.Singleton);
            builder.Register<SocialFriendsGuildsToasts>(Lifetime.Singleton).As<ISocialToasts>();
            builder.Register<SocialFriendsGuildsConfirm>(Lifetime.Singleton).As<ISocialConfirm>();
            FriendsFeature.Register(builder);
            GuildFeature.Register(builder);
            MatchmakingFeature.Register(builder);
            builder.RegisterScreen<SocialHubViewModel, SocialHubView>(SocialFriendsGuildsAssets.Screen);
            builder.RegisterEntryPoint<SocialFriendsGuildsSampleEntry>();
        }
    }

    public sealed class SocialFriendsGuildsSampleEntry : IInitializable
    {
        private readonly IScreenNavigator navigator;
        private readonly SocialFriendsGuildsThemeSwitcher themes;

        public SocialFriendsGuildsSampleEntry(IScreenNavigator navigator, SocialFriendsGuildsThemeSwitcher themes)
        {
            this.navigator = navigator;
            this.themes = themes;
        }

        public void Initialize() => this.StartAsync().Forget();

        private async UniTaskVoid StartAsync()
        {
            // UIDocument builds its root in OnEnable, whose order relative to this scope is undefined.
            await UniTask.Yield();
            this.themes.SetDark(false);
            await this.navigator.PushAsync<SocialHubViewModel>();
        }
    }

    /// <summary>Backs <see cref="ISocialConfirm"/> with the package's confirm dialog in the overlay.</summary>
    public sealed class SocialFriendsGuildsConfirm : ISocialConfirm
    {
        private readonly RootUIDocument document;

        public SocialFriendsGuildsConfirm(RootUIDocument document) { this.document = document; }

        public UniTask<bool> ConfirmAsync(string message, string accept, string cancel, CancellationToken cancellationToken) =>
            ConfirmDialog.ShowAsync(this.document.RootUIOverlayElement, message, accept, cancel, cancellationToken);
    }

    /// <summary>One lazy toast stack in the overlay, created after UIDocument has its root.</summary>
    public sealed class SocialFriendsGuildsToasts : ISocialToasts, IDisposable
    {
        private readonly RootUIDocument document;
        private ToastService service;

        public SocialFriendsGuildsToasts(RootUIDocument document) { this.document = document; }

        public void Show(string text)
        {
            this.service ??= new ToastService(this.document.RootUIOverlayElement);
            this.service.Show(text);
        }

        public void Dispose()
        {
            this.service?.Dispose();
            this.service = null;
        }
    }
}

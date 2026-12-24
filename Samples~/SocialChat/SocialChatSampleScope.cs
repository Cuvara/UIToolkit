namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using Cuvara.UIToolkit.Core;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.VContainer;
    using Cysharp.Threading.Tasks;
    using global::VContainer;
    using global::VContainer.Unity;

    // A MonoBehaviour must live in a file named after it: Unity maps one MonoScript per file by
    // file name, and a component whose class lives elsewhere loads as a missing script.

    /// <summary>The sample's composition root: the package, the loader, the fake chat source, the one screen.</summary>
    /// <remarks>
    /// <para>Built by <see cref="SocialChatSampleBootstrap"/> after it creates the document, so
    /// <c>RegisterUIToolkit</c> finds the <c>RootUIDocument</c> already in the scene. It holds no serialized
    /// field: everything it loads comes from <c>Resources</c>.</para>
    ///
    /// <para><b>To use a real backend, change one line:</b> replace <c>RegisterEntryPoint&lt;FakeChatSource&gt;()</c>
    /// with a registration of your own <see cref="IChatSource"/>.</para>
    /// </remarks>
    public sealed class SocialChatSampleScope : LifetimeScope
    {
        protected override void Configure(IContainerBuilder builder)
        {
            builder.RegisterUIToolkit();                                                 // RootUIDocument, view factory, ICuvaraThemeService
            builder.RegisterInstance<IVisualTreeAssetLoader>(new SocialChatResourcesLoader()); // key -> UXML in Resources
            builder.RegisterScreenFlow();                                                // navigator, registry, scope factory

            // The fake source is an entry point so VContainer ticks it; entry points register their
            // interfaces, which includes IChatSource.
            builder.RegisterEntryPoint<FakeChatSource>();

            builder.Register<SocialChatThemeSwitcher>(Lifetime.Singleton);

            builder.RegisterScreen<SocialChatViewModel, SocialChatView>(SocialChatAssets.Screen);

            builder.RegisterEntryPoint<SocialChatSampleEntry>();
        }
    }

    /// <summary>Applies the initial mode and opens the chat screen.</summary>
    /// <remarks>
    /// <c>IInitializable</c> plus a one-frame wait, as in the Screen Flow sample: <c>UIDocument</c> builds its
    /// root in its own <c>OnEnable</c>, whose order relative to this scope is undefined.
    /// </remarks>
    public sealed class SocialChatSampleEntry : IInitializable
    {
        private readonly IScreenNavigator         navigator;
        private readonly SocialChatThemeSwitcher  themes;

        public SocialChatSampleEntry(IScreenNavigator navigator, SocialChatThemeSwitcher themes)
        {
            this.navigator = navigator;
            this.themes    = themes;
        }

        public void Initialize()
        {
            this.StartAsync().Forget();
        }

        private async UniTaskVoid StartAsync()
        {
            await UniTask.Yield();

            this.themes.SetDark(false);

            await this.navigator.PushAsync<SocialChatViewModel>();
        }
    }
}

namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using global::VContainer;
    using global::VContainer.Unity;

    /// <summary>Registers the matchmaking queue ViewModel and its in-sample fake server.</summary>
    /// <remarks>
    /// <b>To use a real matchmaker, change one line:</b> replace <c>RegisterEntryPoint&lt;FakeMatchmakingSource&gt;()</c>
    /// with a registration of your own <see cref="IMatchmakingSource"/>, and register <see cref="IMatchmakingSampleControls"/>
    /// as a no-op (or remove the sample-only row from the widget's UXML and the outcome properties of the ViewModel).
    /// </remarks>
    public static class MatchmakingFeature
    {
        public static void Register(IContainerBuilder builder)
        {
            // An entry point so VContainer ticks the fake; entry points register their interfaces, which
            // includes IMatchmakingSource and IMatchmakingSampleControls.
            builder.RegisterEntryPoint<FakeMatchmakingSource>();

            builder.Register<MatchmakingViewModel>(Lifetime.Scoped);
        }
    }
}

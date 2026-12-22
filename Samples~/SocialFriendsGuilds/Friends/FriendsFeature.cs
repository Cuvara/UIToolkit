namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using global::VContainer;
    using global::VContainer.Unity;

    /// <summary>Registers the friends list: the in-sample fake source and the panel that shows it.</summary>
    /// <remarks>
    /// <b>To use a real backend, change one line:</b> replace <c>RegisterEntryPoint&lt;FakeFriendsSource&gt;()</c>
    /// with a registration of your own <see cref="IFriendsSource"/>. The panel does not change.
    /// </remarks>
    public static class FriendsFeature
    {
        public static void Register(IContainerBuilder builder)
        {
            // An entry point so VContainer ticks the fake; entry points register their interfaces, which includes IFriendsSource.
            builder.RegisterEntryPoint<FakeFriendsSource>();
            builder.Register<FriendsPanel>(Lifetime.Singleton).As<ISocialPanel>();
        }
    }
}

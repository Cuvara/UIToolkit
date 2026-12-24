namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using global::VContainer;

    /// <summary>
    /// Registers the guild feature. To use a real backend, replace the <see cref="FakeGuildSource"/> line with a
    /// registration of your own <see cref="IGuildSource"/>, and drop the "Play as" row from the panel UXML and its ViewModel.
    /// </summary>
    public static class GuildFeature
    {
        public static void Register(IContainerBuilder builder)
        {
            builder.Register<FakeGuildSource>(Lifetime.Singleton).As<IGuildSource>().As<IGuildSampleControls>();
            builder.Register<GuildPanelViewModel>(Lifetime.Scoped);
        }
    }
}

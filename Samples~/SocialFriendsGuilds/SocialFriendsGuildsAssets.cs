namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System.Collections.Generic;
    using Cuvara.UIToolkit.Core;
    using Cysharp.Threading.Tasks;
    using UnityEngine;
    using UnityEngine.UIElements;

    public static class SocialFriendsGuildsAssets
    {
        public const string Root = "SocialFriendsGuilds/SocialFriendsGuildsRoot";
        public const string Theme = "SocialFriendsGuilds/SocialFriendsGuildsTheme";
        public const string Light = "SocialFriendsGuilds/SocialFriendsGuildsLight";
        public const string Dark = "SocialFriendsGuilds/SocialFriendsGuildsDark";
        public const string Screen = "SocialFriendsGuilds/SocialHub";
    }

    public sealed class SocialFriendsGuildsResourcesLoader : IVisualTreeAssetLoader
    {
        public UniTask<VisualTreeAsset> LoadAsync(string key)
        {
            var asset = Resources.Load<VisualTreeAsset>(key);
            if (asset == null) throw new KeyNotFoundException($"No VisualTreeAsset in Resources for key '{key}'.");
            return UniTask.FromResult(asset);
        }
    }
}

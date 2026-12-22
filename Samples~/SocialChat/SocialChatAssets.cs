namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using System.Collections.Generic;
    using Cuvara.UIToolkit.Core;
    using Cysharp.Threading.Tasks;
    using UnityEngine;
    using UnityEngine.UIElements;

    /// <summary>
    /// The <c>Resources</c> paths of everything this sample loads. They sit under a <c>SocialChat/</c> folder
    /// because <c>Resources</c> paths are global to the project: a bare <c>ChatLine</c> could collide with a
    /// game's own asset of that name.
    /// </summary>
    public static class SocialChatAssets
    {
        public const string Root  = "SocialChat/SocialChatRoot";
        public const string Theme = "SocialChat/SocialChatTheme";
        public const string Light = "SocialChat/SocialChatLight";
        public const string Dark  = "SocialChat/SocialChatDark";

        /// <summary>The screen's UXML key, as the registration and the loader both see it.</summary>
        public const string Screen = "SocialChat/SocialChatScreen";

        /// <summary>The UXML of one message row.</summary>
        public const string Line = "SocialChat/ChatLine";
    }

    /// <summary>
    /// Resolves a key to a <see cref="VisualTreeAsset"/> in <c>Resources</c>: the whole of
    /// <see cref="IVisualTreeAssetLoader"/>, with no scene reference and no Addressables.
    /// </summary>
    public sealed class SocialChatResourcesLoader : IVisualTreeAssetLoader
    {
        public UniTask<VisualTreeAsset> LoadAsync(string key)
        {
            var asset = Resources.Load<VisualTreeAsset>(key);

            if (asset == null) throw new KeyNotFoundException($"No VisualTreeAsset in Resources for key '{key}'.");

            return UniTask.FromResult(asset);
        }
    }
}

namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using Cuvara.UIToolkit.Theme;
    using UnityEngine;
    using UnityEngine.UIElements;

    public sealed class SocialFriendsGuildsThemeSwitcher
    {
        private readonly ICuvaraThemeService theme;
        private readonly StyleSheet light;
        private readonly StyleSheet dark;

        public SocialFriendsGuildsThemeSwitcher(ICuvaraThemeService theme)
        {
            this.theme = theme ?? throw new ArgumentNullException(nameof(theme));
            this.light = Resources.Load<StyleSheet>(SocialFriendsGuildsAssets.Light);
            this.dark = Resources.Load<StyleSheet>(SocialFriendsGuildsAssets.Dark);
            if (this.light == null || this.dark == null)
                Debug.LogError("Social Friends Guilds sample: light or dark mode sheet not found in Resources.");
            this.theme.RegisterModeSheets(this.light, this.dark);
        }

        public bool IsDark { get; private set; }
        public void SetDark(bool value) { this.IsDark = value; this.theme.SetModeSheet(value ? this.dark : this.light); }
        public void Toggle() => this.SetDark(!this.IsDark);
    }
}

namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using System;
    using Cuvara.UIToolkit.Theme;
    using UnityEngine;
    using UnityEngine.UIElements;

    /// <summary>
    /// Switches the document between the sample's light and dark mode sheets.
    /// </summary>
    /// <remarks>
    /// <para>The mode sheets define <c>--cuvara-*</c> and <c>--cuvara-chat-*</c> custom properties on the
    /// document root. The screen's own sheet only reads them, so a mode switch is one
    /// <see cref="ICuvaraThemeService.SetModeSheet"/> call and nothing in the screen re-binds.</para>
    ///
    /// <para>The built-in dialog and toasts read the same <c>--cuvara-*</c> roles, so they follow the mode too.</para>
    /// </remarks>
    public sealed class SocialChatThemeSwitcher
    {
        private readonly ICuvaraThemeService theme;
        private readonly StyleSheet          light;
        private readonly StyleSheet          dark;

        public SocialChatThemeSwitcher(ICuvaraThemeService theme)
        {
            this.theme = theme ?? throw new ArgumentNullException(nameof(theme));
            this.light = Resources.Load<StyleSheet>(SocialChatAssets.Light);
            this.dark  = Resources.Load<StyleSheet>(SocialChatAssets.Dark);

            if (this.light == null || this.dark == null)
            {
                Debug.LogError($"Social Chat sample: mode sheets not found in Resources ('{SocialChatAssets.Light}', '{SocialChatAssets.Dark}').");
            }

            this.theme.RegisterModeSheets(this.light, this.dark);
        }

        /// <summary>True while the dark sheet is active.</summary>
        public bool IsDark { get; private set; }

        public void SetDark(bool value)
        {
            this.IsDark = value;
            this.theme.SetModeSheet(value ? this.dark : this.light);
        }

        public void Toggle()
        {
            this.SetDark(!this.IsDark);
        }
    }
}

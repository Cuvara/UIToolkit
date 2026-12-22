namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using Cuvara.UIToolkit.Managers;
    using UnityEngine;
    using UnityEngine.UIElements;

    /// <summary>
    /// Runs the Social Chat sample with no scene setup: add it to an empty GameObject and press Play.
    /// </summary>
    /// <remarks>
    /// <para>It builds what a scene would otherwise hold: a <see cref="PanelSettings"/> created in memory, a
    /// <see cref="UIDocument"/> over the sample's root UXML, the package's <see cref="RootUIDocument"/>, and the
    /// <see cref="SocialChatSampleScope"/> that composes the screen. All of it is created under this
    /// GameObject, so destroying it removes the sample.</para>
    ///
    /// <para>The UIDocument object is created inactive and activated once configured. Activating it later than
    /// its configuration means <c>UIDocument.OnEnable</c> sees the panel settings and the root UXML on its first
    /// run, and the scope's <c>RegisterComponentInHierarchy</c> finds a finished <see cref="RootUIDocument"/>.</para>
    ///
    /// <para>A project that uses only the Input System package needs an <c>EventSystem</c> with the Input System
    /// UI module in the scene for pointer and keyboard input to reach the panel, as with any UI Toolkit runtime UI.</para>
    /// </remarks>
    public sealed class SocialChatSampleBootstrap : MonoBehaviour
    {
        [Tooltip("Reference resolution of the created PanelSettings (scale with screen size, match width or height 0.5).")]
        [SerializeField] private Vector2Int referenceResolution = new Vector2Int(1280, 720);

        private PanelSettings panelSettings;

        private void Awake()
        {
            var rootAsset = Resources.Load<VisualTreeAsset>(SocialChatAssets.Root);

            if (rootAsset == null)
            {
                Debug.LogError($"Social Chat sample: '{SocialChatAssets.Root}' not found in Resources. Import the sample through the Package Manager and keep its Resources folder.", this);
                this.enabled = false;
                return;
            }

            this.panelSettings                     = ScriptableObject.CreateInstance<PanelSettings>();
            this.panelSettings.name                = "SocialChatPanelSettings (created)";
            this.panelSettings.scaleMode           = PanelScaleMode.ScaleWithScreenSize;
            this.panelSettings.referenceResolution = this.referenceResolution;
            this.panelSettings.screenMatchMode     = PanelScreenMatchMode.MatchWidthOrHeight;
            this.panelSettings.match               = 0.5f;
            this.panelSettings.themeStyleSheet     = Resources.Load<ThemeStyleSheet>(SocialChatAssets.Theme);

            if (this.panelSettings.themeStyleSheet == null)
            {
                Debug.LogWarning($"Social Chat sample: '{SocialChatAssets.Theme}' not found in Resources; the panel renders with no runtime theme.", this);
            }

            var uiObject = new GameObject("SocialChat UI");
            uiObject.SetActive(false);
            uiObject.transform.SetParent(this.transform, false);

            var document             = uiObject.AddComponent<UIDocument>();
            document.panelSettings   = this.panelSettings;
            document.visualTreeAsset = rootAsset;

            uiObject.AddComponent<RootUIDocument>();
            uiObject.SetActive(true);

            // The scope's Awake builds the container on AddComponent, so everything above is in place first.
            var scopeObject = new GameObject("SocialChat Scope");
            scopeObject.transform.SetParent(this.transform, false);
            scopeObject.AddComponent<SocialChatSampleScope>();
        }

        private void OnDestroy()
        {
            if (this.panelSettings != null) Destroy(this.panelSettings);
        }
    }
}

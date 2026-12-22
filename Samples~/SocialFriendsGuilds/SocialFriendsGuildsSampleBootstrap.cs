namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using Cuvara.UIToolkit.Managers;
    using UnityEngine;
    using UnityEngine.UIElements;

    public sealed class SocialFriendsGuildsSampleBootstrap : MonoBehaviour
    {
        [SerializeField] private Vector2Int referenceResolution = new Vector2Int(1280, 720);
        private PanelSettings panelSettings;

        private void Awake()
        {
            var rootAsset = Resources.Load<VisualTreeAsset>(SocialFriendsGuildsAssets.Root);
            if (rootAsset == null) { Debug.LogError($"Social Friends Guilds sample: '{SocialFriendsGuildsAssets.Root}' not found in Resources.", this); this.enabled = false; return; }
            this.panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            this.panelSettings.name = "SocialFriendsGuildsPanelSettings (created)";
            this.panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            this.panelSettings.referenceResolution = this.referenceResolution;
            this.panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            this.panelSettings.match = 0.5f;
            this.panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>(SocialFriendsGuildsAssets.Theme);
            if (this.panelSettings.themeStyleSheet == null)
                Debug.LogWarning("Social Friends Guilds sample: runtime theme not found in Resources.", this);
            var uiObject = new GameObject("SocialFriendsGuilds UI");
            uiObject.SetActive(false);
            uiObject.transform.SetParent(this.transform, false);
            var document = uiObject.AddComponent<UIDocument>();
            document.panelSettings = this.panelSettings;
            document.visualTreeAsset = rootAsset;
            uiObject.AddComponent<RootUIDocument>();
            uiObject.SetActive(true);
            var scopeObject = new GameObject("SocialFriendsGuilds Scope");
            scopeObject.transform.SetParent(this.transform, false);
            scopeObject.AddComponent<SocialFriendsGuildsSampleScope>();
        }

        private void OnDestroy() { if (this.panelSettings != null) Destroy(this.panelSettings); }
    }
}

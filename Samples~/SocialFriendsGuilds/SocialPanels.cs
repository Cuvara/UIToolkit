namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    public enum SocialPanelSlot { Tab, Dock }

    /// <summary>Attach receives the instantiated UXML, already added to its host. Dispose releases all subscriptions.</summary>
    public interface ISocialPanel : System.IDisposable
    {
        string Title { get; }
        int Order { get; }
        SocialPanelSlot Slot { get; }
        string UxmlKey { get; }
        void Attach(UnityEngine.UIElements.VisualElement root);
    }

    public static class SocialIdentity
    {
        public const string LocalUserId = "u-you";
        public const string LocalName = "You";
    }

    public interface ISocialToasts { void Show(string text); }
}

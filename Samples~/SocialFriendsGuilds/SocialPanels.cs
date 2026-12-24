namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System.Threading;
    using Cysharp.Threading.Tasks;

    public static class SocialIdentity
    {
        public const string LocalUserId = "u-you";
        public const string LocalName = "You";
    }

    /// <summary>How a ViewModel reaches the player outside its own panel. The scope backs it with one lazy toast stack.</summary>
    public interface ISocialToasts { void Show(string text); }

    /// <summary>
    /// A yes/no question. A ViewModel asks through this interface so it never touches a VisualElement; the scope
    /// backs it with the package's <c>ConfirmDialog</c> in the overlay.
    /// </summary>
    public interface ISocialConfirm
    {
        UniTask<bool> ConfirmAsync(string message, string accept, string cancel, CancellationToken cancellationToken);
    }
}

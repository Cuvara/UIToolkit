namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Cysharp.Threading.Tasks;

    /// <summary>
    /// An <see cref="IFriendsSource"/> over a friends service: the piece a game writes to put its own friends
    /// backend behind the sample's panel. Here the service is the fake, so a test replaces
    /// <see cref="FakeFriendsSource"/> without touching the panel.
    /// </summary>
    /// <remarks>
    /// <para>The panel expects a result, not an exception, for a refused request, so a service failure maps to
    /// <see cref="FriendsResult.Fail"/> with a message for the player:</para>
    /// <list type="bullet">
    /// <item><description>NotFound, Refused, InvalidArgument: the service's own message.</description></item>
    /// <item><description>RateLimited, NotConnected, Timeout, Muted, Banned, Unknown: a fixed message for the code.</description></item>
    /// </list>
    /// <para>The service raises no event for the caller's own change, so the adapter raises <see cref="Changed"/>
    /// after a successful call; <c>FriendChanged</c> and <c>PresenceChanged</c> raise it for what the other side
    /// did. <see cref="IFriendsSource"/> is async and the fake completes inline, so each call reads the task
    /// result directly. A real adapter would await the service.</para>
    /// </remarks>
    public sealed class FakeFriendsServiceSource : IFriendsSource, IDisposable
    {
        private readonly FakeFriendsService service;

        public FakeFriendsServiceSource(FakeFriendsService service)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));

            this.service.FriendChanged   += this.OnFriendChanged;
            this.service.PresenceChanged += this.OnPresenceChanged;
        }

        public event Action Changed;

        public void Dispose()
        {
            this.service.FriendChanged   -= this.OnFriendChanged;
            this.service.PresenceChanged -= this.OnPresenceChanged;
        }

        public UniTask<FriendsResult> AddAsync(string userId) => this.Run(() => this.service.AddAsync(userId));

        public UniTask<FriendsResult> AcceptAsync(string userId) => this.Run(() => this.service.AcceptAsync(userId));

        public UniTask<FriendsResult> RemoveAsync(string userId) => this.Run(() => this.service.RemoveAsync(userId));

        public UniTask<FriendsResult> BlockAsync(string userId) => this.Run(() => this.service.BlockAsync(userId));

        /// <summary>The service has no unblock call: removing a blocked edge unblocks it, as Netcode's <c>RemoveAsync</c> does.</summary>
        public UniTask<FriendsResult> UnblockAsync(string userId) => this.Run(() => this.service.RemoveAsync(userId));

        public UniTask<IReadOnlyList<FriendEntry>> ListAsync()
        {
            // Inline: the fake completes the task before returning it.
            var friends = this.service.ListAsync().GetAwaiter().GetResult();

            IReadOnlyList<FriendEntry> entries = friends
                .Select(friend => new FriendEntry(friend.UserId, string.IsNullOrEmpty(friend.Username) ? friend.UserId : friend.Username, ToState(friend.State), friend.Online))
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return UniTask.FromResult(entries);
        }

        private UniTask<FriendsResult> Run(Func<System.Threading.Tasks.Task> call)
        {
            try
            {
                call().GetAwaiter().GetResult();
            }
            catch (FakeFriendsException error)
            {
                return UniTask.FromResult(FriendsResult.Fail(Describe(error)));
            }

            this.Changed?.Invoke();
            return UniTask.FromResult(FriendsResult.Ok());
        }

        private static string Describe(FakeFriendsException error)
        {
            switch (error.Code)
            {
                case FakeFriendsErrorCode.NotFound:
                case FakeFriendsErrorCode.Refused:
                case FakeFriendsErrorCode.InvalidArgument:
                    return error.Message;
                case FakeFriendsErrorCode.RateLimited:
                    return "Too many requests. Try again in a moment.";
                case FakeFriendsErrorCode.NotConnected:
                    return "Not connected to the social service.";
                case FakeFriendsErrorCode.Timeout:
                    return "The social service did not answer in time.";
                case FakeFriendsErrorCode.Muted:
                case FakeFriendsErrorCode.Banned:
                    return "Your account cannot do that right now.";
                default:
                    return "Something went wrong.";
            }
        }

        private static FriendState ToState(FakeFriendState state)
        {
            switch (state)
            {
                case FakeFriendState.InviteSent:     return FriendState.InviteSent;
                case FakeFriendState.InviteReceived: return FriendState.InviteReceived;
                case FakeFriendState.Friend:         return FriendState.Friend;
                default:                             return FriendState.Blocked;
            }
        }

        private void OnFriendChanged(FakeFriend friend) => this.Changed?.Invoke();

        private void OnPresenceChanged(string userId, bool online) => this.Changed?.Invoke();
    }
}

namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Collections.Generic;
    using Cysharp.Threading.Tasks;

    /// <summary>One direction of a friend edge, as the local user sees it (ADR-37 decision 4).</summary>
    public enum FriendState
    {
        /// <summary>The local user invited this user and waits for an answer.</summary>
        InviteSent,

        /// <summary>This user invited the local user.</summary>
        InviteReceived,

        /// <summary>Both users accepted.</summary>
        Friend,

        /// <summary>The local user blocked this user.</summary>
        Blocked,
    }

    /// <summary>One row of the friend list.</summary>
    public readonly struct FriendEntry
    {
        public readonly string UserId;
        public readonly string Name;
        public readonly FriendState State;

        /// <summary>Presence. Only meaningful when <see cref="State"/> is <see cref="FriendState.Friend"/>.</summary>
        public readonly bool Online;

        public FriendEntry(string userId, string name, FriendState state, bool online)
        {
            this.UserId = userId;
            this.Name   = name;
            this.State  = state;
            this.Online = online;
        }
    }

    /// <summary>The outcome of one friends request: a success flag and, on failure, a message for the player.</summary>
    public readonly struct FriendsResult
    {
        public readonly bool   Success;
        public readonly string Error;

        private FriendsResult(bool success, string error)
        {
            this.Success = success;
            this.Error   = error;
        }

        public static FriendsResult Ok() => new(true, string.Empty);

        public static FriendsResult Fail(string error) => new(false, error);
    }

    /// <summary>
    /// The friends backend as the panel sees it. The shape mirrors the game's friend RPCs: every call is async
    /// and answers with a result instead of throwing for a refused request.
    /// </summary>
    /// <remarks>
    /// <c>userId</c> is whatever the player typed or the row carries: a user id or a display name. The source
    /// resolves it; the panel never interprets it.
    /// </remarks>
    public interface IFriendsSource
    {
        /// <summary>Raised on the main thread after the list changed: a request succeeded or the world moved on its own.</summary>
        event Action Changed;

        /// <summary>Sends an invite. If the target already invited the local user, the two invites meet and become a friendship.</summary>
        UniTask<FriendsResult> AddAsync(string userId);

        /// <summary>Accepts an incoming invite.</summary>
        UniTask<FriendsResult> AcceptAsync(string userId);

        /// <summary>Removes a friend, declines an incoming invite or cancels a sent one.</summary>
        UniTask<FriendsResult> RemoveAsync(string userId);

        /// <summary>Blocks a user whatever the current edge is.</summary>
        UniTask<FriendsResult> BlockAsync(string userId);

        /// <summary>Removes the blocked edge.</summary>
        UniTask<FriendsResult> UnblockAsync(string userId);

        /// <summary>A snapshot of every edge of the local user.</summary>
        UniTask<IReadOnlyList<FriendEntry>> ListAsync();
    }
}

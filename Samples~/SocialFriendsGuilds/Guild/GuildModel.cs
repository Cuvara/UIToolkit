namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Collections.Generic;
    using Cysharp.Threading.Tasks;

    /// <summary>The error strings the authoritative server returns. The fake returns exactly these.</summary>
    public static class GuildErrors
    {
        public const string PermissionDenied = "permission denied";
        public const string CannotTargetSelf = "cannot target yourself";
        public const string LastLeaderCannotLeave = "the last leader cannot leave without transferring leadership";
        public const string GuildFull = "guild is full";
        public const string NotAMember = "not a member of this guild";
        public const string UserIdRequired = "user_id is required";

        // Sample-only strings for cases the matrix does not cover.
        public const string NotInGuild = "not in a guild";
        public const string AlreadyMember = "already a member";
    }

    /// <summary>The outcome of one guild operation. <see cref="Error"/> is empty on success.</summary>
    public readonly struct GuildResult
    {
        public bool Success { get; }
        public string Error { get; }

        private GuildResult(bool success, string error)
        {
            this.Success = success;
            this.Error = error ?? string.Empty;
        }

        public static GuildResult Ok() => new GuildResult(true, string.Empty);
        public static GuildResult Fail(string error) => new GuildResult(false, error);
    }

    /// <summary>One member of the guild as the panel sees it.</summary>
    public sealed class GuildMember
    {
        public string UserId { get; }
        public string Name { get; }
        public GuildRole Role { get; }

        public GuildMember(string userId, string name, GuildRole role)
        {
            this.UserId = userId;
            this.Name = name;
            this.Role = role;
        }
    }

    /// <summary>An immutable view of the guild. When <see cref="InGuild"/> is false the other fields are empty.</summary>
    public sealed class GuildSnapshot
    {
        public bool InGuild { get; }
        public string Name { get; }
        public int MemberLimit { get; }
        public string LocalUserId { get; }
        public GuildRole LocalRole { get; }
        public IReadOnlyList<GuildMember> Members { get; }

        public GuildSnapshot(bool inGuild, string name, int memberLimit, string localUserId, GuildRole localRole, IReadOnlyList<GuildMember> members)
        {
            this.InGuild = inGuild;
            this.Name = name ?? string.Empty;
            this.MemberLimit = memberLimit;
            this.LocalUserId = localUserId ?? string.Empty;
            this.LocalRole = localRole;
            this.Members = members ?? Array.Empty<GuildMember>();
        }
    }

    /// <summary>
    /// The guild backend as the panel sees it. A real backend implements this over the Nakama group RPCs. The
    /// server checks every request again, so a refused request comes back as a failed <see cref="GuildResult"/>.
    /// </summary>
    public interface IGuildSource
    {
        /// <summary>Raised after the guild changed: a mutation succeeded, or the sample controls reset it.</summary>
        event Action Changed;

        UniTask<GuildSnapshot> GetAsync();
        UniTask<GuildResult> InviteAsync(string userId);
        UniTask<GuildResult> KickAsync(string userId);
        UniTask<GuildResult> PromoteAsync(string userId);
        UniTask<GuildResult> DemoteAsync(string userId);
        UniTask<GuildResult> LeaveAsync();
    }

    /// <summary>Sample-only controls of the in-memory guild. A real backend has no equivalent.</summary>
    public interface IGuildSampleControls
    {
        /// <summary>Rebuilds the guild so that the local player has <paramref name="role"/>, and rejoins it.</summary>
        void PlayAs(GuildRole role);

        /// <summary>Rebuilds the guild for the last "Play as" role and rejoins it.</summary>
        void Reset();
    }
}

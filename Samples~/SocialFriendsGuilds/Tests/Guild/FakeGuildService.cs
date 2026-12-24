namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests.Guild
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    // -------------------------------------------------------------------------------------
    // A fake guild service shaped like the client guild API of the Netcode package
    // (IGuildService, Guild, GuildDetails, GuildMember, GuildRole, SocialException,
    // SocialErrorCode). UIToolkit is standalone, so none of those types is referenced: the
    // SHAPE is copied, the types are not. A game that uses Netcode swaps FakeGuildService for
    // its IGuildService and keeps the adapter.
    //
    // Everything completes synchronously, so a test needs no await and no frame to see a result.
    // -------------------------------------------------------------------------------------

    /// <summary>A member's rank in a guild, in descending authority, as Netcode's <c>GuildRole</c>.</summary>
    public enum FakeGuildRole
    {
        Leader  = 0,
        Officer = 1,
        Member  = 2,
    }

    /// <summary>Why a social call failed, as Netcode's <c>SocialErrorCode</c>. A refused role check is <see cref="Refused"/>.</summary>
    public enum FakeGuildErrorCode
    {
        Unknown,
        NotConnected,
        RateLimited,
        InvalidArgument,
        Refused,
        Muted,
        Banned,
        NotFound,
        Timeout,
    }

    /// <summary>Thrown by the async members of the service on failure, as Netcode's <c>SocialException</c>.</summary>
    public sealed class FakeGuildException : Exception
    {
        public FakeGuildException(FakeGuildErrorCode code, string message) : base(message)
        {
            this.Code = code;
        }

        public FakeGuildErrorCode Code { get; }
    }

    /// <summary>A guild as the service reports it, as Netcode's <c>Guild</c>.</summary>
    public sealed class FakeGuild
    {
        public FakeGuild(string guildId, string displayName, string description, int memberCount, int maxMembers)
        {
            this.GuildId     = guildId;
            this.DisplayName = displayName;
            this.Description = description;
            this.MemberCount = memberCount;
            this.MaxMembers  = maxMembers;
        }

        public string GuildId     { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public int    MemberCount { get; }
        public int    MaxMembers  { get; }
    }

    /// <summary>One member of a guild, as Netcode's <c>GuildMember</c>.</summary>
    public sealed class FakeGuildMember
    {
        public FakeGuildMember(string userId, string username, FakeGuildRole role, bool online)
        {
            this.UserId   = userId;
            this.Username = username;
            this.Role     = role;
            this.Online   = online;
        }

        public string        UserId   { get; }
        public string        Username { get; }
        public FakeGuildRole Role     { get; }
        public bool          Online   { get; }
    }

    /// <summary>A guild with its member list, as Netcode's <c>GuildDetails</c>.</summary>
    public sealed class FakeGuildDetails
    {
        public FakeGuildDetails(FakeGuild guild, IReadOnlyList<FakeGuildMember> members)
        {
            this.Guild   = guild;
            this.Members = members;
        }

        public FakeGuild                    Guild   { get; }
        public IReadOnlyList<FakeGuildMember> Members { get; }
    }

    /// <summary>The members of Netcode's <c>IGuildService</c> this sample uses. <c>Task</c> stands in for <c>UniTask</c>.</summary>
    public interface IFakeGuildService
    {
        FakeGuild MyGuild { get; }

        event Action<FakeGuild> MyGuildChanged;

        Task InviteAsync(string userId, CancellationToken cancellationToken = default);

        Task LeaveAsync(CancellationToken cancellationToken = default);

        Task KickAsync(string userId, CancellationToken cancellationToken = default);

        Task PromoteAsync(string userId, CancellationToken cancellationToken = default);

        Task DemoteAsync(string userId, CancellationToken cancellationToken = default);

        Task<FakeGuildDetails> GetMyGuildAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// An in-memory service a test drives: it seeds the roster, sets the local user's role and makes the
    /// next change fail. It applies a change without checking the caller's role: a refusal comes only from
    /// <see cref="FailNext"/>, so the tests prove what the panel hides, not what a fake would refuse.
    /// </summary>
    public sealed class FakeGuildService : IFakeGuildService
    {
        public const string GuildId        = "guild-1";
        public const string GuildName      = "Ember Vanguard";
        public const int    MaxMembers     = 8;
        public const string LocalUserId    = "u-you";
        public const string LocalUsername  = "You";

        private readonly List<FakeGuildMember>                    members  = new();
        private readonly Queue<(FakeGuildErrorCode, string)>      failures = new();
        private          bool                                     inGuild;

        public FakeGuildService()
        {
            this.Seed(FakeGuildRole.Leader);
        }

        /// <summary>The members, in roster order.</summary>
        public IReadOnlyList<FakeGuildMember> Members => this.members;

        /// <summary>The role of the local user in the guild.</summary>
        public FakeGuildRole LocalRole => this.members.First(m => m.UserId == LocalUserId).Role;

        /// <summary>The ids passed to <see cref="KickAsync"/>, accepted or not.</summary>
        public List<string> KickCalls { get; } = new();

        /// <summary>The ids passed to <see cref="PromoteAsync"/>, accepted or not.</summary>
        public List<string> PromoteCalls { get; } = new();

        /// <summary>The ids passed to <see cref="DemoteAsync"/>, accepted or not.</summary>
        public List<string> DemoteCalls { get; } = new();

        public FakeGuild MyGuild => this.inGuild ? this.BuildGuild() : null;

        public event Action<FakeGuild> MyGuildChanged;

        /// <summary>
        /// Replaces the roster with a fixed one: the local user with <paramref name="localRole"/> and the others
        /// the test names. With no others it builds the default roster of five.
        /// </summary>
        public void Seed(FakeGuildRole localRole, params FakeGuildMember[] others)
        {
            this.members.Clear();
            this.members.Add(new FakeGuildMember(LocalUserId, LocalUsername, localRole, true));

            if (others != null && others.Length > 0)
            {
                this.members.AddRange(others);
            }
            else
            {
                if (localRole != FakeGuildRole.Leader) this.members.Add(new FakeGuildMember("u-ayla", "Ayla", FakeGuildRole.Leader, true));

                this.members.Add(new FakeGuildMember("u-brom", "Brom", FakeGuildRole.Officer, true));
                this.members.Add(new FakeGuildMember("u-cleo", "Cleo", FakeGuildRole.Officer, false));
                this.members.Add(new FakeGuildMember("u-dax", "Dax", FakeGuildRole.Member, true));
                this.members.Add(new FakeGuildMember("u-eli", "Eli", FakeGuildRole.Member, false));
            }

            this.inGuild = true;
        }

        /// <summary>Gives the local user another role in place, keeping everyone else. Raises <see cref="MyGuildChanged"/>.</summary>
        public void SetLocalRole(FakeGuildRole role)
        {
            this.Replace(LocalUserId, m => new FakeGuildMember(m.UserId, m.Username, role, m.Online));
            this.RaiseChanged();
        }

        /// <summary>The next change (invite, leave, kick, promote or demote) throws <paramref name="code"/>, once. Calls queue.</summary>
        public void FailNext(FakeGuildErrorCode code, string message = null) => this.failures.Enqueue((code, message ?? "Forced failure: " + code));

        public Task InviteAsync(string userId, CancellationToken cancellationToken = default)
        {
            if (this.TryFail(out var failed)) return failed;

            this.members.Add(new FakeGuildMember(userId, userId, FakeGuildRole.Member, false));
            this.RaiseChanged();
            return Task.CompletedTask;
        }

        public Task LeaveAsync(CancellationToken cancellationToken = default)
        {
            if (this.TryFail(out var failed)) return failed;

            this.members.RemoveAll(m => m.UserId == LocalUserId);
            this.inGuild = false;
            this.RaiseChanged();
            return Task.CompletedTask;
        }

        public Task KickAsync(string userId, CancellationToken cancellationToken = default)
        {
            this.KickCalls.Add(userId);

            if (this.TryFail(out var failed)) return failed;
            if (!this.Contains(userId)) return NotFound(userId);

            this.members.RemoveAll(m => m.UserId == userId);
            this.RaiseChanged();
            return Task.CompletedTask;
        }

        public Task PromoteAsync(string userId, CancellationToken cancellationToken = default)
        {
            this.PromoteCalls.Add(userId);

            if (this.TryFail(out var failed)) return failed;
            if (!this.Contains(userId)) return NotFound(userId);

            // Member to officer; officer to leader. Like the server, only the target changes: the caller stays a leader.
            this.Replace(userId, m => new FakeGuildMember(m.UserId, m.Username, m.Role == FakeGuildRole.Member ? FakeGuildRole.Officer : FakeGuildRole.Leader, m.Online));
            this.RaiseChanged();
            return Task.CompletedTask;
        }

        public Task DemoteAsync(string userId, CancellationToken cancellationToken = default)
        {
            this.DemoteCalls.Add(userId);

            if (this.TryFail(out var failed)) return failed;
            if (!this.Contains(userId)) return NotFound(userId);

            this.Replace(userId, m => new FakeGuildMember(m.UserId, m.Username, FakeGuildRole.Member, m.Online));
            this.RaiseChanged();
            return Task.CompletedTask;
        }

        public Task<FakeGuildDetails> GetMyGuildAsync(CancellationToken cancellationToken = default)
        {
            // Null when the caller is in no guild, as Netcode's GetMyGuildAsync.
            return Task.FromResult(this.inGuild ? new FakeGuildDetails(this.BuildGuild(), this.members.ToArray()) : null);
        }

        private static Task NotFound(string userId) =>
            Task.FromException(new FakeGuildException(FakeGuildErrorCode.NotFound, "No member " + userId + "."));

        private bool Contains(string userId) => this.members.Any(m => m.UserId == userId);

        private bool TryFail(out Task failed)
        {
            if (this.failures.Count == 0)
            {
                failed = null;
                return false;
            }

            var (code, message) = this.failures.Dequeue();
            failed = Task.FromException(new FakeGuildException(code, message));
            return true;
        }

        private void Replace(string userId, Func<FakeGuildMember, FakeGuildMember> change)
        {
            var index = this.members.FindIndex(m => m.UserId == userId);

            if (index >= 0) this.members[index] = change(this.members[index]);
        }

        private FakeGuild BuildGuild() => new FakeGuild(GuildId, GuildName, string.Empty, this.members.Count, MaxMembers);

        private void RaiseChanged() => this.MyGuildChanged?.Invoke(this.MyGuild);
    }
}

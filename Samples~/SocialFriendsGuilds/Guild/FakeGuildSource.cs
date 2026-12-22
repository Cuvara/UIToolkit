namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Cysharp.Threading.Tasks;

    /// <summary>
    /// An in-memory guild that enforces the same permission matrix and returns the same error strings as the
    /// server. It holds one guild of seven members and a limit of eight, so "guild is full" is one invite away.
    /// </summary>
    /// <remarks>
    /// <para>Default roster, you as leader: you, two officers (Brom, Cleo) and four members (Dax, Eli, Fay, Gus).
    /// "Play as" rebuilds the roster so that you hold another role, with one leader, two officers and four
    /// members at the start.</para>
    ///
    /// <para><b>Leadership transfer.</b> Promoting an officer makes that officer a leader and leaves you a leader too,
    /// as the server does (Nakama <c>GroupUsersPromote</c> on the target only). Two leaders exist afterwards.
    /// Leaders cannot act on each other. The last-leader rule counts leaders, so after a transfer you may leave.</para>
    ///
    /// <para><b>Check order.</b> Self target, then the permission matrix, then the state rules (already a member,
    /// guild full, last leader). The server's order may differ for requests that break two rules at once.</para>
    ///
    /// <para>Every operation waits a short simulated latency, then mutates, then raises <see cref="Changed"/>.</para>
    /// </remarks>
    public sealed class FakeGuildSource : IGuildSource, IGuildSampleControls
    {
        public const int MemberLimit = 8;
        public const int LatencyMs = 120;
        public const string GuildName = "Ember Vanguard";

        private sealed class Entry
        {
            public string UserId;
            public string Name;
            public GuildRole Role;
        }

        private static readonly string[] OtherIds = { "u-brom", "u-cleo", "u-dax", "u-eli", "u-fay", "u-gus" };
        private static readonly string[] OtherNames = { "Brom", "Cleo", "Dax", "Eli", "Fay", "Gus" };

        private readonly List<Entry> members = new List<Entry>();
        private GuildRole playAs = GuildRole.Leader;
        private bool inGuild;

        public event Action Changed;

        public FakeGuildSource()
        {
            this.Rebuild();
        }

        #region IGuildSampleControls

        public void PlayAs(GuildRole role)
        {
            this.playAs = role;
            this.Rebuild();
            this.Changed?.Invoke();
        }

        public void Reset()
        {
            this.Rebuild();
            this.Changed?.Invoke();
        }

        private void Rebuild()
        {
            // Roles of the six others, in OtherIds order, for each role the local player can have.
            GuildRole[] others;
            switch (this.playAs)
            {
                case GuildRole.Officer:
                    others = new[] { GuildRole.Leader, GuildRole.Officer, GuildRole.Member, GuildRole.Member, GuildRole.Member, GuildRole.Member };
                    break;
                case GuildRole.Member:
                    others = new[] { GuildRole.Leader, GuildRole.Officer, GuildRole.Officer, GuildRole.Member, GuildRole.Member, GuildRole.Member };
                    break;
                default:
                    others = new[] { GuildRole.Officer, GuildRole.Officer, GuildRole.Member, GuildRole.Member, GuildRole.Member, GuildRole.Member };
                    break;
            }

            this.members.Clear();
            this.members.Add(new Entry { UserId = SocialIdentity.LocalUserId, Name = SocialIdentity.LocalName, Role = this.playAs });
            for (var i = 0; i < OtherIds.Length; ++i)
                this.members.Add(new Entry { UserId = OtherIds[i], Name = OtherNames[i], Role = others[i] });

            this.inGuild = true;
        }

        #endregion

        #region IGuildSource

        public async UniTask<GuildSnapshot> GetAsync()
        {
            await Latency();
            return this.Snapshot();
        }

        public UniTask<GuildResult> InviteAsync(string userId) => this.RunAsync(() => this.Invite(userId));

        public UniTask<GuildResult> KickAsync(string userId) => this.RunAsync(() => this.Kick(userId));

        public UniTask<GuildResult> PromoteAsync(string userId) => this.RunAsync(() => this.Promote(userId));

        public UniTask<GuildResult> DemoteAsync(string userId) => this.RunAsync(() => this.Demote(userId));

        public UniTask<GuildResult> LeaveAsync() => this.RunAsync(this.Leave);

        private static UniTask Latency() => UniTask.Delay(LatencyMs, DelayType.Realtime);

        private async UniTask<GuildResult> RunAsync(Func<GuildResult> operation)
        {
            await Latency();
            var result = operation();
            if (result.Success) this.Changed?.Invoke();
            return result;
        }

        #endregion

        #region Operations

        private Entry Local => this.members.First(m => m.UserId == SocialIdentity.LocalUserId);

        private GuildResult Invite(string userId)
        {
            if (!this.inGuild) return GuildResult.Fail(GuildErrors.NotInGuild);

            userId = (userId ?? string.Empty).Trim();
            if (userId.Length == 0) return GuildResult.Fail(GuildErrors.UserIdRequired);
            if (userId == SocialIdentity.LocalUserId) return GuildResult.Fail(GuildErrors.CannotTargetSelf);

            // An invite has no member target yet, so the target role is ignored by the matrix.
            if (!GuildPermissions.Permitted(GuildAction.Invite, this.Local.Role, GuildRole.Member))
                return GuildResult.Fail(GuildErrors.PermissionDenied);

            if (this.members.Any(m => m.UserId == userId)) return GuildResult.Fail(GuildErrors.AlreadyMember);
            if (this.members.Count >= MemberLimit) return GuildResult.Fail(GuildErrors.GuildFull);

            // The fake lets an invited player join at once, as a member.
            this.members.Add(new Entry { UserId = userId, Name = userId, Role = GuildRole.Member });
            return GuildResult.Ok();
        }

        private GuildResult Kick(string userId)
        {
            var check = this.CheckTarget(GuildAction.Kick, userId, out var target);
            if (!check.Success) return check;

            this.members.Remove(target);
            return GuildResult.Ok();
        }

        private GuildResult Promote(string userId)
        {
            var check = this.CheckTarget(GuildAction.Promote, userId, out var target);
            if (!check.Success) return check;

            if (target.Role == GuildRole.Officer)
            {
                // Leadership transfer: like the server, only the target changes. The actor stays a leader.
                target.Role = GuildRole.Leader;
            }
            else
            {
                target.Role = GuildRole.Officer;
            }

            return GuildResult.Ok();
        }

        private GuildResult Demote(string userId)
        {
            var check = this.CheckTarget(GuildAction.Demote, userId, out var target);
            if (!check.Success) return check;

            target.Role = GuildRole.Member;
            return GuildResult.Ok();
        }

        private GuildResult Leave()
        {
            if (!this.inGuild) return GuildResult.Fail(GuildErrors.NotInGuild);

            var local = this.Local;
            if (!GuildPermissions.Permitted(GuildAction.Leave, local.Role, local.Role))
                return GuildResult.Fail(GuildErrors.PermissionDenied);

            // Same rule as the server: the only leader cannot leave while other members remain.
            if (local.Role == GuildRole.Leader && this.members.Count(m => m.Role == GuildRole.Leader) == 1 && this.members.Count > 1)
                return GuildResult.Fail(GuildErrors.LastLeaderCannotLeave);

            this.members.Remove(local);
            this.inGuild = false;
            return GuildResult.Ok();
        }

        /// <summary>Shared checks of Kick, Promote and Demote: in guild, target found, not self, matrix.</summary>
        private GuildResult CheckTarget(GuildAction action, string userId, out Entry target)
        {
            target = null;
            if (!this.inGuild) return GuildResult.Fail(GuildErrors.NotInGuild);

            target = this.members.FirstOrDefault(m => m.UserId == userId);
            if (target == null) return GuildResult.Fail(GuildErrors.NotAMember);
            if (target.UserId == SocialIdentity.LocalUserId) return GuildResult.Fail(GuildErrors.CannotTargetSelf);

            if (!GuildPermissions.Permitted(action, this.Local.Role, target.Role))
                return GuildResult.Fail(GuildErrors.PermissionDenied);

            return GuildResult.Ok();
        }

        private GuildSnapshot Snapshot()
        {
            if (!this.inGuild)
                return new GuildSnapshot(false, string.Empty, MemberLimit, SocialIdentity.LocalUserId, GuildRole.Member, Array.Empty<GuildMember>());

            var ordered = this.members
                .OrderBy(m => (int)m.Role)
                .ThenBy(m => m.Name, StringComparer.Ordinal)
                .Select(m => new GuildMember(m.UserId, m.Name, m.Role))
                .ToArray();

            return new GuildSnapshot(true, GuildName, MemberLimit, SocialIdentity.LocalUserId, this.Local.Role, ordered);
        }

        #endregion
    }
}

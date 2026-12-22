namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    /// <summary>A guild role. The numeric values are the Nakama group member states.</summary>
    public enum GuildRole
    {
        /// <summary>Nakama state 0 (superadmin).</summary>
        Leader = 0,

        /// <summary>Nakama state 1 (admin).</summary>
        Officer = 1,

        /// <summary>Nakama state 2 (member).</summary>
        Member = 2,
    }

    /// <summary>An action a guild member can ask for.</summary>
    public enum GuildAction
    {
        Invite,
        Kick,
        Promote,
        Demote,
        Leave,
    }

    /// <summary>
    /// The guild permission matrix, as a pure function of the actor's role and the target's role.
    /// </summary>
    /// <remarks>
    /// <para>This mirrors the authoritative server matrix of ADR-37 (<c>backend/nakama/guild/roles.go</c>,
    /// <c>Permitted</c>). The server stays authoritative: the UI only uses this to hide or disable buttons,
    /// and every request is checked again by the server.</para>
    ///
    /// <para><b>Matrix</b> (rows: actor, columns: target; "yes" means permitted):</para>
    /// <code>
    /// Action   Actor     target Leader   target Officer   target Member
    /// -------  --------  -------------   --------------   -------------
    /// Invite   Leader    yes             yes              yes
    /// Invite   Officer   yes             yes              yes
    /// Invite   Member    no              no               no
    /// Kick     Leader    no              yes              yes
    /// Kick     Officer   no              no               yes
    /// Kick     Member    no              no               no
    /// Promote  Leader    no              yes (to Leader)  yes (to Officer)
    /// Promote  Officer   no              no               no
    /// Promote  Member    no              no               no
    /// Demote   Leader    no              yes (to Member)  no
    /// Demote   Officer   no              no               no
    /// Demote   Member    no              no               no
    /// </code>
    ///
    /// <list type="bullet">
    /// <item><description><b>Invite</b>: leader and officer. The target role is ignored: an invite has no member
    /// target yet.</description></item>
    /// <item><description><b>Kick</b>: a leader kicks an officer or a member. An officer kicks a member only.
    /// Nobody kicks a leader. A member kicks nobody.</description></item>
    /// <item><description><b>Promote</b>: leader only. A member becomes an officer. An officer becomes the leader,
    /// which is a leadership transfer: the server only promotes the target (Nakama <c>GroupUsersPromote</c>), so the
    /// caller stays a leader and the guild then has two leaders. Leaders cannot act on each other, and the old
    /// leader may leave afterwards. A leader target is refused.</description></item>
    /// <item><description><b>Demote</b>: leader only, on an officer (to member).</description></item>
    /// <item><description><b>Leave</b>: anyone may leave as far as roles go, so this returns <c>true</c> for every
    /// role pair. The one state-dependent refusal is not a role rule: the last leader (the only leader) cannot
    /// leave while other members remain ("transfer leadership first"). The server and the fake enforce it from the
    /// member list.</description></item>
    /// </list>
    ///
    /// <para><b>Self target.</b> Invite, Kick, Promote and Demote on yourself are refused by the server, and a
    /// pure role function cannot see identity. The caller checks "is this row me" before asking, and the fake
    /// checks it too ("cannot target yourself").</para>
    /// </remarks>
    public static class GuildPermissions
    {
        /// <summary>Whether <paramref name="actor"/> may do <paramref name="action"/> to a member with role <paramref name="target"/>.</summary>
        public static bool Permitted(GuildAction action, GuildRole actor, GuildRole target)
        {
            // Like the server, refuse any role outside the three valid ones.
            if (!IsValid(actor) || !IsValid(target)) return false;

            switch (action)
            {
                case GuildAction.Invite:
                    return actor == GuildRole.Leader || actor == GuildRole.Officer;

                case GuildAction.Kick:
                    if (target == GuildRole.Leader) return false;
                    if (actor == GuildRole.Leader) return true;
                    return actor == GuildRole.Officer && target == GuildRole.Member;

                case GuildAction.Promote:
                    return actor == GuildRole.Leader && (target == GuildRole.Member || target == GuildRole.Officer);

                case GuildAction.Demote:
                    return actor == GuildRole.Leader && target == GuildRole.Officer;

                case GuildAction.Leave:
                    return true;

                default:
                    return false;
            }
        }

        private static bool IsValid(GuildRole role) =>
            role == GuildRole.Leader || role == GuildRole.Officer || role == GuildRole.Member;
    }
}

namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Threading;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.ViewModel;
    using Cysharp.Threading.Tasks;
    using Unity.Properties;

    /// <summary>
    /// The state and actions of the guild tab: members with role badges, an invite field, role-gated Promote /
    /// Demote / Kick commands and Leave.
    /// </summary>
    /// <remarks>
    /// <para>Every permission-gated command takes its <c>CanExecute</c> from <see cref="GuildPermissions.Permitted"/>
    /// for the local role and the row's role, and is never executable on your own row. The view shows a button only
    /// while its command can execute. This is a convenience: the server checks every request again and its error
    /// comes back as a toast.</para>
    ///
    /// <para>The "Play as" commands are sample-only. They rebuild the fake guild with you in another role, so a
    /// viewer can watch the buttons change.</para>
    /// </remarks>
    public sealed class GuildPanelViewModel : BindableViewModel
    {
        private readonly IGuildSource source;
        private readonly IGuildSampleControls controls;
        private readonly ISocialToasts toasts;
        private readonly ISocialConfirm confirm;

        private CancellationToken lifetime;
        private GuildSnapshot current;
        private bool busy;
        private int refreshVersion;

        private bool inGuild;
        private string guildName = string.Empty;
        private string countText = string.Empty;
        private bool canInvite;
        private bool canLeave;
        private GuildRole localRole = GuildRole.Member;
        private string inviteName = string.Empty;
        private IReadOnlyList<GuildMemberViewModel> members = Array.Empty<GuildMemberViewModel>();

        public GuildPanelViewModel(IGuildSource source, IGuildSampleControls controls, ISocialToasts toasts, ISocialConfirm confirm)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.controls = controls ?? throw new ArgumentNullException(nameof(controls));
            this.toasts = toasts ?? throw new ArgumentNullException(nameof(toasts));
            this.confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));

            this.Invite = new UICommand(this.InviteFromField, () => this.canInvite);
            this.Leave = new UICommand(() => this.LeaveAsync().Forget(), () => this.canLeave);
            this.Rejoin = new UICommand(this.controls.Reset);
            this.PlayAsLeader = new UICommand(() => this.controls.PlayAs(GuildRole.Leader));
            this.PlayAsOfficer = new UICommand(() => this.controls.PlayAs(GuildRole.Officer));
            this.PlayAsMember = new UICommand(() => this.controls.PlayAs(GuildRole.Member));
        }

        public string Title => "Guild";

        [CreateProperty]
        public bool InGuild => this.inGuild;

        [CreateProperty]
        public string GuildName => this.guildName;

        [CreateProperty]
        public string CountText => this.countText;

        /// <summary>The invite field. Two-way: the view writes what the player types.</summary>
        [CreateProperty]
        public string InviteName
        {
            get => this.inviteName;
            set => this.Set(ref this.inviteName, value ?? string.Empty);
        }

        /// <summary>One row ViewModel per member, leader first. Replaced on every refresh.</summary>
        [CreateProperty]
        public IReadOnlyList<GuildMemberViewModel> Members => this.members;

        [CreateProperty]
        public bool IsLeaderRole => this.inGuild && this.localRole == GuildRole.Leader;

        [CreateProperty]
        public bool IsOfficerRole => this.inGuild && this.localRole == GuildRole.Officer;

        [CreateProperty]
        public bool IsMemberRole => this.inGuild && this.localRole == GuildRole.Member;

        public UICommand Invite { get; }

        public UICommand Leave { get; }

        public UICommand Rejoin { get; }

        public UICommand PlayAsLeader { get; }

        public UICommand PlayAsOfficer { get; }

        public UICommand PlayAsMember { get; }

        /// <summary>Subscribes to the source and loads the guild. The subscription ends with <paramref name="subscriptions"/>.</summary>
        public void Start(ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            this.lifetime = cancellationToken;
            this.busy = false;

            this.source.Changed += this.OnChanged;
            subscriptions.AddAction(() => this.source.Changed -= this.OnChanged);

            this.RefreshAsync().Forget();
        }

        private bool Alive => !this.lifetime.IsCancellationRequested;

        private void OnChanged() => this.RefreshAsync().Forget();

        private async UniTaskVoid RefreshAsync()
        {
            var version = ++this.refreshVersion;

            var snapshot = await this.source.GetAsync();

            // A newer refresh or the end of the screen overtook this one.
            if (!this.Alive || version != this.refreshVersion) return;

            this.current = snapshot;
            this.Apply(snapshot);
        }

        private void Apply(GuildSnapshot snapshot)
        {
            this.inGuild = snapshot.InGuild;
            this.localRole = snapshot.LocalRole;
            this.NotifyAlso(nameof(this.InGuild), nameof(this.IsLeaderRole), nameof(this.IsOfficerRole), nameof(this.IsMemberRole));

            if (!snapshot.InGuild)
            {
                this.members = Array.Empty<GuildMemberViewModel>();
                this.Notify(nameof(this.Members));
                return;
            }

            this.Set(ref this.guildName, snapshot.Name, nameof(this.GuildName));
            this.Set(ref this.countText,
                string.Format(CultureInfo.InvariantCulture, "{0}/{1} members", snapshot.Members.Count, snapshot.MemberLimit),
                nameof(this.CountText));

            this.canInvite = GuildPermissions.Permitted(GuildAction.Invite, snapshot.LocalRole, GuildRole.Member);
            this.canLeave = GuildPermissions.Permitted(GuildAction.Leave, snapshot.LocalRole, snapshot.LocalRole);
            this.Notify(nameof(this.CanInvite));
            this.Invite.RaiseCanExecuteChanged();
            this.Leave.RaiseCanExecuteChanged();

            var rows = new List<GuildMemberViewModel>(snapshot.Members.Count);
            for (var i = 0; i < snapshot.Members.Count; ++i)
                rows.Add(new GuildMemberViewModel(snapshot, snapshot.Members[i], i, this));

            this.members = rows;
            this.Notify(nameof(this.Members));
        }

        /// <summary>Whether the local role may invite. The invite row is shown only while this is true.</summary>
        [CreateProperty]
        public bool CanInvite => this.canInvite;

        /// <summary>Whether the leave command can run for the local role.</summary>
        [CreateProperty]
        public bool CanLeave => this.canLeave;

        private void InviteFromField()
        {
            var userId = this.inviteName.Trim();
            this.RunAsync(() => this.source.InviteAsync(userId), "Invited " + userId + ".", () => this.InviteName = string.Empty).Forget();
        }

        private async UniTaskVoid LeaveAsync()
        {
            if (this.busy || this.current == null || !this.Alive) return;

            var confirmed = await this.confirm.ConfirmAsync("Leave " + this.current.Name + "?", "Leave", "Stay", this.lifetime);
            if (!this.Alive || !confirmed) return;

            await this.RunAsync(() => this.source.LeaveAsync(), "You left the guild.");
        }

        // The row ViewModels call these; the panel owns the single in-flight request.
        internal UniTask PromoteAsync(GuildMember member)
        {
            var text = member.Role == GuildRole.Officer ? member.Name + " is now a leader." : member.Name + " is now an officer.";
            return this.RunAsync(() => this.source.PromoteAsync(member.UserId), text);
        }

        internal UniTask DemoteAsync(GuildMember member) =>
            this.RunAsync(() => this.source.DemoteAsync(member.UserId), member.Name + " is now a member.");

        internal UniTask KickAsync(GuildMember member) =>
            this.RunAsync(() => this.source.KickAsync(member.UserId), member.Name + " was kicked.");

        private async UniTask RunAsync(Func<UniTask<GuildResult>> operation, string successText, Action onSuccess = null)
        {
            if (this.busy || !this.Alive) return;

            this.busy = true;
            try
            {
                var result = await operation();
                if (!this.Alive) return;

                if (!result.Success) this.toasts.Show(result.Error);
                else
                {
                    onSuccess?.Invoke();
                    this.toasts.Show(successText);
                }
            }
            finally
            {
                if (this.Alive) this.busy = false;
            }
        }
    }

    /// <summary>
    /// One member row. Its commands are executable exactly when <see cref="GuildPermissions"/> allows the action for
    /// the local role and this member's role, and never on the local user's own row.
    /// </summary>
    public sealed class GuildMemberViewModel
    {
        internal GuildMemberViewModel(GuildSnapshot snapshot, GuildMember member, int index, GuildPanelViewModel owner)
        {
            this.IsYou = member.UserId == snapshot.LocalUserId;
            this.DisplayName = this.IsYou ? member.Name + " (you)" : member.Name;
            this.RoleText = RoleLabel(member.Role);
            this.IsAlternate = index % 2 == 1;
            this.PromoteTooltip = member.Role == GuildRole.Officer ? "Make " + member.Name + " a leader." : string.Empty;

            // Never offered on your own row: the server refuses a self target.
            var promote = !this.IsYou && GuildPermissions.Permitted(GuildAction.Promote, snapshot.LocalRole, member.Role);
            var demote = !this.IsYou && GuildPermissions.Permitted(GuildAction.Demote, snapshot.LocalRole, member.Role);
            var kick = !this.IsYou && GuildPermissions.Permitted(GuildAction.Kick, snapshot.LocalRole, member.Role);

            this.Promote = new UICommand(() => owner.PromoteAsync(member).Forget(), () => promote);
            this.Demote = new UICommand(() => owner.DemoteAsync(member).Forget(), () => demote);
            this.Kick = new UICommand(() => owner.KickAsync(member).Forget(), () => kick);
        }

        public bool IsYou { get; }

        public string DisplayName { get; }

        public string RoleText { get; }

        public bool IsAlternate { get; }

        public string PromoteTooltip { get; }

        public UICommand Promote { get; }

        public UICommand Demote { get; }

        public UICommand Kick { get; }

        private static string RoleLabel(GuildRole role)
        {
            switch (role)
            {
                case GuildRole.Leader: return "Leader";
                case GuildRole.Officer: return "Officer";
                default: return "Member";
            }
        }
    }
}

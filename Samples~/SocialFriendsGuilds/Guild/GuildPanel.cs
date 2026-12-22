namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Globalization;
    using System.Threading;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.Managers;
    using Cysharp.Threading.Tasks;
    using UnityEngine.UIElements;

    /// <summary>
    /// The guild tab: members with role badges, an invite field, role-gated Promote / Demote / Kick buttons and Leave.
    /// </summary>
    /// <remarks>
    /// <para>Buttons are shown only when <see cref="GuildPermissions.Permitted"/> allows the action for the local role
    /// and the row's role, and never on your own row. This is a convenience: the server checks every request again
    /// and its error comes back as a toast.</para>
    ///
    /// <para>The "Play as" row is sample-only. It rebuilds the fake guild with you in another role, so a viewer can
    /// watch the buttons change.</para>
    /// </remarks>
    public sealed class GuildPanel : ISocialPanel
    {
        public const string Key = "SocialFriendsGuilds/Guild/GuildPanel";

        private const string HiddenClass = "cuvara-social-guild-hidden";
        private const string PlayActiveClass = "cuvara-social-guild-play--active";

        private readonly IGuildSource source;
        private readonly IGuildSampleControls controls;
        private readonly ISocialToasts toasts;
        private readonly RootUIDocument document;

        private ScreenSubscriptions subs;
        private CancellationTokenSource cts;
        private GuildSnapshot current;
        private bool busy;
        private int refreshVersion;

        private VisualElement body;
        private VisualElement empty;
        private Label nameLabel;
        private Label countLabel;
        private VisualElement inviteRow;
        private TextField inviteField;
        private Button inviteButton;
        private VisualElement memberList;
        private Button leaveButton;
        private Button rejoinButton;
        private readonly Button[] playButtons = new Button[3];

        public GuildPanel(IGuildSource source, IGuildSampleControls controls, ISocialToasts toasts, RootUIDocument document)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.controls = controls ?? throw new ArgumentNullException(nameof(controls));
            this.toasts = toasts ?? throw new ArgumentNullException(nameof(toasts));
            this.document = document ?? throw new ArgumentNullException(nameof(document));
        }

        public string Title => "Guild";
        public int Order => 1;
        public SocialPanelSlot Slot => SocialPanelSlot.Tab;
        public string UxmlKey => Key;

        public void Attach(VisualElement root)
        {
            this.Dispose();

            this.subs = new ScreenSubscriptions();
            this.cts = new CancellationTokenSource();

            this.body = root.Q<VisualElement>("guild-body");
            this.empty = root.Q<VisualElement>("guild-empty");
            this.nameLabel = root.Q<Label>("guild-name");
            this.countLabel = root.Q<Label>("guild-count");
            this.inviteRow = root.Q<VisualElement>("invite-row");
            this.inviteField = root.Q<TextField>("invite-field");
            this.inviteButton = root.Q<Button>("btn-invite");
            this.memberList = root.Q<VisualElement>("member-list");
            this.leaveButton = root.Q<Button>("btn-leave");
            this.rejoinButton = root.Q<Button>("btn-rejoin");
            this.playButtons[(int)GuildRole.Leader] = root.Q<Button>("play-leader");
            this.playButtons[(int)GuildRole.Officer] = root.Q<Button>("play-officer");
            this.playButtons[(int)GuildRole.Member] = root.Q<Button>("play-member");

            this.subs.Clicked(this.inviteButton, this.InviteFromField);
            this.subs.On<KeyDownEvent>(this.inviteField, this.OnInviteKey, TrickleDown.TrickleDown);
            this.subs.Clicked(this.leaveButton, () => this.LeaveAsync().Forget());
            this.subs.Clicked(this.rejoinButton, this.controls.Reset);
            foreach (var role in new[] { GuildRole.Leader, GuildRole.Officer, GuildRole.Member })
            {
                var captured = role;
                this.subs.Clicked(this.playButtons[(int)captured], () => this.controls.PlayAs(captured));
            }

            this.source.Changed += this.OnChanged;
            this.subs.AddAction(() => this.source.Changed -= this.OnChanged);

            this.RefreshAsync().Forget();
        }

        public void Dispose()
        {
            this.subs?.Dispose();
            this.subs = null;

            if (this.cts != null)
            {
                this.cts.Cancel();
                this.cts.Dispose();
                this.cts = null;
            }

            this.busy = false;
        }

        #region Refresh and render

        private void OnChanged() => this.RefreshAsync().Forget();

        private async UniTaskVoid RefreshAsync()
        {
            var ct = this.cts?.Token ?? CancellationToken.None;
            var version = ++this.refreshVersion;

            var snapshot = await this.source.GetAsync();

            // A newer refresh or a dispose overtook this one.
            if (ct.IsCancellationRequested || version != this.refreshVersion) return;

            this.current = snapshot;
            this.Render(snapshot);
        }

        private void Render(GuildSnapshot snapshot)
        {
            this.body.EnableInClassList(HiddenClass, !snapshot.InGuild);
            this.empty.EnableInClassList(HiddenClass, snapshot.InGuild);

            for (var i = 0; i < this.playButtons.Length; ++i)
                this.playButtons[i].EnableInClassList(PlayActiveClass, snapshot.InGuild && i == (int)snapshot.LocalRole);

            this.memberList.Clear();
            if (!snapshot.InGuild) return;

            this.nameLabel.text = snapshot.Name;
            this.countLabel.text = string.Format(CultureInfo.InvariantCulture, "{0}/{1} members", snapshot.Members.Count, snapshot.MemberLimit);

            var canInvite = GuildPermissions.Permitted(GuildAction.Invite, snapshot.LocalRole, GuildRole.Member);
            this.inviteRow.EnableInClassList(HiddenClass, !canInvite);
            this.leaveButton.SetEnabled(GuildPermissions.Permitted(GuildAction.Leave, snapshot.LocalRole, snapshot.LocalRole));

            for (var i = 0; i < snapshot.Members.Count; ++i)
                this.memberList.Add(this.BuildRow(snapshot, snapshot.Members[i], i));
        }

        private VisualElement BuildRow(GuildSnapshot snapshot, GuildMember member, int index)
        {
            var isYou = member.UserId == snapshot.LocalUserId;

            var row = new VisualElement();
            row.AddToClassList("cuvara-social-guild-row");
            row.EnableInClassList("cuvara-social-guild-row--alt", index % 2 == 1);
            row.EnableInClassList("cuvara-social-guild-row--you", isYou);

            var name = new Label(isYou ? member.Name + " (you)" : member.Name);
            name.AddToClassList("cuvara-social-guild-member-name");
            row.Add(name);

            var badge = new Label(RoleText(member.Role));
            badge.AddToClassList("cuvara-social-guild-role");
            badge.AddToClassList("cuvara-social-guild-role--" + RoleText(member.Role).ToLowerInvariant());
            row.Add(badge);

            var actions = new VisualElement();
            actions.AddToClassList("cuvara-social-guild-actions");
            row.Add(actions);

            // Never offered on your own row: the server refuses a self target.
            if (!isYou)
            {
                if (GuildPermissions.Permitted(GuildAction.Promote, snapshot.LocalRole, member.Role))
                {
                    var promote = this.ActionButton(actions, "Promote", false, () => this.RunAsync(() => this.source.PromoteAsync(member.UserId), this.PromoteText(member)).Forget());
                    promote.name = "btn-promote";
                    if (member.Role == GuildRole.Officer) promote.tooltip = "Transfer leadership: you become an officer.";
                }

                if (GuildPermissions.Permitted(GuildAction.Demote, snapshot.LocalRole, member.Role))
                    this.ActionButton(actions, "Demote", false, () => this.RunAsync(() => this.source.DemoteAsync(member.UserId), member.Name + " is now a member.").Forget()).name = "btn-demote";

                if (GuildPermissions.Permitted(GuildAction.Kick, snapshot.LocalRole, member.Role))
                    this.ActionButton(actions, "Kick", true, () => this.RunAsync(() => this.source.KickAsync(member.UserId), member.Name + " was kicked.").Forget()).name = "btn-kick";
            }

            return row;
        }

        private Button ActionButton(VisualElement parent, string text, bool danger, Action onClick)
        {
            // The row is rebuilt on every render, so the handler dies with the button.
            var button = new Button(onClick) { text = text };
            button.AddToClassList("cuvara-social-guild-action");
            button.EnableInClassList("cuvara-social-guild-action--danger", danger);
            parent.Add(button);
            return button;
        }

        private string PromoteText(GuildMember member) =>
            member.Role == GuildRole.Officer
                ? member.Name + " is now the leader. You are an officer."
                : member.Name + " is now an officer.";

        private static string RoleText(GuildRole role)
        {
            switch (role)
            {
                case GuildRole.Leader: return "Leader";
                case GuildRole.Officer: return "Officer";
                default: return "Member";
            }
        }

        #endregion

        #region Actions

        private void OnInviteKey(KeyDownEvent evt)
        {
            if (evt.keyCode != UnityEngine.KeyCode.Return && evt.keyCode != UnityEngine.KeyCode.KeypadEnter) return;

            evt.StopPropagation();
            this.InviteFromField();
        }

        private void InviteFromField()
        {
            var userId = (this.inviteField.value ?? string.Empty).Trim();
            this.RunAsync(() => this.source.InviteAsync(userId), "Invited " + userId + ".", () => this.inviteField.SetValueWithoutNotify(string.Empty)).Forget();
        }

        private async UniTaskVoid LeaveAsync()
        {
            if (this.busy || this.current == null || this.cts == null) return;

            var ct = this.cts.Token;
            var confirmed = await ConfirmDialog.ShowAsync(
                this.document.RootUIOverlayElement,
                "Leave " + this.current.Name + "?",
                "Leave",
                "Stay",
                ct);

            if (ct.IsCancellationRequested || !confirmed) return;

            await this.RunAsync(() => this.source.LeaveAsync(), "You left the guild.");
        }

        private async UniTask RunAsync(Func<UniTask<GuildResult>> operation, string successText, Action onSuccess = null)
        {
            if (this.busy || this.cts == null) return;

            var ct = this.cts.Token;
            this.busy = true;
            try
            {
                var result = await operation();
                if (ct.IsCancellationRequested) return;

                if (!result.Success) this.toasts.Show(result.Error);
                else
                {
                    onSuccess?.Invoke();
                    this.toasts.Show(successText);
                }
            }
            finally
            {
                if (!ct.IsCancellationRequested) this.busy = false;
            }
        }

        #endregion
    }
}

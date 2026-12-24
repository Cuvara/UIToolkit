namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using Cuvara.UIToolkit.View;
    using Cuvara.UIToolkit.ViewModel;
    using UnityEngine;
    using UnityEngine.UIElements;

    /// <summary>
    /// The guild tab view: members with role badges, an invite field and Leave. It binds to
    /// <see cref="GuildPanelViewModel"/> and shows a row button only while the row's command can execute.
    /// </summary>
    public sealed class GuildPanelView : BaseBindableView<GuildPanelViewModel>
    {
        /// <summary>The key of the panel's UXML under <c>Resources</c>.</summary>
        public const string Key = "SocialFriendsGuilds/Guild/GuildPanel";

        private const string HiddenClass = "cuvara-social-guild-hidden";
        private const string PlayActiveClass = "cuvara-social-guild-play--active";

        private readonly VisualElement body;
        private readonly VisualElement empty;
        private readonly Label nameLabel;
        private readonly Label countLabel;
        private readonly VisualElement inviteRow;
        private readonly TextField inviteField;
        private readonly Button inviteButton;
        private readonly VisualElement memberList;
        private readonly Button leaveButton;
        private readonly Button rejoinButton;
        private readonly Button playLeader;
        private readonly Button playOfficer;
        private readonly Button playMember;

        private ViewBindings rowBindings;

        public GuildPanelView(VisualTreeAsset asset) : base(asset)
        {
            this.body = this.Root.Q<VisualElement>("guild-body");
            this.empty = this.Root.Q<VisualElement>("guild-empty");
            this.nameLabel = this.Root.Q<Label>("guild-name");
            this.countLabel = this.Root.Q<Label>("guild-count");
            this.inviteRow = this.Root.Q<VisualElement>("invite-row");
            this.inviteField = this.Root.Q<TextField>("invite-field");
            this.inviteButton = this.Root.Q<Button>("btn-invite");
            this.memberList = this.Root.Q<VisualElement>("member-list");
            this.leaveButton = this.Root.Q<Button>("btn-leave");
            this.rejoinButton = this.Root.Q<Button>("btn-rejoin");
            this.playLeader = this.Root.Q<Button>("play-leader");
            this.playOfficer = this.Root.Q<Button>("play-officer");
            this.playMember = this.Root.Q<Button>("play-member");

            // Enter in the field behaves like Invite. The element lives as long as this view.
            this.inviteField.RegisterCallback<KeyDownEvent>(this.OnInviteKey, TrickleDown.TrickleDown);
        }

        protected override void OnBind(GuildPanelViewModel vm, ViewBindings b)
        {
            b.ClassToggle(this.body, HiddenClass, vm, nameof(GuildPanelViewModel.InGuild), () => !vm.InGuild);
            b.ClassToggle(this.empty, HiddenClass, vm, nameof(GuildPanelViewModel.InGuild), () => vm.InGuild);
            b.Text(this.nameLabel, nameof(GuildPanelViewModel.GuildName));
            b.Text(this.countLabel, nameof(GuildPanelViewModel.CountText));

            b.ClassToggle(this.inviteRow, HiddenClass, vm, nameof(GuildPanelViewModel.CanInvite), () => !vm.CanInvite);
            b.Value(this.inviteField, nameof(GuildPanelViewModel.InviteName));
            b.Command(this.inviteButton, vm.Invite);
            b.Command(this.leaveButton, vm.Leave);
            b.Command(this.rejoinButton, vm.Rejoin);

            b.Command(this.playLeader, vm.PlayAsLeader);
            b.Command(this.playOfficer, vm.PlayAsOfficer);
            b.Command(this.playMember, vm.PlayAsMember);
            b.ClassToggle(this.playLeader, PlayActiveClass, vm, nameof(GuildPanelViewModel.IsLeaderRole), () => vm.IsLeaderRole);
            b.ClassToggle(this.playOfficer, PlayActiveClass, vm, nameof(GuildPanelViewModel.IsOfficerRole), () => vm.IsOfficerRole);
            b.ClassToggle(this.playMember, PlayActiveClass, vm, nameof(GuildPanelViewModel.IsMemberRole), () => vm.IsMemberRole);

            b.Observe(vm, nameof(GuildPanelViewModel.Members), () => this.RebuildMembers(vm));
        }

        protected override void OnUnbind(GuildPanelViewModel vm)
        {
            this.ReleaseRows();
        }

        private void OnInviteKey(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;

            evt.StopPropagation();
            this.ViewModel?.Invite.Execute();
        }

        private void ReleaseRows()
        {
            this.rowBindings?.Dispose();
            this.rowBindings = null;
        }

        private void RebuildMembers(GuildPanelViewModel vm)
        {
            this.ReleaseRows();
            this.rowBindings = new ViewBindings();
            this.memberList.Clear();

            for (var i = 0; i < vm.Members.Count; ++i) this.memberList.Add(this.BuildRow(vm.Members[i]));
        }

        private VisualElement BuildRow(GuildMemberViewModel member)
        {
            var row = new VisualElement();
            row.AddToClassList("cuvara-social-guild-row");
            row.EnableInClassList("cuvara-social-guild-row--alt", member.IsAlternate);
            row.EnableInClassList("cuvara-social-guild-row--you", member.IsYou);

            var name = new Label(member.DisplayName);
            name.AddToClassList("cuvara-social-guild-member-name");
            row.Add(name);

            var badge = new Label(member.RoleText);
            badge.AddToClassList("cuvara-social-guild-role");
            badge.AddToClassList("cuvara-social-guild-role--" + member.RoleText.ToLowerInvariant());
            row.Add(badge);

            var actions = new VisualElement();
            actions.AddToClassList("cuvara-social-guild-actions");
            row.Add(actions);

            // A button exists only while its command can execute, which is the permission matrix.
            if (member.Promote.CanExecute)
            {
                var promote = this.ActionButton(actions, "Promote", false, member.Promote);
                promote.name = "btn-promote";
                if (member.PromoteTooltip.Length > 0) promote.tooltip = member.PromoteTooltip;
            }

            if (member.Demote.CanExecute) this.ActionButton(actions, "Demote", false, member.Demote).name = "btn-demote";
            if (member.Kick.CanExecute) this.ActionButton(actions, "Kick", true, member.Kick).name = "btn-kick";

            return row;
        }

        private Button ActionButton(VisualElement parent, string text, bool danger, IUICommand command)
        {
            var button = new Button { text = text };
            button.AddToClassList("cuvara-social-guild-action");
            button.EnableInClassList("cuvara-social-guild-action--danger", danger);
            this.rowBindings.Command(button, command);
            parent.Add(button);
            return button;
        }
    }
}

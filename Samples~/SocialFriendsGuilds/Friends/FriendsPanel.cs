namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using Cuvara.UIToolkit.View;
    using Cuvara.UIToolkit.ViewModel;
    using UnityEngine;
    using UnityEngine.UIElements;

    /// <summary>
    /// The Friends tab view: an add-friend field, then incoming invites, friends, sent invites and blocked users.
    /// It binds to <see cref="FriendsPanelViewModel"/> and holds no state of its own.
    /// </summary>
    /// <remarks>
    /// The rows are different per state and carry different buttons, so they are built by hand whenever
    /// <see cref="FriendsPanelViewModel.Entries"/> changes. Their buttons bind to the ViewModel's commands through a
    /// <see cref="ViewBindings"/> that is replaced on every rebuild.
    /// </remarks>
    public sealed class FriendsPanelView : BaseBindableView<FriendsPanelViewModel>
    {
        /// <summary>The key of the panel's UXML under <c>Resources</c>.</summary>
        public const string Key = "SocialFriendsGuilds/Friends/FriendsPanel";

        private readonly VisualElement content;
        private readonly TextField addField;
        private readonly Button inviteButton;
        private readonly Label emptyLabel;
        private readonly Section incoming;
        private readonly Section friends;
        private readonly Section sent;
        private readonly Section blocked;

        private ViewBindings rowBindings;

        public FriendsPanelView(VisualTreeAsset asset) : base(asset)
        {
            this.content = this.Root.Q<VisualElement>("friends-content");
            this.addField = this.Root.Q<TextField>("friends-add-field");
            this.inviteButton = this.Root.Q<Button>("friends-invite-btn");
            this.emptyLabel = this.Root.Q<Label>("friends-empty");
            this.incoming = new Section(this.Root, "friends-incoming", "Incoming invites");
            this.friends = new Section(this.Root, "friends-friends", "Friends");
            this.sent = new Section(this.Root, "friends-sent", "Sent invites");
            this.blocked = new Section(this.Root, "friends-blocked", "Blocked");

            // Enter in the field behaves like the Invite button. The element lives as long as this view.
            this.addField.RegisterCallback<KeyDownEvent>(this.OnFieldKeyDown);
        }

        protected override void OnBind(FriendsPanelViewModel vm, ViewBindings b)
        {
            b.Value(this.addField, nameof(FriendsPanelViewModel.NewFriend));
            b.Command(this.inviteButton, vm.Invite);

            // One request at a time: the whole content is disabled while one is in flight.
            b.Enabled(this.content, nameof(FriendsPanelViewModel.IsIdle));
            b.ClassToggle(this.emptyLabel, "cuvara-social-friends-empty--hidden", vm, nameof(FriendsPanelViewModel.IsEmpty), () => !vm.IsEmpty);
            b.Observe(vm, nameof(FriendsPanelViewModel.Entries), () => this.Rebuild(vm));
        }

        protected override void OnUnbind(FriendsPanelViewModel vm)
        {
            this.ReleaseRows();
        }

        private void OnFieldKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;

            this.ViewModel?.Invite.Execute();
            evt.StopPropagation();
        }

        private void ReleaseRows()
        {
            this.rowBindings?.Dispose();
            this.rowBindings = null;
        }

        private void Rebuild(FriendsPanelViewModel vm)
        {
            this.ReleaseRows();
            this.rowBindings = new ViewBindings();

            this.incoming.Clear();
            this.friends.Clear();
            this.sent.Clear();
            this.blocked.Clear();

            foreach (var entry in vm.Entries)
            {
                switch (entry.State)
                {
                    case FriendState.InviteReceived:
                        this.incoming.AddRow(this.BuildRow(entry, false,
                            ("Accept", "primary", vm.Accept),
                            ("Decline", null, vm.Remove)));
                        break;
                    case FriendState.Friend:
                        this.friends.AddRow(this.BuildRow(entry, true,
                            ("Remove", null, vm.Remove),
                            ("Block", "danger", vm.Block)));
                        break;
                    case FriendState.InviteSent:
                        this.sent.AddRow(this.BuildRow(entry, false, ("Cancel", null, vm.Remove)));
                        break;
                    case FriendState.Blocked:
                        this.blocked.AddRow(this.BuildRow(entry, false, ("Unblock", null, vm.Unblock)));
                        break;
                }
            }

            this.incoming.Apply();
            this.friends.Apply();
            this.sent.Apply();
            this.blocked.Apply();
        }

        private VisualElement BuildRow(FriendEntry entry, bool showPresence, params (string Text, string Variant, IUICommand<string> Command)[] actions)
        {
            var row = new VisualElement();
            row.AddToClassList("cuvara-social-friends-row");

            if (showPresence)
            {
                var dot = new VisualElement { tooltip = entry.Online ? "Online" : "Offline" };
                dot.AddToClassList("cuvara-social-friends-dot");
                dot.EnableInClassList("cuvara-social-friends-dot--online", entry.Online);
                row.Add(dot);
            }

            var name = new Label(entry.Name);
            name.AddToClassList("cuvara-social-friends-name");
            row.Add(name);

            if (showPresence)
            {
                var presence = new Label(entry.Online ? "Online" : "Offline");
                presence.AddToClassList("cuvara-social-friends-presence");
                row.Add(presence);
            }

            foreach (var (text, variant, command) in actions)
            {
                var button = new Button { text = text };
                button.AddToClassList("cuvara-social-friends-button");
                if (variant != null) button.AddToClassList("cuvara-social-friends-button--" + variant);
                var userId = entry.UserId;
                this.rowBindings.Command(button, command, () => userId);
                row.Add(button);
            }

            return row;
        }

        /// <summary>One titled group of rows. Hidden while it has none.</summary>
        private sealed class Section
        {
            private readonly VisualElement root;
            private readonly Label title;
            private readonly VisualElement rows;
            private readonly string heading;

            public Section(VisualElement parent, string name, string heading)
            {
                this.heading = heading;
                this.root = parent.Q<VisualElement>(name);
                this.title = this.root.Q<Label>(name + "-title");
                this.rows = this.root.Q<VisualElement>(name + "-rows");
            }

            public int Count { get; private set; }

            public void Clear()
            {
                this.rows.Clear();
                this.Count = 0;
            }

            public void AddRow(VisualElement row)
            {
                row.EnableInClassList("cuvara-social-friends-row--alt", this.Count % 2 == 1);
                this.rows.Add(row);
                ++this.Count;
            }

            public void Apply()
            {
                this.title.text = $"{this.heading} ({this.Count})";
                this.root.EnableInClassList("cuvara-social-friends-section--hidden", this.Count == 0);
            }
        }
    }
}

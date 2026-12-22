namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Collections.Generic;
    using Cysharp.Threading.Tasks;
    using UnityEngine;
    using UnityEngine.UIElements;

    /// <summary>
    /// The Friends tab: an add-friend field, then incoming invites, friends, sent invites and blocked users.
    /// It talks to <see cref="IFriendsSource"/> and <see cref="ISocialToasts"/> only.
    /// </summary>
    /// <remarks>
    /// One request runs at a time: while it is in flight the whole content is disabled, so a second click
    /// cannot race the first. Every state change comes back through <see cref="IFriendsSource.Changed"/>.
    /// </remarks>
    public sealed class FriendsPanel : ISocialPanel
    {
        private readonly IFriendsSource source;
        private readonly ISocialToasts  toasts;

        private VisualElement content;
        private TextField     addField;
        private Button        inviteButton;
        private Label         emptyLabel;
        private Section       incoming;
        private Section       friends;
        private Section       sent;
        private Section       blocked;

        private bool disposed;
        private bool busy;
        private int  refreshVersion;

        public FriendsPanel(IFriendsSource source, ISocialToasts toasts)
        {
            this.source = source;
            this.toasts = toasts;
        }

        public string          Title   => "Friends";
        public int             Order   => 0;
        public SocialPanelSlot Slot    => SocialPanelSlot.Tab;
        public string          UxmlKey => "SocialFriendsGuilds/Friends/FriendsPanel";

        public void Attach(VisualElement root)
        {
            // Detach the previous handlers, then allow requests again: the hub can attach this singleton twice.
            this.Dispose();
            this.disposed = false;
            this.busy     = false;

            this.content      = root.Q<VisualElement>("friends-content");
            this.addField     = root.Q<TextField>("friends-add-field");
            this.inviteButton = root.Q<Button>("friends-invite-btn");
            this.emptyLabel   = root.Q<Label>("friends-empty");
            this.incoming     = new Section(root, "friends-incoming", "Incoming invites");
            this.friends      = new Section(root, "friends-friends", "Friends");
            this.sent         = new Section(root, "friends-sent", "Sent invites");
            this.blocked      = new Section(root, "friends-blocked", "Blocked");

            this.inviteButton.clicked += this.OnInviteClicked;
            this.addField.RegisterCallback<KeyDownEvent>(this.OnFieldKeyDown);
            this.source.Changed += this.OnChanged;

            this.RefreshAsync().Forget();
        }

        public void Dispose()
        {
            if (this.disposed) return;

            this.disposed = true;
            this.source.Changed -= this.OnChanged;

            if (this.inviteButton != null) this.inviteButton.clicked -= this.OnInviteClicked;
            this.addField?.UnregisterCallback<KeyDownEvent>(this.OnFieldKeyDown);
        }

        private void OnChanged() => this.RefreshAsync().Forget();

        private void OnInviteClicked()
        {
            var text = this.addField.value?.Trim() ?? string.Empty;
            if (text.Length == 0)
            {
                this.toasts.Show("Enter a user name or id.");
                return;
            }

            this.RunAsync(() => this.source.AddAsync(text), () => this.addField.value = string.Empty).Forget();
        }

        private void OnFieldKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;

            this.OnInviteClicked();
            evt.StopPropagation();
        }

        /// <summary>Runs one request with the content disabled, reports a refusal as a toast and always re-enables.</summary>
        private async UniTaskVoid RunAsync(Func<UniTask<FriendsResult>> request, Action onSuccess = null)
        {
            if (this.busy || this.disposed) return;

            this.SetBusy(true);
            try
            {
                var result = await request();
                if (this.disposed) return;

                if (result.Success) onSuccess?.Invoke();
                else this.toasts.Show(result.Error);
            }
            catch (Exception exception)
            {
                if (!this.disposed) this.toasts.Show($"Request failed: {exception.Message}");
            }
            finally
            {
                if (!this.disposed) this.SetBusy(false);
            }
        }

        private void SetBusy(bool value)
        {
            this.busy = value;
            this.content.SetEnabled(!value);
        }

        private async UniTaskVoid RefreshAsync()
        {
            // A slow older list must not overwrite a newer one.
            var version = ++this.refreshVersion;

            IReadOnlyList<FriendEntry> entries;
            try
            {
                entries = await this.source.ListAsync();
            }
            catch (Exception exception)
            {
                if (!this.disposed) this.toasts.Show($"Could not load friends: {exception.Message}");
                return;
            }

            if (this.disposed || version != this.refreshVersion) return;

            this.incoming.Clear();
            this.friends.Clear();
            this.sent.Clear();
            this.blocked.Clear();

            foreach (var entry in entries)
            {
                switch (entry.State)
                {
                    case FriendState.InviteReceived:
                        this.incoming.AddRow(this.BuildRow(entry, false,
                            ("Accept", "primary", () => this.RunAsync(() => this.source.AcceptAsync(entry.UserId)).Forget()),
                            ("Decline", null, () => this.RunAsync(() => this.source.RemoveAsync(entry.UserId)).Forget())));
                        break;
                    case FriendState.Friend:
                        this.friends.AddRow(this.BuildRow(entry, true,
                            ("Remove", null, () => this.RunAsync(() => this.source.RemoveAsync(entry.UserId)).Forget()),
                            ("Block", "danger", () => this.RunAsync(() => this.source.BlockAsync(entry.UserId)).Forget())));
                        break;
                    case FriendState.InviteSent:
                        this.sent.AddRow(this.BuildRow(entry, false,
                            ("Cancel", null, () => this.RunAsync(() => this.source.RemoveAsync(entry.UserId)).Forget())));
                        break;
                    case FriendState.Blocked:
                        this.blocked.AddRow(this.BuildRow(entry, false,
                            ("Unblock", null, () => this.RunAsync(() => this.source.UnblockAsync(entry.UserId)).Forget())));
                        break;
                }
            }

            this.incoming.Apply();
            this.friends.Apply();
            this.sent.Apply();
            this.blocked.Apply();

            var empty = this.incoming.Count + this.friends.Count + this.sent.Count + this.blocked.Count == 0;
            this.emptyLabel.EnableInClassList("cuvara-social-friends-empty--hidden", !empty);
        }

        private VisualElement BuildRow(FriendEntry entry, bool showPresence, params (string Text, string Variant, Action OnClick)[] actions)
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

            foreach (var (text, variant, onClick) in actions)
            {
                var button = new Button(onClick) { text = text };
                button.AddToClassList("cuvara-social-friends-button");
                if (variant != null) button.AddToClassList("cuvara-social-friends-button--" + variant);
                row.Add(button);
            }

            return row;
        }

        /// <summary>One titled group of rows. Hidden while it has none.</summary>
        private sealed class Section
        {
            private readonly VisualElement root;
            private readonly Label         title;
            private readonly VisualElement rows;
            private readonly string        heading;

            public Section(VisualElement parent, string name, string heading)
            {
                this.heading = heading;
                this.root    = parent.Q<VisualElement>(name);
                this.title   = this.root.Q<Label>(name + "-title");
                this.rows    = this.root.Q<VisualElement>(name + "-rows");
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

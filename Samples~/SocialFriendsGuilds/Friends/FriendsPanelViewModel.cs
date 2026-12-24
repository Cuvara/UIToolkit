namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.ViewModel;
    using Cysharp.Threading.Tasks;
    using Unity.Properties;

    /// <summary>
    /// The state and actions of the Friends tab. It talks to <see cref="IFriendsSource"/> and
    /// <see cref="ISocialToasts"/> only, and never sees its view.
    /// </summary>
    /// <remarks>
    /// One request runs at a time: while it is in flight <see cref="IsIdle"/> is false and every command is
    /// disabled, so a second click cannot race the first. Every state change comes back through
    /// <see cref="IFriendsSource.Changed"/>.
    /// </remarks>
    public sealed class FriendsPanelViewModel : BindableViewModel
    {
        private readonly IFriendsSource source;
        private readonly ISocialToasts toasts;

        private CancellationToken lifetime;
        private string newFriend = string.Empty;
        private IReadOnlyList<FriendEntry> entries = Array.Empty<FriendEntry>();
        private bool busy;
        private int refreshVersion;

        public FriendsPanelViewModel(IFriendsSource source, ISocialToasts toasts)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.toasts = toasts ?? throw new ArgumentNullException(nameof(toasts));

            this.Invite = new UICommand(this.InviteFromField, this.CanRun);
            this.Accept = new UICommand<string>(id => this.RunAsync(() => this.source.AcceptAsync(id)).Forget(), this.CanRun);
            this.Remove = new UICommand<string>(id => this.RunAsync(() => this.source.RemoveAsync(id)).Forget(), this.CanRun);
            this.Block = new UICommand<string>(id => this.RunAsync(() => this.source.BlockAsync(id)).Forget(), this.CanRun);
            this.Unblock = new UICommand<string>(id => this.RunAsync(() => this.source.UnblockAsync(id)).Forget(), this.CanRun);
        }

        public string Title => "Friends";

        /// <summary>The add-friend field. Two-way: the view writes what the player types.</summary>
        [CreateProperty]
        public string NewFriend
        {
            get => this.newFriend;
            set => this.Set(ref this.newFriend, value ?? string.Empty);
        }

        /// <summary>Every edge of the local user. The view groups them by <see cref="FriendEntry.State"/>.</summary>
        [CreateProperty]
        public IReadOnlyList<FriendEntry> Entries => this.entries;

        [CreateProperty]
        public bool IsEmpty => this.entries.Count == 0;

        /// <summary>False while a request is in flight.</summary>
        [CreateProperty]
        public bool IsIdle => !this.busy;

        public UICommand Invite { get; }

        /// <summary>Accepts an incoming invite. The parameter is the user id of the row.</summary>
        public UICommand<string> Accept { get; }

        /// <summary>Removes a friend, declines an incoming invite or cancels a sent one.</summary>
        public UICommand<string> Remove { get; }

        public UICommand<string> Block { get; }

        public UICommand<string> Unblock { get; }

        /// <summary>Subscribes to the source and loads the list. The subscription ends with <paramref name="subscriptions"/>.</summary>
        public void Start(ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            this.lifetime = cancellationToken;
            this.busy = false;

            this.source.Changed += this.OnChanged;
            subscriptions.AddAction(() => this.source.Changed -= this.OnChanged);

            this.RefreshAsync().Forget();
        }

        private bool CanRun() => !this.busy;

        private bool Alive => !this.lifetime.IsCancellationRequested;

        private void OnChanged() => this.RefreshAsync().Forget();

        private void InviteFromField()
        {
            var text = this.newFriend.Trim();
            if (text.Length == 0)
            {
                this.toasts.Show("Enter a user name or id.");
                return;
            }

            this.RunAsync(() => this.source.AddAsync(text), () => this.NewFriend = string.Empty).Forget();
        }

        /// <summary>Runs one request with every command disabled, reports a refusal as a toast and always re-enables.</summary>
        private async UniTaskVoid RunAsync(Func<UniTask<FriendsResult>> request, Action onSuccess = null)
        {
            if (this.busy || !this.Alive) return;

            this.SetBusy(true);
            try
            {
                var result = await request();
                if (!this.Alive) return;

                if (result.Success) onSuccess?.Invoke();
                else this.toasts.Show(result.Error);
            }
            catch (Exception exception)
            {
                if (this.Alive) this.toasts.Show($"Request failed: {exception.Message}");
            }
            finally
            {
                if (this.Alive) this.SetBusy(false);
            }
        }

        private void SetBusy(bool value)
        {
            if (!this.Set(ref this.busy, value, nameof(this.IsIdle))) return;

            this.Invite.RaiseCanExecuteChanged();
            this.Accept.RaiseCanExecuteChanged();
            this.Remove.RaiseCanExecuteChanged();
            this.Block.RaiseCanExecuteChanged();
            this.Unblock.RaiseCanExecuteChanged();
        }

        private async UniTaskVoid RefreshAsync()
        {
            // A slow older list must not overwrite a newer one.
            var version = ++this.refreshVersion;

            IReadOnlyList<FriendEntry> list;
            try
            {
                list = await this.source.ListAsync();
            }
            catch (Exception exception)
            {
                if (this.Alive) this.toasts.Show($"Could not load friends: {exception.Message}");
                return;
            }

            if (!this.Alive || version != this.refreshVersion) return;

            this.entries = list;
            this.NotifyAlso(nameof(this.Entries), nameof(this.IsEmpty));
        }
    }
}

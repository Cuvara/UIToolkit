namespace Cuvara.UIToolkit.ViewModel
{
    using System;
    using System.Threading;
    using Cysharp.Threading.Tasks;
    using Unity.Properties;

    /// <summary>
    /// A command whose work is asynchronous: a network call, a load, a confirm dialog.
    /// </summary>
    /// <remarks>
    /// <para><b>It disables itself while it runs.</b> <see cref="CanExecute"/> is false for as
    /// long as <see cref="IsRunning"/> is true, so a bound button greys out on the first click
    /// and a double-click cannot send the request twice. That is the single most common bug in
    /// hand-written async click handlers, and the reason this type exists.</para>
    ///
    /// <para><b>Cancellation comes from the owner's lifetime.</b> Pass <c>lifetime</c> — a
    /// screen ViewModel passes its <c>Lifetime</c> token — and a screen that closes while the
    /// call is in flight cancels it. <see cref="OperationCanceledException"/> is swallowed;
    /// any other exception is reported through UniTask's unobserved-exception handler, which
    /// logs it, because a click handler has nobody to rethrow to.</para>
    /// </remarks>
    public sealed class AsyncUICommand : BindableViewModel, IUICommand
    {
        private readonly Func<CancellationToken, UniTask> execute;
        private readonly Func<bool> canExecute;
        private readonly Func<CancellationToken> lifetime;
        private bool canExecuteValue;
        private bool isRunning;

        /// <param name="execute">The work. Receives the lifetime token.</param>
        /// <param name="canExecute">Whether it can run, apart from already running. Null means always.</param>
        /// <param name="lifetime">Supplies the cancellation token for fire-and-forget runs. Null means none.</param>
        public AsyncUICommand(Func<CancellationToken, UniTask> execute, Func<bool> canExecute = null, Func<CancellationToken> lifetime = null)
        {
            this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
            this.canExecute = canExecute;
            this.lifetime = lifetime;
            this.canExecuteValue = canExecute == null || canExecute();
        }

        /// <summary>True while a run is in flight.</summary>
        [CreateProperty]
        public bool IsRunning => this.isRunning;

        /// <inheritdoc/>
        [CreateProperty]
        public bool CanExecute => this.canExecuteValue;

        /// <inheritdoc/>
        /// <remarks>Fire-and-forget, for a click. Use <see cref="ExecuteAsync"/> to await.</remarks>
        public void Execute()
        {
            this.ExecuteAsync(this.lifetime?.Invoke() ?? CancellationToken.None).Forget();
        }

        /// <summary>Runs the command and completes when its work does.</summary>
        /// <remarks>Returns immediately, doing nothing, while <see cref="CanExecute"/> is false.</remarks>
        public async UniTask ExecuteAsync(CancellationToken cancellationToken)
        {
            if (!this.canExecuteValue || cancellationToken.IsCancellationRequested) return;

            this.SetRunning(true);

            try
            {
                await this.execute(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // The owner went away. Nothing to report.
            }
            finally
            {
                this.SetRunning(false);
            }
        }

        /// <inheritdoc/>
        public void RaiseCanExecuteChanged()
        {
            var value = !this.isRunning && (this.canExecute == null || this.canExecute());
            this.Set(ref this.canExecuteValue, value, nameof(this.CanExecute));
        }

        private void SetRunning(bool value)
        {
            if (this.Set(ref this.isRunning, value, nameof(this.IsRunning))) this.RaiseCanExecuteChanged();
        }
    }

    /// <summary>The parameter-taking form of <see cref="AsyncUICommand"/>.</summary>
    /// <typeparam name="T">The parameter type.</typeparam>
    public sealed class AsyncUICommand<T> : BindableViewModel, IUICommand<T>
    {
        private readonly Func<T, CancellationToken, UniTask> execute;
        private readonly Func<bool> canExecute;
        private readonly Func<CancellationToken> lifetime;
        private bool canExecuteValue;
        private bool isRunning;

        /// <param name="execute">The work. Receives the parameter and the lifetime token.</param>
        /// <param name="canExecute">Whether it can run, apart from already running. Null means always.</param>
        /// <param name="lifetime">Supplies the cancellation token for fire-and-forget runs. Null means none.</param>
        public AsyncUICommand(Func<T, CancellationToken, UniTask> execute, Func<bool> canExecute = null, Func<CancellationToken> lifetime = null)
        {
            this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
            this.canExecute = canExecute;
            this.lifetime = lifetime;
            this.canExecuteValue = canExecute == null || canExecute();
        }

        /// <summary>True while a run is in flight.</summary>
        [CreateProperty]
        public bool IsRunning => this.isRunning;

        /// <inheritdoc/>
        [CreateProperty]
        public bool CanExecute => this.canExecuteValue;

        /// <inheritdoc/>
        public void Execute(T parameter)
        {
            this.ExecuteAsync(parameter, this.lifetime?.Invoke() ?? CancellationToken.None).Forget();
        }

        /// <summary>Runs the command and completes when its work does.</summary>
        public async UniTask ExecuteAsync(T parameter, CancellationToken cancellationToken)
        {
            if (!this.canExecuteValue || cancellationToken.IsCancellationRequested) return;

            this.SetRunning(true);

            try
            {
                await this.execute(parameter, cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                this.SetRunning(false);
            }
        }

        /// <inheritdoc/>
        public void RaiseCanExecuteChanged()
        {
            var value = !this.isRunning && (this.canExecute == null || this.canExecute());
            this.Set(ref this.canExecuteValue, value, nameof(this.CanExecute));
        }

        private void SetRunning(bool value)
        {
            if (this.Set(ref this.isRunning, value, nameof(this.IsRunning))) this.RaiseCanExecuteChanged();
        }
    }
}

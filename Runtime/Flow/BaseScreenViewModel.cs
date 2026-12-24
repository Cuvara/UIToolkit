namespace Cuvara.UIToolkit.Flow
{
    using System;
    using System.Threading;
    using Cuvara.UIToolkit.Core;
    using Cuvara.UIToolkit.ViewModel;
    using Cysharp.Threading.Tasks;

    /// <summary>
    /// The base a screen's ViewModel derives from: state as notifying properties, actions as
    /// commands, and the same lifecycle the navigator drives for every screen.
    /// </summary>
    /// <remarks>
    /// <para><b>It is what the navigator drives.</b> The navigator drives a screen
    /// through <see cref="IUIToolkitScreen"/> and the internal flow interface; this
    /// class implements both, so <c>RegisterScreen&lt;TViewModel, TView&gt;</c>,
    /// <c>PushAsync&lt;TViewModel&gt;()</c>, Back handling, modal options, suspend/resume and
    /// the ECS auto-sink binder all work unchanged.</para>
    ///
    /// <para><b>It never sees its View.</b> There is no <c>View</c> property to call into. When
    /// the screen binds, the flow hands this ViewModel to the view (if the view is an
    /// <see cref="IBindableView"/>), and the view binds its elements to these properties and
    /// commands. The ViewModel is plain C#: construct it with its dependencies in a test,
    /// drive its commands, assert its properties.</para>
    ///
    /// <para><b>The parameterless protected constructor is deliberate.</b> The framework this
    /// package replaces demanded a signal bus and a logger manager in its screen base
    /// constructor, so every screen's constructor grew both, and so did every screen's test.
    /// Here a screen's constructor holds exactly its own dependencies, and the navigator,
    /// options and lifetime arrive through internal members after construction. The moment
    /// this base takes a constructor parameter, that property is gone for every screen ever
    /// written against it.</para>
    ///
    /// <para><b>Order on open:</b> constructed → model received → view bound to this →
    /// <see cref="OnInitializeAsync"/> → opened → <see cref="OnActivate"/>. The view binds
    /// before initialization, so values written while loading reach the screen as they
    /// arrive. Collections and commands a view binds to must therefore exist by then:
    /// create them in the constructor and expose them as get-only properties.</para>
    /// </remarks>
    public abstract class BaseScreenViewModel : BindableViewModel, IUIToolkitScreen, IFlowDriven
    {
        private IUIToolkitView view;
        private IScreenNavigator navigator;
        private CancellationToken lifetime;

        /// <summary>Nothing framework-shaped is forced through here. See the class remarks.</summary>
        protected BaseScreenViewModel()
        {
        }

        /// <summary>The navigator, for pushing and popping from inside a screen.</summary>
        /// <exception cref="InvalidOperationException">Accessed before the flow attached one.</exception>
        protected IScreenNavigator Nav => this.navigator ?? throw new InvalidOperationException(
            $"{this.GetType().Name}.Nav was read before the flow attached one. A screen ViewModel is driven by the navigator; "
            + "if you are constructing it in a test, push it through a navigator built with fakes.");

        /// <summary>
        /// Cancelled when the screen closes. Pass it to every async call the screen starts, and
        /// as the <c>lifetime</c> of an <see cref="AsyncUICommand"/>.
        /// </summary>
        /// <remarks><see cref="CancellationToken.None"/> before the screen binds.</remarks>
        protected CancellationToken Lifetime => this.lifetime;

        /// <inheritdoc/>
        public ScreenLifecycleState State { get; private set; } = ScreenLifecycleState.Registered;

        /// <inheritdoc/>
        public ScreenOptions Options { get; private set; }

        IUIToolkitView IUIToolkitScreen.View => this.view;

        // ---- Driven by the flow, never by a screen author. ----

        void IFlowDriven.SetOptions(ScreenOptions options) { this.Options = options; }

        void IFlowDriven.SetState(ScreenLifecycleState state) { this.State = state; }

        void IFlowDriven.AttachNavigator(IScreenNavigator attachedNavigator)
        {
            this.navigator = attachedNavigator ?? throw new ArgumentNullException(nameof(attachedNavigator));
        }

        void IFlowDriven.AttachView(IUIToolkitView attachedView)
        {
            if (attachedView == null) throw new ArgumentNullException(nameof(attachedView));

            if (attachedView is IBindableView bindable && !bindable.ViewModelType.IsInstanceOfType(this))
            {
                throw new InvalidOperationException(
                    $"{attachedView.GetType().Name} binds to {bindable.ViewModelType.Name}, but its screen is {this.GetType().Name}. "
                    + "Check the view type in this screen's registration.");
            }

            this.view = attachedView;
        }

        UniTask IFlowDriven.Bind(ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            this.lifetime = cancellationToken;

            if (this.view is IBindableView bindable)
            {
                bindable.BindTo(this);

                // The binding lives exactly as long as this bind's subscriptions: released on
                // close, and before a retained screen rebinds.
                subscriptions.AddAction(bindable.Unbind);
            }

            return this.OnInitializeAsync(subscriptions, cancellationToken);
        }

        void IFlowDriven.Activate() { this.OnActivate(); }

        void IFlowDriven.Deactivate() { this.OnDeactivate(); }

        void IFlowDriven.Suspend() { this.OnSuspend(); }

        void IFlowDriven.Resume() { this.OnResume(); }

        bool IFlowDriven.Back() => this.OnBackRequested();

        // ---- What a screen actually writes. All optional. ----

        /// <summary>
        /// Load the screen's data and subscribe to its services. Runs once per open, after the
        /// view is bound.
        /// </summary>
        /// <remarks>
        /// Register every service subscription in <paramref name="subscriptions"/>; the flow
        /// releases them on close. If this throws, the half-built screen is disposed and never
        /// reaches the stack.
        /// </remarks>
        protected virtual UniTask OnInitializeAsync(ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }

        /// <summary>The screen became the top of the stack and is interactive.</summary>
        protected virtual void OnActivate() { }

        /// <summary>The screen stopped being the top of the stack.</summary>
        protected virtual void OnDeactivate() { }

        /// <summary>The screen was covered: hidden, state retained, scope alive.</summary>
        protected virtual void OnSuspend() { }

        /// <summary>The screen was uncovered and is live again, without rebinding.</summary>
        protected virtual void OnResume() { }

        /// <summary>Back was pressed while this screen was on top. Return true to consume it.</summary>
        protected virtual bool OnBackRequested() => false;

        /// <summary>
        /// Builds an <see cref="AsyncUICommand"/> cancelled by this screen's <see cref="Lifetime"/>.
        /// </summary>
        protected AsyncUICommand AsyncCommand(Func<CancellationToken, UniTask> execute, Func<bool> canExecute = null)
        {
            return new AsyncUICommand(execute, canExecute, () => this.lifetime);
        }

        /// <summary>The parameter-taking form of <see cref="AsyncCommand(Func{CancellationToken, UniTask}, Func{bool})"/>.</summary>
        protected AsyncUICommand<T> AsyncCommand<T>(Func<T, CancellationToken, UniTask> execute, Func<bool> canExecute = null)
        {
            return new AsyncUICommand<T>(execute, canExecute, () => this.lifetime);
        }
    }

    /// <summary>The model-taking form of <see cref="BaseScreenViewModel"/>.</summary>
    /// <typeparam name="TModel">The screen's input. Plain data; the flow never inspects it.</typeparam>
    public abstract class BaseScreenViewModel<TModel> : BaseScreenViewModel, IUIToolkitScreen<TModel>, IModelReceiver<TModel>
    {
        /// <summary>What this screen was opened with.</summary>
        protected TModel Model { get; private set; }

        void IModelReceiver<TModel>.ReceiveModel(TModel model) { this.Model = model; }

        /// <summary>Sealed: a model-taking screen initializes through the model overload, and only that one.</summary>
        protected sealed override UniTask OnInitializeAsync(ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            return this.OnInitializeAsync(this.Model, subscriptions, cancellationToken);
        }

        /// <inheritdoc cref="BaseScreenViewModel.OnInitializeAsync(ScreenSubscriptions, CancellationToken)"/>
        protected virtual UniTask OnInitializeAsync(TModel model, ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            return UniTask.CompletedTask;
        }
    }

    /// <summary>A screen ViewModel that opens as a modal popup.</summary>
    /// <remarks>Register it with <c>RegisterPopup</c>; it adds <see cref="Close"/>.</remarks>
    public abstract class BasePopupViewModel : BaseScreenViewModel
    {
        /// <summary>Closes this popup. Fire-and-forget, so it can back a <see cref="UICommand"/>.</summary>
        protected void Close() { this.Nav.PopAsync().Forget(); }
    }

    /// <summary>The model-taking form of <see cref="BasePopupViewModel"/>.</summary>
    public abstract class BasePopupViewModel<TModel> : BaseScreenViewModel<TModel>
    {
        /// <inheritdoc cref="BasePopupViewModel.Close"/>
        protected void Close() { this.Nav.PopAsync().Forget(); }
    }
}

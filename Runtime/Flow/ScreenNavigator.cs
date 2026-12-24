namespace Cuvara.UIToolkit.Flow
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using Cuvara.UIToolkit.Core;
    using Cuvara.UIToolkit.Managers;
    using Cuvara.UIToolkit.Theme;
    using Cuvara.UIToolkit.View;
    using Cysharp.Threading.Tasks;

    /// <summary>
    /// The stack, and the operations that move screens on and off it.
    /// </summary>
    /// <remarks>
    /// <para><b>One screen, one scope.</b> Every push creates a container scope; every pop
    /// disposes it. The screen ViewModel, the view, the subscriptions and any screen-scoped
    /// services go together, at a single moment, without a screen author writing any of it. That
    /// is the whole lifetime story — no screen is kept alive unless its registration opts in with
    /// <see cref="ScreenOptions.Retain"/>, and no object is disposed and then used again.</para>
    ///
    /// <para><b>Operations are serialised.</b> Every mutating method takes a gate first. Two taps
    /// on two buttons queue rather than interleave, which will occasionally read as input lag and
    /// is still right: concurrent stack mutation gives orderings nobody can reason about, and
    /// "what is on top" stops having an answer mid-operation.</para>
    ///
    /// <para><b>A failed open leaves nothing behind.</b> If the asset is missing, the view has no
    /// usable constructor, the screen ViewModel cannot be resolved, or <c>OnInitializeAsync</c> throws, the
    /// half-built scope is disposed and the stack is untouched. The exception reaches the caller
    /// unchanged. There is no state in which a screen is half-open.</para>
    ///
    /// <para><b>It knows nothing about input.</b> Back arrives through <see cref="HandleBack"/>,
    /// a plain method returning whether the navigator acted. A host wires whatever raises Back to
    /// it. That keeps the input backend a host choice and makes the entire back policy testable
    /// with no panel and no focus controller.</para>
    /// </remarks>
    public sealed class ScreenNavigator : IScreenNavigator, IDisposable
    {
        private sealed class ScreenEntry
        {
            public IScreenScope               Scope;
            public IUIToolkitScreen           Screen;
            public IUIToolkitView             View;
            public ScreenSubscriptions        Subscriptions;
            public CancellationTokenSource    Cancellation;
            public ScreenOptions              Options;
            public UnityEngine.UIElements.VisualElement Scrim;

            public bool IsModal => (this.Options & ScreenOptions.Modal) != 0;

            public bool LeavesBelowActive => this.IsModal && (this.Options & ScreenOptions.DimsBelow) != 0;

            public bool ClosesOnTapOutside => this.IsModal && (this.Options & ScreenOptions.CloseOnTapOutside) != 0;
        }

        private readonly ScreenRegistry         registry;
        private readonly IScreenScopeFactory    scopeFactory;
        private readonly UIToolkitViewFactory   viewFactory;
        private readonly Func<ViewLayers>       layersProvider;

        private readonly List<ScreenEntry> stack = new();

        /// <summary>Retained screen entries, keyed by screen type.</summary>
        private readonly Dictionary<Type, ScreenEntry> retained = new();

        /// <summary>
        /// The entry currently being built, which is NOT yet in <see cref="stack"/>.
        /// </summary>
        /// <remarks>
        /// <b>Without this, disposing mid-bind cancelled nothing.</b> <c>BuildAsync</c> creates
        /// the entry and its <see cref="CancellationTokenSource"/> and then awaits the
        /// screen's <c>OnInitializeAsync</c>; the entry only reaches <see cref="stack"/> after
        /// that await returns. So for the whole duration of a bind — which is exactly the
        /// window a slow one occupies — the entry was reachable from nothing, and
        /// <see cref="Dispose"/>, which walks the stack, walked an empty list.
        ///
        /// <para>The screen therefore kept binding after the navigator was gone, and wrote
        /// into a view that had been destroyed. Nothing threw at the point of the mistake;
        /// the exception arrived later and from somewhere else entirely.</para>
        ///
        /// <para>Found by a test, not by reading: every other test in the suite binds
        /// synchronously with <c>UniTask.CompletedTask</c>, so the window had never existed
        /// in a test and the cancellation code had never once executed.</para>
        /// </remarks>
        private ScreenEntry building;

        private bool busy;
        private bool disposed;

        /// <summary>Builds a navigator over layers that are read fresh on every use.</summary>
        /// <remarks>
        /// <para><b>A provider rather than a value, and this was a real bug rather than a
        /// precaution.</b> Taking <see cref="ViewLayers"/> by value captures whatever the layers
        /// were at construction time — and the navigator is a container singleton, so
        /// construction happens once, at whatever moment something first resolves it. If that
        /// moment precedes <c>UIDocument.OnEnable</c>, the navigator holds three null layers for
        /// the rest of the session and every push dies inside <c>SetParent</c> with a
        /// NullReferenceException naming neither the document nor the ordering.</para>
        ///
        /// <para>Reading through a delegate costs one indirection per reparent and removes the
        /// entire class of problem. Found by running the sample scene; no headless test could
        /// see it, because they all construct the navigator with layers that already exist.</para>
        /// </remarks>
        public ScreenNavigator(
            ScreenRegistry       registry,
            IScreenScopeFactory  scopeFactory,
            UIToolkitViewFactory viewFactory,
            Func<ViewLayers>     layersProvider)
        {
            this.registry       = registry ?? throw new ArgumentNullException(nameof(registry));
            this.scopeFactory   = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
            this.viewFactory    = viewFactory ?? throw new ArgumentNullException(nameof(viewFactory));
            this.layersProvider = layersProvider ?? throw new ArgumentNullException(nameof(layersProvider));
        }

        /// <summary>Builds a navigator over layers that already exist. For tests.</summary>
        public ScreenNavigator(
            ScreenRegistry       registry,
            IScreenScopeFactory  scopeFactory,
            UIToolkitViewFactory viewFactory,
            ViewLayers           layers)
            : this(registry, scopeFactory, viewFactory, () => layers)
        {
        }

        private ViewLayers Layers => this.layersProvider();

        public int Depth => this.stack.Count;

        public IUIToolkitScreen Top => this.stack.Count == 0 ? null : this.stack[^1].Screen;

        public bool IsBusy => this.busy;

        /// <summary>
        /// How many exceptions teardown caught and continued past.
        /// </summary>
        /// <remarks>
        /// <para><b>Teardown never aborts, and never propagates.</b> A throw halfway through
        /// leaves the stack, the scope and the layer in a state nobody designed — and the screen
        /// that failed to release is the least of it, because every screen after it in the
        /// teardown loop is then skipped. One leaked handler is a far better outcome than a
        /// half-torn-down stack.</para>
        ///
        /// <para>But swallowing silently is the failure mode on the other side, so every caught
        /// exception is logged with the screen that produced it and counted here. "Teardown
        /// swallowed three exceptions" is then observable in a test rather than invisible.</para>
        ///
        /// <para><see cref="ScreenSubscriptions"/> still aggregates and rethrows to ITS caller —
        /// that type reporting the truth is right. This is the layer that decides not to let it
        /// escape.</para>
        /// </remarks>
        public int TeardownFailureCount { get; private set; }

        public RootBackPolicy RootBackPolicy { get; set; } = RootBackPolicy.NotHandled;

        public event Action RootBackRequested;

        public event Action<IUIToolkitScreen> ScreenActivated;

        public event Action<IUIToolkitScreen> ScreenDeactivated;

        #region Push

        public UniTask<TScreen> PushAsync<TScreen>() where TScreen : class, IUIToolkitScreen
        {
            return this.OpenAsync<TScreen>(replaceTop: false, applyModel: null);
        }

        public UniTask<TScreen> PushAsync<TScreen, TModel>(TModel model) where TScreen : class, IUIToolkitScreen<TModel>
        {
            return this.OpenAsync<TScreen>(replaceTop: false, applyModel: screen => ApplyModel(screen, model));
        }

        public UniTask<TScreen> ReplaceAsync<TScreen>() where TScreen : class, IUIToolkitScreen
        {
            return this.OpenAsync<TScreen>(replaceTop: true, applyModel: null);
        }

        public UniTask<TScreen> ReplaceAsync<TScreen, TModel>(TModel model) where TScreen : class, IUIToolkitScreen<TModel>
        {
            return this.OpenAsync<TScreen>(replaceTop: true, applyModel: screen => ApplyModel(screen, model));
        }

        private static void ApplyModel<TModel>(object screen, TModel model)
        {
            // The model lives on the two-parameter base, which the navigator does not name in its
            // generic signature — TScreen is constrained to the interface, not to the base
            // class, so that a host is free to implement the interface directly. This is the one
            // place the two meet.
            if (screen is not IModelReceiver<TModel> receiver)
            {
                throw new InvalidOperationException(
                    $"{screen.GetType().Name} was pushed with a model of type {typeof(TModel).Name}, but does not accept one. "
                    + "Derive from BaseScreenViewModel<TModel> to take a model.");
            }

            receiver.ReceiveModel(model);
        }

        private async UniTask<TScreen> OpenAsync<TScreen>(bool replaceTop, Action<object> applyModel)
            where TScreen : class, IUIToolkitScreen
        {
            this.ThrowIfDisposed();
            await this.AcquireGateAsync();

            try
            {
                var registration = this.registry.Get(typeof(TScreen));

                // Replace closes the outgoing screen BEFORE building the new one, so what is
                // underneath is never resumed and therefore never flashes into view for a frame.
                if (replaceTop && this.stack.Count > 0) await this.CloseTopAsync(resumeBelow: false);

                ScreenEntry entry;

                // A retained screen is reused: its scope is alive, its view exists, but its
                // subscriptions are fresh and OnInitializeAsync re-runs. This is what prevents the
                // stale-data class of bug that retention would otherwise introduce.
                if (this.retained.Remove(typeof(TScreen), out var retainedEntry))
                {
                    entry = retainedEntry;

                    // Out of the retained set and not yet on the stack: a throw here would
                    // orphan the scope and the view where nothing can find them. Same rule as
                    // BuildAsync — a half-reopened screen is disposed, and the exception goes on.
                    try
                    {
                        applyModel?.Invoke(entry.Screen);

                        // Old subscriptions are disposed; a fresh set is created so
                        // OnInitializeAsync cannot double-register.
                        entry.Subscriptions?.Dispose();
                        entry.Subscriptions = new();
                        entry.Cancellation  = new CancellationTokenSource();

                        SetState(entry.Screen, ScreenLifecycleState.Binding);
                        await Bind(entry.Screen, entry.Subscriptions, entry.Cancellation.Token);
                    }
                    catch
                    {
                        this.DisposeEntry(entry);
                        throw;
                    }
                }
                else
                {
                    entry = await this.BuildAsync(registration, applyModel);
                }

                this.SuspendOrDeactivateBelow(entry);

                this.stack.Add(entry);

                await this.OpenEntryAsync(entry);

                return (TScreen)entry.Screen;
            }
            finally
            {
                this.busy = false;
            }
        }

        private async UniTask<ScreenEntry> BuildAsync(ScreenRegistration registration, Action<object> applyModel)
        {
            var scope        = this.scopeFactory.CreateScreenScope();
            var cancellation = new CancellationTokenSource();

            var entry = new ScreenEntry
            {
                Scope        = scope,
                Cancellation = cancellation,
                Options      = registration.Options,
            };

            // Reachable from the navigator BEFORE the first await, so Dispose can find it.
            this.building = entry;

            try
            {
                var view = await this.viewFactory.CreateAsync(registration.ViewType, registration.AssetKey);
                entry.View = view;

                var resolved = scope.Resolve(registration.ScreenType);

                if (resolved is not IUIToolkitScreen screen)
                {
                    throw new InvalidOperationException(
                        $"{registration.ScreenType.Name} was resolved but is not an {nameof(IUIToolkitScreen)}.");
                }

                entry.Screen = screen;

                Attach(screen, view, this, registration.Options);
                SetState(screen, ScreenLifecycleState.Constructed);

                applyModel?.Invoke(resolved);

                entry.Subscriptions = new();
                SetState(screen, ScreenLifecycleState.Binding);

                await Bind(screen, entry.Subscriptions, cancellation.Token);

                this.building = null;

                return entry;
            }
            catch
            {
                this.building = null;

                // A half-built screen never reaches the stack. Everything created so far is
                // released here, in the order that leaves nothing holding anything, and the
                // exception continues to the caller untouched.
                this.DisposeEntry(entry);
                throw;
            }
        }

        private async UniTask OpenEntryAsync(ScreenEntry entry)
        {
            var layer = entry.IsModal ? this.Layers.Overlay : this.Layers.Screen;

            if (entry.ClosesOnTapOutside)
            {
                var scrimParent = layer is Cuvara.UIToolkit.View.VisualElementViewLayer vel ? vel.Element : null;
                entry.Scrim = CreateScrim(entry, scrimParent);
                scrimParent?.Add(entry.Scrim);
            }

            entry.View.ViewSurface.SetParent(layer);

            SetState(entry.Screen, ScreenLifecycleState.Opening);

            try
            {
                await entry.View.Open();
            }
            finally
            {
                // A transition library that throws must not leave a screen invisible and
                // uninteractive with no way back. Landing in Active with the view shown is the
                // only recovery that does not strand the user.
                entry.View.Show();
                SetState(entry.Screen, ScreenLifecycleState.Active);
            }

            Activate(entry.Screen);
            entry.View?.Root?.Focus();
            this.ScreenActivated?.Invoke(entry.Screen);
        }

        private void SuspendOrDeactivateBelow(ScreenEntry incoming)
        {
            if (this.stack.Count == 0) return;

            var below = this.stack[^1];

            this.ScreenDeactivated?.Invoke(below.Screen);
            Deactivate(below.Screen);

            // A dimming modal deliberately leaves what is below Active — still rendering, still
            // receiving pushes — because a dialog over a live HUD that froze the HUD would look
            // broken. It stops being interactive instead.
            if (incoming.LeavesBelowActive)
            {
                SetPickable(below, false);
                return;
            }

            this.Suspend(below);
        }

        #endregion

        #region Pop

        public async UniTask PopAsync()
        {
            this.ThrowIfDisposed();
            await this.AcquireGateAsync();

            try
            {
                if (this.stack.Count == 0) return;

                await this.CloseTopAsync(resumeBelow: true);
            }
            finally
            {
                this.busy = false;
            }
        }

        public async UniTask PopToRootAsync()
        {
            this.ThrowIfDisposed();
            await this.AcquireGateAsync();

            try
            {
                while (this.stack.Count > 1) await this.CloseTopAsync(resumeBelow: this.stack.Count == 2);
            }
            finally
            {
                this.busy = false;
            }
        }

        public async UniTask PopAllAsync()
        {
            this.ThrowIfDisposed();
            await this.AcquireGateAsync();

            try
            {
                while (this.stack.Count > 0) await this.CloseTopAsync(resumeBelow: false);
            }
            finally
            {
                this.busy = false;
            }
        }

        private async UniTask CloseTopAsync(bool resumeBelow)
        {
            var entry = this.stack[^1];
            this.stack.RemoveAt(this.stack.Count - 1);

            this.ScreenDeactivated?.Invoke(entry.Screen);
            Deactivate(entry.Screen);

            var isRetained = (entry.Options & ScreenOptions.Retain) != 0;

            SetState(entry.Screen, isRetained ? ScreenLifecycleState.Suspended : ScreenLifecycleState.Closing);

            try
            {
                await entry.View.Close();
            }
            finally
            {
                if (isRetained)
                {
                    // The scope stays alive. Move the entry to the retained pool. The view is
                    // hidden and detached from its layer; next push will re-parent and re-bind.
                    RemoveScrim(entry);
                    entry.View.Hide();
                    entry.View.ViewSurface.SetParent(this.Layers.Hidden);
                    entry.Cancellation?.Cancel();
                    entry.Cancellation?.Dispose();
                    entry.Cancellation = null;
                    this.retained[entry.Screen.GetType()] = entry;
                }
                else
                {
                    this.DisposeEntry(entry);
                }
            }

            if (this.stack.Count == 0) return;

            var below = this.stack[^1];

            SetPickable(below, true);

            if (!resumeBelow) return;

            if (below.Screen.State == ScreenLifecycleState.Suspended) this.Resume(below);

            Activate(below.Screen);
            below.View?.Root?.Focus();
            this.ScreenActivated?.Invoke(below.Screen);
        }

        #endregion

        #region Suspend and resume

        private void Suspend(ScreenEntry entry)
        {
            entry.View.ViewSurface.SetParent(this.Layers.Hidden);
            entry.View.Hide();

            SetState(entry.Screen, ScreenLifecycleState.Suspended);
            SuspendScreen(entry.Screen);
        }

        private void Resume(ScreenEntry entry)
        {
            entry.View.ViewSurface.SetParent(entry.IsModal ? this.Layers.Overlay : this.Layers.Screen);
            entry.View.Show();

            SetState(entry.Screen, ScreenLifecycleState.Active);
            ResumeScreen(entry.Screen);
        }

        private static void SetPickable(ScreenEntry entry, bool pickable)
        {
            if (entry.View?.Root == null) return;

            entry.View.Root.pickingMode = pickable
                ? UnityEngine.UIElements.PickingMode.Position
                : UnityEngine.UIElements.PickingMode.Ignore;
        }

        #endregion

        #region Back

        public bool HandleBack()
        {
            if (this.disposed) return false;

            // A press during a push or pop is consumed and dropped, deliberately. Letting it
            // queue means a double-tap pops two screens, which is the single most common
            // navigation complaint there is.
            if (this.busy) return true;

            if (this.stack.Count > 0)
            {
                // The screen on top gets first refusal — a dropdown to close, an edit to confirm.
                if (BackOnScreen(this.stack[^1].Screen)) return true;
            }

            if (this.stack.Count > 1)
            {
                this.PopAsync().Forget();
                return true;
            }

            // Nothing open at all. The root policy is about the ROOT SCREEN, not about an empty
            // stack: applying Consume here would swallow Back with no UI on screen, which is
            // precisely the stranding NotHandled exists to prevent.
            if (this.stack.Count == 0) return false;

            switch (this.RootBackPolicy)
            {
                case RootBackPolicy.Consume:
                    return true;

                case RootBackPolicy.Raise:
                    this.RootBackRequested?.Invoke();
                    return true;

                default:
                    return false;
            }
        }

        #endregion

        #region State

        public ScreenLifecycleState? StateOf<TScreen>() where TScreen : class, IUIToolkitScreen
        {
            foreach (var entry in this.stack)
            {
                if (entry.Screen is TScreen) return entry.Screen.State;
            }

            return null;
        }

        #endregion

        #region Screen plumbing

        // The navigator drives screens through IUIToolkitScreen, but the members that open, bind
        // and suspend are internal to BaseScreenViewModel so a host cannot call them out of
        // order. These helpers are where the two meet; each is a no-op for a screen that
        // implements the interface directly rather than deriving from the base.

        private static void Attach(IUIToolkitScreen screen, IUIToolkitView view, IScreenNavigator navigator, ScreenOptions options)
        {
            if (screen is not IFlowDriven driven) return;

            driven.AttachView(view);
            driven.AttachNavigator(navigator);
            driven.SetOptions(options);
        }

        private static void SetState(IUIToolkitScreen screen, ScreenLifecycleState state)
        {
            if (screen is IFlowDriven driven) driven.SetState(state);
        }

        private static UniTask Bind(IUIToolkitScreen screen, ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            return screen is IFlowDriven driven ? driven.Bind(subscriptions, cancellationToken) : UniTask.CompletedTask;
        }

        private static void Activate(IUIToolkitScreen screen)
        {
            if (screen is IFlowDriven driven) driven.Activate();
        }

        private static void Deactivate(IUIToolkitScreen screen)
        {
            if (screen is IFlowDriven driven) driven.Deactivate();
        }

        private static void SuspendScreen(IUIToolkitScreen screen)
        {
            if (screen is IFlowDriven driven) driven.Suspend();
        }

        private static void ResumeScreen(IUIToolkitScreen screen)
        {
            if (screen is IFlowDriven driven) driven.Resume();
        }

        private static bool BackOnScreen(IUIToolkitScreen screen)
        {
            return screen is IFlowDriven driven && driven.Back();
        }

        #endregion

        #region Scrim

        private UnityEngine.UIElements.VisualElement CreateScrim(ScreenEntry entry, UnityEngine.UIElements.VisualElement parent)
        {
            // Stretch and picking are inline because they are what the scrim is for; the dim
            // colour is theme (--cuvara-color-scrim through cuvara-scrim--dim).
            var scrim = new UnityEngine.UIElements.VisualElement();
            scrim.name = "cuvara-scrim";
            scrim.AddToClassList(CuvaraTheme.ScrimUssClassName);
            scrim.style.position = UnityEngine.UIElements.Position.Absolute;
            scrim.style.left     = 0;
            scrim.style.top      = 0;
            scrim.style.right    = 0;
            scrim.style.bottom   = 0;

            if ((entry.Options & ScreenOptions.DimsBelow) != 0)
            {
                scrim.AddToClassList(CuvaraTheme.ScrimDimUssClassName);

                // Without a stylesheet the class alone would leave the scrim transparent.
                if (!CuvaraTheme.EnsureReachable(scrim, parent))
                    scrim.style.backgroundColor = new UnityEngine.Color(0f, 0f, 0f, 0.5f);
            }

            scrim.pickingMode = UnityEngine.UIElements.PickingMode.Position;
            scrim.RegisterCallback<UnityEngine.UIElements.PointerDownEvent>(
                _ => this.PopAsync().Forget(),
                UnityEngine.UIElements.TrickleDown.NoTrickleDown);

            return scrim;
        }

        private static void RemoveScrim(ScreenEntry entry)
        {
            if (entry.Scrim == null) return;
            entry.Scrim.RemoveFromHierarchy();
            entry.Scrim = null;
        }

        #endregion

        #region Teardown

        private void DisposeEntry(ScreenEntry entry)
        {
            RemoveScrim(entry);
            // Order matters and is not arbitrary: cancel first so anything awaiting the token
            // unwinds, then release subscriptions, then detach the view, then dispose the scope
            // that owns the screen ViewModel. Disposing the scope first would tear the ViewModel
            // out from under its own subscriptions.
            try
            {
                entry.Cancellation?.Cancel();
            }
            catch (Exception exception)
            {
                // A cancellation callback threw. Letting it escape would abandon the rest of the
                // teardown, so it is recorded and stepped over.
                this.RecordTeardownFailure(entry, "cancelling", exception);
            }

            entry.Cancellation?.Dispose();
            entry.Cancellation = null;

            try
            {
                entry.Subscriptions?.Dispose();
            }
            catch (Exception exception)
            {
                // ScreenSubscriptions releases everything and THEN rethrows an aggregate, so by
                // the time this runs nothing is still held. Recording and continuing is what
                // stops one screen's bad handler skipping every screen below it.
                this.RecordTeardownFailure(entry, "releasing subscriptions", exception);
            }

            entry.Subscriptions = null;

            try
            {
                entry.View?.DestroySelf();
            }
            catch (Exception exception)
            {
                this.RecordTeardownFailure(entry, "destroying the view", exception);
            }

            entry.View = null;

            try
            {
                entry.Scope?.Dispose();
            }
            catch (Exception exception)
            {
                this.RecordTeardownFailure(entry, "disposing the scope", exception);
            }

            entry.Scope = null;

            if (entry.Screen != null) SetState(entry.Screen, ScreenLifecycleState.Disposed);

            entry.Screen = null;
        }

        private void RecordTeardownFailure(ScreenEntry entry, string stage, Exception exception)
        {
            ++this.TeardownFailureCount;

            // Named screen, named stage. "An exception during teardown" is not actionable; "X
            // threw while releasing subscriptions" is.
            UnityEngine.Debug.LogError(
                $"{nameof(ScreenNavigator)}: {entry.Screen?.GetType().Name ?? "a screen"} threw while {stage}. "
                + $"Teardown continued. {exception}");
        }

        /// <summary>Closes everything, synchronously, without running outro transitions.</summary>
        /// <remarks>
        /// For scene teardown, where awaiting an animation is pointless and the panel may already
        /// be gone. Screens are disposed top-down so a screen never outlives one above it.
        /// </remarks>
        public void Dispose()
        {
            if (this.disposed) return;
            this.disposed = true;

            // The in-flight entry first: it is not in the stack, and it is the one holding a
            // live token that something is still awaiting.
            if (this.building != null)
            {
                var inFlight  = this.building;
                this.building = null;
                this.DisposeEntry(inFlight);
            }

            for (var i = this.stack.Count - 1; i >= 0; --i) this.DisposeEntry(this.stack[i]);

            this.stack.Clear();

            foreach (var entry in this.retained.Values) this.DisposeEntry(entry);

            this.retained.Clear();

            this.viewFactory.ClearCache();
        }

        private void ThrowIfDisposed()
        {
            if (this.disposed) throw new ObjectDisposedException(nameof(ScreenNavigator));
        }

        private async UniTask AcquireGateAsync()
        {
            // A flag rather than a semaphore: everything here runs on the main thread, so there
            // is no race to protect against — only re-entrancy from a caller that did not await.
            while (this.busy) await UniTask.Yield();

            this.busy = true;
        }

        #endregion
    }
}

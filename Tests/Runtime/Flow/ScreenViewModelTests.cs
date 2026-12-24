namespace Cuvara.UIToolkit.Flow.Tests
{
    using System;
    using System.Collections;
    using System.Threading;
    using Cuvara.UIToolkit.Core;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.Managers;
    using Cuvara.UIToolkit.View;
    using Cuvara.UIToolkit.ViewModel;
    using Cuvara.UIToolkit.VContainer;
    using Cysharp.Threading.Tasks;
    using global::VContainer;
    using NUnit.Framework;
    using Unity.Properties;
    using UnityEngine.TestTools;
    using UnityEngine.UIElements;

    #region Doubles

    internal sealed class VendorViewModel : BaseScreenViewModel<string>
    {
        private string vendor = string.Empty;

        public VendorViewModel()
        {
            this.CloseCommand = new UICommand(() => this.Nav.PopAsync().Forget());
        }

        public UICommand CloseCommand { get; }

        public int InitializeCount { get; private set; }

        public bool ViewWasBoundBeforeInitialize { get; set; }

        public Func<bool> ProbeViewBound { get; set; }

        public CancellationToken SeenLifetime { get; private set; }

        public int ActivateCount { get; private set; }

        [CreateProperty]
        public string Vendor
        {
            get => this.vendor;
            private set => this.Set(ref this.vendor, value);
        }

        protected override UniTask OnInitializeAsync(string model, ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            ++this.InitializeCount;
            this.ViewWasBoundBeforeInitialize = this.ProbeViewBound?.Invoke() ?? false;
            this.SeenLifetime = this.Lifetime;
            this.Vendor = model;
            return UniTask.CompletedTask;
        }

        protected override void OnActivate() { ++this.ActivateCount; }
    }

    internal sealed class PlainViewModel : BaseScreenViewModel
    {
    }

    internal sealed class RetainedViewModel : BaseScreenViewModel
    {
        public int InitializeCount { get; private set; }

        public bool FailNextInitialize { get; set; }

        protected override UniTask OnInitializeAsync(ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            ++this.InitializeCount;
            if (this.FailNextInitialize) throw new InvalidOperationException("reload failed");
            return UniTask.CompletedTask;
        }
    }

    internal sealed class RetainedView : BaseBindableView<RetainedViewModel>
    {
        public RetainedView(VisualTreeAsset asset) : base(asset) { }

        public int BindCount { get; private set; }

        public int UnbindCount { get; private set; }

        protected override void OnBind(RetainedViewModel viewModel, ViewBindings bindings) { ++this.BindCount; }

        protected override void OnUnbind(RetainedViewModel viewModel) { ++this.UnbindCount; }
    }

    internal sealed class FailingViewModel : BaseScreenViewModel
    {
        protected override UniTask OnInitializeAsync(ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("load failed");
        }
    }

    internal sealed class VendorView : BaseBindableView<VendorViewModel>
    {
        public VendorView(VisualTreeAsset asset) : base(asset)
        {
            this.StretchToParent();
            this.Title = this.Root.Q<Label>("title");
        }

        public Label Title { get; }

        protected override void OnBind(VendorViewModel viewModel, ViewBindings bindings)
        {
            bindings.Text(this.Title, nameof(VendorViewModel.Vendor));
        }
    }

    internal sealed class PlainView : BaseBindableView<PlainViewModel>
    {
        public PlainView(VisualTreeAsset asset) : base(asset) { }

        protected override void OnBind(PlainViewModel viewModel, ViewBindings bindings) { }
    }

    internal sealed class FailingView : BaseBindableView<FailingViewModel>
    {
        public FailingView(VisualTreeAsset asset) : base(asset) { }

        protected override void OnBind(FailingViewModel viewModel, ViewBindings bindings) { }
    }

    #endregion

    /// <summary>
    /// MVVM screens through the real navigator: a <see cref="BaseScreenViewModel"/> takes the
    /// presenter's place, and its <see cref="BaseBindableView{TViewModel}"/> is bound for exactly
    /// as long as the screen's subscriptions live.
    /// </summary>
    public class ScreenViewModelTests
    {
        private const string ViewUxmlPath = "Packages/com.cuvara.uitoolkit/Tests/Runtime/TestView.uxml";

        private VisualElement showLayer, hiddenLayer, overlayLayer;
        private FakeScopeFactory scopes;
        private ScreenRegistry registry;
        private ScreenNavigator nav;
        private VendorViewModel lastVendor;

        [SetUp]
        public void SetUp()
        {
            this.showLayer = new();
            this.hiddenLayer = new();
            this.overlayLayer = new();

            this.scopes = new();
            this.registry = new();

            this.registry.Register(typeof(VendorViewModel), typeof(VendorView), "vendor");
            this.registry.Register(typeof(PlainViewModel), typeof(VendorView), "mismatch");
            this.registry.Register(typeof(FailingViewModel), typeof(FailingView), "failing");
            this.registry.Register(typeof(RetainedViewModel), typeof(RetainedView), "retained", ScreenOptions.Retain);

            this.scopes.Bind<VendorViewModel>(() => this.lastVendor = new VendorViewModel());
            this.scopes.Bind<PlainViewModel>(() => new PlainViewModel());
            this.scopes.Bind<FailingViewModel>(() => new FailingViewModel());
            this.scopes.Bind<RetainedViewModel>(() => new RetainedViewModel());

            this.nav = new(
                this.registry,
                this.scopes,
                new UIToolkitViewFactory(new OneAssetLoader(LoadUxml(ViewUxmlPath))),
                new ViewLayers(new VisualElementViewLayer(this.showLayer),
                               new VisualElementViewLayer(this.hiddenLayer),
                               new VisualElementViewLayer(this.overlayLayer)));
        }

        [TearDown]
        public void TearDown() { this.nav?.Dispose(); }

        private VendorView TopView => (VendorView)((IUIToolkitScreenPresenter)this.nav.Top).View;

        [UnityTest]
        public IEnumerator PushingAViewModelScreen_BindsItsViewBeforeInitializing() => UniTask.ToCoroutine(async () =>
        {
            this.scopes.Bind<VendorViewModel>(() =>
            {
                var created = new VendorViewModel();
                created.ProbeViewBound = () => this.TopViewOf(created)?.IsBound ?? false;
                return this.lastVendor = created;
            });

            var viewModel = await this.nav.PushAsync<VendorViewModel, string>("smith");

            Assert.That(viewModel.State, Is.EqualTo(ScreenLifecycleState.Active));
            Assert.That(viewModel.InitializeCount, Is.EqualTo(1));
            Assert.That(viewModel.ActivateCount, Is.EqualTo(1));
            Assert.That(viewModel.Vendor, Is.EqualTo("smith"), "the model reaches OnInitializeAsync");
            Assert.That(viewModel.ViewWasBoundBeforeInitialize, Is.True, "values written while loading must reach a bound view");
            Assert.That(viewModel.SeenLifetime.CanBeCanceled, Is.True, "Lifetime is the screen's token during initialization");

            var view = this.TopView;
            Assert.That(view.IsBound, Is.True);
            Assert.That(view.ViewModel, Is.SameAs(viewModel));
        });

        private VendorView TopViewOf(VendorViewModel viewModel)
        {
            return ((IUIToolkitScreenPresenter)viewModel).View as VendorView;
        }

        [UnityTest]
        public IEnumerator PoppingTheScreen_UnbindsItsView_AndCancelsItsLifetime() => UniTask.ToCoroutine(async () =>
        {
            var viewModel = await this.nav.PushAsync<VendorViewModel, string>("smith");
            var view = this.TopView;
            var lifetime = viewModel.SeenLifetime;

            await this.nav.PopAsync();

            Assert.That(this.nav.Depth, Is.Zero);
            Assert.That(view.IsBound, Is.False, "the binding lives exactly as long as the screen");
            Assert.That(lifetime.IsCancellationRequested, Is.True);
        });

        [UnityTest]
        public IEnumerator ACommandOnTheViewModel_CanNavigate() => UniTask.ToCoroutine(async () =>
        {
            var viewModel = await this.nav.PushAsync<VendorViewModel, string>("smith");

            viewModel.CloseCommand.Execute();
            await UniTask.Yield();
            await UniTask.Yield();

            Assert.That(this.nav.Depth, Is.Zero);
        });

        [UnityTest]
        public IEnumerator AViewBoundToAnotherViewModelType_FailsWithBothNames() => UniTask.ToCoroutine(async () =>
        {
            InvalidOperationException error = null;

            try
            {
                await this.nav.PushAsync<PlainViewModel>();
            }
            catch (InvalidOperationException exception)
            {
                error = exception;
            }

            Assert.That(error, Is.Not.Null);
            StringAssert.Contains(nameof(VendorViewModel), error.Message);
            StringAssert.Contains(nameof(PlainViewModel), error.Message);
            Assert.That(this.nav.Depth, Is.Zero, "a half-built screen never reaches the stack");
        });

        [UnityTest]
        public IEnumerator AFailingInitialization_LeavesNothingOnTheStack() => UniTask.ToCoroutine(async () =>
        {
            var threw = false;

            try
            {
                await this.nav.PushAsync<FailingViewModel>();
            }
            catch (InvalidOperationException)
            {
                threw = true;
            }

            Assert.That(threw, Is.True);
            Assert.That(this.nav.Depth, Is.Zero);
            Assert.That(this.showLayer.childCount, Is.Zero);
            Assert.That(this.scopes.Disposed, Is.EqualTo(this.scopes.Created));
        });

        [UnityTest]
        public IEnumerator ReopeningARetainedScreen_RebindsTheSameViewToTheSameViewModel() => UniTask.ToCoroutine(async () =>
        {
            var first = await this.nav.PushAsync<RetainedViewModel>();
            var view = (RetainedView)((IUIToolkitScreenPresenter)first).View;
            await this.nav.PopAsync();

            // A retained screen keeps its subscriptions (and so its bindings) while hidden; the
            // navigator releases them when the screen is reopened, before the next Bind.
            Assert.That(view.IsBound, Is.True, "a hidden retained screen keeps its bindings until it is reopened");
            Assert.That(view.UnbindCount, Is.Zero);

            var second = await this.nav.PushAsync<RetainedViewModel>();

            Assert.That(second, Is.SameAs(first));
            Assert.That(second.InitializeCount, Is.EqualTo(2));
            Assert.That(view.IsBound, Is.True);
            Assert.That(view.BindCount, Is.EqualTo(2));
            Assert.That(view.UnbindCount, Is.EqualTo(1), "the old bindings are released before the rebind");
        });

        [UnityTest]
        public IEnumerator AFailingReopen_OfARetainedScreen_DisposesIt() => UniTask.ToCoroutine(async () =>
        {
            var first = await this.nav.PushAsync<RetainedViewModel>();
            await this.nav.PopAsync();
            first.FailNextInitialize = true;

            var threw = false;

            try
            {
                await this.nav.PushAsync<RetainedViewModel>();
            }
            catch (InvalidOperationException)
            {
                threw = true;
            }

            Assert.That(threw, Is.True);
            Assert.That(this.nav.Depth, Is.Zero);
            Assert.That(this.scopes.Disposed, Is.EqualTo(this.scopes.Created), "a half-reopened screen must not be orphaned");
        });

        [Test]
        public void RegisteringABindableViewWithTheWrongViewModel_FailsAtRegistration()
        {
            var builder = new ContainerBuilder();

            var error = Assert.Throws<InvalidOperationException>(() => builder.RegisterScreen<PlainViewModel, VendorView>("k"));

            StringAssert.Contains(nameof(VendorViewModel), error.Message);
            StringAssert.Contains(nameof(PlainViewModel), error.Message);
        }

        [Test]
        public void RegisteringAMatchingPair_IsAccepted()
        {
            var builder = new ContainerBuilder();

            Assert.DoesNotThrow(() => builder.RegisterScreen<VendorViewModel, VendorView>("k"));
        }

        private static VisualTreeAsset LoadUxml(string path)
        {
            #if UNITY_EDITOR
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            Assert.That(asset, Is.Not.Null, $"Could not load {path}.");
            return asset;
            #else
            Assert.Ignore("Loads its UXML through the AssetDatabase; Editor only.");
            return null;
            #endif
        }
    }
}

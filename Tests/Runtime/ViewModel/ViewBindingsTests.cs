namespace Cuvara.UIToolkit.Tests
{
    using System;
    using System.Collections;
    using Cuvara.UIToolkit.Collections;
    using Cuvara.UIToolkit.View;
    using Cuvara.UIToolkit.ViewModel;
    using Cysharp.Threading.Tasks;
    using NUnit.Framework;
    using Unity.Properties;
    using UnityEngine;
    using UnityEngine.TestTools;
    using UnityEngine.UIElements;
    using Object = UnityEngine.Object;

    /// <summary>
    /// The View half of MVVM under the REAL binding system: <see cref="BaseBindableView{TViewModel}"/>
    /// and <see cref="ViewBindings"/> on a live panel. Bindings only apply inside a panel's
    /// update loop, so these are <c>[UnityTest]</c> on a <c>UIDocument</c>.
    /// </summary>
    public class ViewBindingsTests
    {
        internal sealed class ShopRowViewModel : BindableViewModel
        {
            private string name;

            public ShopRowViewModel(string name) { this.name = name; }

            [CreateProperty]
            public string Name
            {
                get => this.name;
                set => this.Set(ref this.name, value);
            }
        }

        internal sealed class ShopViewModel : BindableViewModel
        {
            private string title = "Shop";
            private bool showError;
            private string search = string.Empty;
            private bool canBuy;
            private bool editable = true;

            public ShopViewModel()
            {
                this.Buy = new UICommand(() => ++this.BuyCount, () => this.canBuy);
            }

            public int BuyCount { get; private set; }

            public UICommand Buy { get; }

            public BindableList<ShopRowViewModel> Rows { get; } = new();

            [CreateProperty]
            public string Title
            {
                get => this.title;
                set => this.Set(ref this.title, value);
            }

            [CreateProperty]
            public bool ShowError
            {
                get => this.showError;
                set => this.Set(ref this.showError, value);
            }

            [CreateProperty]
            public string Search
            {
                get => this.search;
                set => this.Set(ref this.search, value);
            }

            [CreateProperty]
            public bool Editable
            {
                get => this.editable;
                set => this.Set(ref this.editable, value);
            }

            public bool CanBuy
            {
                get => this.canBuy;
                set
                {
                    if (this.Set(ref this.canBuy, value)) this.Buy.RaiseCanExecuteChanged();
                }
            }
        }

        internal sealed class ShopRowView : BaseBindableItemView<ShopRowViewModel>
        {
            public ShopRowView() : base(new Label()) { Made.Add(this); }

            public static readonly System.Collections.Generic.List<ShopRowView> Made = new();

            public Label NameLabel => (Label)this.Root;

            protected override void OnBind(ViewBindings bindings)
            {
                bindings.Text(this.NameLabel, nameof(ShopRowViewModel.Name));
            }
        }

        internal sealed class ShopView : BaseBindableView<ShopViewModel>
        {
            public ShopView() : base(new VisualElement())
            {
                this.Root.Add(this.TitleLabel);
                this.Root.Add(this.ErrorBox);
                this.Root.Add(this.SearchField);
                this.Root.Add(this.BuyButton);
                this.Root.Add(this.RowList);
                this.RowList.style.height = 200;
                this.RowList.fixedItemHeight = 20;
            }

            public Label TitleLabel { get; } = new();

            public VisualElement ErrorBox { get; } = new();

            public TextField SearchField { get; } = new();

            public Button BuyButton { get; } = new();

            public ListView RowList { get; } = new();

            public int UnbindCount { get; private set; }

            protected override void OnBind(ShopViewModel viewModel, ViewBindings bindings)
            {
                bindings.Text(this.TitleLabel, nameof(ShopViewModel.Title));
                bindings.Visible(this.ErrorBox, nameof(ShopViewModel.ShowError));
                bindings.Value(this.SearchField, nameof(ShopViewModel.Search));
                bindings.Enabled(this.SearchField, nameof(ShopViewModel.Editable));
                bindings.Command(this.BuyButton, viewModel.Buy);
                bindings.List(this.RowList, viewModel.Rows, () => new ShopRowView());
            }

            protected override void OnUnbind(ShopViewModel viewModel) { ++this.UnbindCount; }
        }

        private GameObject documentObject;
        private PanelSettings panelSettings;

        [TearDown]
        public void TearDown()
        {
            if (this.documentObject != null) Object.DestroyImmediate(this.documentObject);
            if (this.panelSettings != null) Object.DestroyImmediate(this.panelSettings);

            this.documentObject = null;
            this.panelSettings = null;
            ShopRowView.Made.Clear();
            LogAssert.ignoreFailingMessages = false;
        }

        private VisualElement BuildPanelRoot()
        {
            LogAssert.ignoreFailingMessages = true;

            this.panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            this.panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;

            this.documentObject = new GameObject(nameof(ViewBindingsTests));
            this.documentObject.SetActive(false);

            var uiDocument = this.documentObject.AddComponent<UIDocument>();
            uiDocument.panelSettings = this.panelSettings;

            this.documentObject.SetActive(true);

            var root = uiDocument.rootVisualElement;
            Assert.That(root, Is.Not.Null, "The UIDocument produced no root element.");
            root.style.width = 400;
            root.style.height = 400;

            return root;
        }

        private static async UniTask Settle()
        {
            for (var i = 0; i < 3; ++i) await UniTask.Yield();
        }

        private (ShopView view, ShopViewModel viewModel) BuildBoundView()
        {
            var root = this.BuildPanelRoot();
            var view = new ShopView();
            view.Root.style.flexGrow = 1;
            root.Add(view.Root);

            var viewModel = new ShopViewModel();
            view.Bind(viewModel);
            return (view, viewModel);
        }

        [UnityTest]
        public IEnumerator OneWayValues_FollowTheViewModel() => UniTask.ToCoroutine(async () =>
        {
            var (view, viewModel) = this.BuildBoundView();

            await Settle();
            Assert.That(view.TitleLabel.text, Is.EqualTo("Shop"));
            Assert.That(view.ErrorBox.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));

            viewModel.Title = "Vendor";
            viewModel.ShowError = true;
            await Settle();

            Assert.That(view.TitleLabel.text, Is.EqualTo("Vendor"));
            Assert.That(view.ErrorBox.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        });

        [UnityTest]
        public IEnumerator AnInputValue_BindsBothWays() => UniTask.ToCoroutine(async () =>
        {
            var (view, viewModel) = this.BuildBoundView();

            viewModel.Search = "sword";
            await Settle();
            Assert.That(view.SearchField.value, Is.EqualTo("sword"), "ViewModel -> field");

            view.SearchField.value = "shield";
            await Settle();
            Assert.That(viewModel.Search, Is.EqualTo("shield"), "field -> ViewModel");
        });

        [UnityTest]
        public IEnumerator AnEnabledBinding_FollowsTheViewModel() => UniTask.ToCoroutine(async () =>
        {
            var (view, viewModel) = this.BuildBoundView();

            await Settle();
            Assert.That(view.SearchField.enabledSelf, Is.True);

            viewModel.Editable = false;
            await Settle();

            Assert.That(view.SearchField.enabledSelf, Is.False, "enabledSelf must follow the bound bool");
        });

        [UnityTest]
        public IEnumerator ACommand_DrivesItsButtonsEnabledState() => UniTask.ToCoroutine(async () =>
        {
            var (view, viewModel) = this.BuildBoundView();

            Assert.That(view.BuyButton.enabledSelf, Is.False, "the command starts disabled");

            viewModel.CanBuy = true;
            Assert.That(view.BuyButton.enabledSelf, Is.True, "a CanExecute change must reach the button");

            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = view.BuyButton;
                view.BuyButton.SendEvent(submit);
            }

            await Settle();
            Assert.That(viewModel.BuyCount, Is.EqualTo(1), "a click must execute the command");
        });

        [UnityTest]
        public IEnumerator AList_ShowsItsRowsAndRefreshesOnChange() => UniTask.ToCoroutine(async () =>
        {
            var (view, viewModel) = this.BuildBoundView();

            viewModel.Rows.Add(new ShopRowViewModel("Sword"));
            viewModel.Rows.Add(new ShopRowViewModel("Shield"));
            await Settle();

            Assert.That(view.RowList.itemsSource, Is.SameAs(viewModel.Rows), "the list is handed over as-is, not copied");
            var labels = view.RowList.Query<Label>().ToList();
            Assert.That(labels.Exists(l => l.text == "Shield"), Is.True, "a row ViewModel's value must reach its row");

            viewModel.Rows[1].Name = "Tower shield";
            await Settle();

            labels = view.RowList.Query<Label>().ToList();
            Assert.That(labels.Exists(l => l.text == "Tower shield"), Is.True, "a row property change must reach the row through its binding");
        });

        [UnityTest]
        public IEnumerator Unbind_ReleasesEverything_AndTheViewStopsFollowing() => UniTask.ToCoroutine(async () =>
        {
            var (view, viewModel) = this.BuildBoundView();
            await Settle();

            var bindings = view.Bindings;
            Assert.That(bindings.LiveCount, Is.GreaterThan(0), "the view registered bindings to release");

            view.Unbind();

            Assert.That(bindings.LiveCount, Is.Zero);
            Assert.That(view.IsBound, Is.False);
            Assert.That(view.Root.dataSource, Is.Null);
            Assert.That(view.RowList.itemsSource, Is.Null);
            Assert.That(view.UnbindCount, Is.EqualTo(1));

            viewModel.Title = "after unbind";
            await Settle();
            Assert.That(view.TitleLabel.text, Is.Not.EqualTo("after unbind"));

            view.Unbind();
            Assert.That(view.UnbindCount, Is.EqualTo(1), "Unbind is idempotent");
        });

        [UnityTest]
        public IEnumerator Unbind_DisposesEveryRowView() => UniTask.ToCoroutine(async () =>
        {
            var (view, viewModel) = this.BuildBoundView();
            viewModel.Rows.Add(new ShopRowViewModel("Sword"));
            viewModel.Rows.Add(new ShopRowViewModel("Shield"));
            await Settle();

            Assert.That(ShopRowView.Made.Count, Is.GreaterThan(0), "the list must have built row views to dispose");

            view.Unbind();

            Assert.That(ShopRowView.Made.TrueForAll(row => row.IsDisposed), Is.True,
                "a row's bindings must not outlive the screen's binding");
        });

        [Test]
        public void BindingTheWrongViewModelType_NamesBothTypes()
        {
            var view = new ShopView();

            var error = Assert.Throws<InvalidOperationException>(() => view.BindTo(new ShopRowViewModel("x")));

            StringAssert.Contains(nameof(ShopViewModel), error.Message);
            StringAssert.Contains(nameof(ShopRowViewModel), error.Message);
        }

        [Test]
        public void Rebinding_ReleasesThePreviousBindingsFirst()
        {
            var view = new ShopView();
            view.Bind(new ShopViewModel());
            var first = view.Bindings;

            var second = new ShopViewModel();
            view.Bind(second);

            Assert.That(first.IsDisposed, Is.True);
            Assert.That(view.ViewModel, Is.SameAs(second));
            Assert.That(view.UnbindCount, Is.EqualTo(1));
        }

        [Test]
        public void DestroyingTheView_Unbinds()
        {
            var view = new ShopView();
            view.Bind(new ShopViewModel());

            view.DestroySelf();

            Assert.That(view.IsBound, Is.False);
        }
    }
}

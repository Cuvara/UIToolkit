namespace Cuvara.UIToolkit.Tests.Collections
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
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
    /// The item-view collection adapters: <c>ViewBindings.List</c>, <c>ViewBindings.Grid</c>
    /// and <c>ViewBindings.MultiTemplateList</c> over <see cref="BaseBindableItemView{TItem}"/>.
    /// </summary>
    /// <remarks>
    /// <para>Two layers: virtualization is a consequence of layout, but binding, recycling
    /// and disposal are plain callbacks. The
    /// callback tests drive the <see cref="ListView"/> delegates by hand on a control with no
    /// panel — deterministic, and they pin the exact contract (<c>makeItem</c> once per slot,
    /// <c>bindItem</c>/<c>unbindItem</c> on recycle, <c>destroyItem</c> disposes). The panel tests
    /// then prove the same adapters work under a real layout and that releasing the binding
    /// disposes every row view that layout built.</para>
    /// </remarks>
    public class ItemViewBindingsTests
    {
        private const float RowHeight = 20f;

        internal sealed class CellViewModel : BindableViewModel
        {
            private string name;

            public CellViewModel(string name) { this.name = name; }

            [CreateProperty]
            public string Name
            {
                get => this.name;
                set => this.Set(ref this.name, value);
            }
        }

        internal sealed class CellView : BaseBindableItemView<CellViewModel>
        {
            public CellView() : base(new Label()) { }

            public Label Label => (Label)this.Root;

            public int BoundCount { get; private set; }

            public int UnboundCount { get; private set; }

            protected override void OnBind(ViewBindings bindings)
            {
                bindings.Text(this.Label, nameof(CellViewModel.Name));
            }

            protected override void OnItemBound(CellViewModel item) { ++this.BoundCount; }

            protected override void OnItemUnbound(CellViewModel item) { ++this.UnboundCount; }
        }

        internal sealed class KindViewModel : BindableViewModel
        {
            private string name;

            public KindViewModel(string kind, string name)
            {
                this.Kind = kind;
                this.name = name;
            }

            public string Kind { get; }

            [CreateProperty]
            public string Name
            {
                get => this.name;
                set => this.Set(ref this.name, value);
            }
        }

        internal sealed class KindView : BaseBindableItemView<KindViewModel>
        {
            public KindView(string kind) : base(new Label()) { this.KindName = kind; }

            public string KindName { get; }

            protected override void OnBind(ViewBindings bindings)
            {
                bindings.Text((Label)this.Root, nameof(KindViewModel.Name));
            }
        }

        /// <summary>An item view handed a null root, which its base constructor must refuse.</summary>
        internal sealed class NullRootView : BaseBindableItemView<CellViewModel>
        {
            public NullRootView() : base((VisualElement)null) { }

            protected override void OnBind(ViewBindings bindings) { }
        }

        private readonly List<CellView> cells = new();
        private readonly List<KindView> kinds = new();

        private GameObject documentObject;
        private PanelSettings panelSettings;

        [TearDown]
        public void TearDown()
        {
            if (this.documentObject != null) Object.DestroyImmediate(this.documentObject);
            if (this.panelSettings != null) Object.DestroyImmediate(this.panelSettings);

            this.documentObject = null;
            this.panelSettings = null;
            this.cells.Clear();
            this.kinds.Clear();
            LogAssert.ignoreFailingMessages = false;
        }

        private CellView NewCell()
        {
            var view = new CellView();
            this.cells.Add(view);
            return view;
        }

        private KindView NewKind(string kind)
        {
            var view = new KindView(kind);
            this.kinds.Add(view);
            return view;
        }

        private Dictionary<string, Func<KindView>> KindFactories()
        {
            return new Dictionary<string, Func<KindView>>
            {
                ["a"] = () => this.NewKind("a"),
                ["b"] = () => this.NewKind("b"),
            };
        }

        private static BindableList<CellViewModel> Cells(int count)
        {
            return new BindableList<CellViewModel>(Enumerable.Range(0, count).Select(index => new CellViewModel($"item {index}")));
        }

        /// <summary>Rows alternate a, b, a, b… so every shell is rebound across kinds as it scrolls.</summary>
        private static BindableList<KindViewModel> Kinds(int count)
        {
            return new BindableList<KindViewModel>(Enumerable.Range(0, count).Select(index => new KindViewModel(index % 2 == 0 ? "a" : "b", $"item {index}")));
        }

        private VisualElement BuildPanelRoot()
        {
            LogAssert.ignoreFailingMessages = true;

            this.panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            this.panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;

            this.documentObject = new GameObject(nameof(ItemViewBindingsTests));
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

        private ListView BuildPanelListView()
        {
            var root = this.BuildPanelRoot();
            var listView = new ListView();
            listView.style.height = 200;
            root.Add(listView);
            return listView;
        }

        private static async UniTask Settle()
        {
            for (var i = 0; i < 3; ++i) await UniTask.Yield();
        }

        /// <summary>A longer wait for the scroll tests: ListView fills across a geometry-changed event and then a scheduled refresh.</summary>
        /// <remarks>
        /// A fixed frame count because there is no "is laid out" flag. Every caller asserts that
        /// something was realized, so a wait that is too short fails instead of passing over nothing.
        /// </remarks>
        private static async UniTask SettleLong()
        {
            await UniTask.DelayFrame(8);
        }

        /// <summary>Scrolls the list to <paramref name="offsetY"/> pixels down.</summary>
        /// <remarks>
        /// <c>ScrollToItem</c> alone is not enough: it defers to the scroller, which in a headless
        /// panel can resolve after the frames the test yields. Driving the inner ScrollView's
        /// offset as well makes the scroll a fact before the next frame; the ScrollView clamps it.
        /// </remarks>
        private static void ScrollDown(ListView listView, int index, float offsetY)
        {
            listView.ScrollToItem(index);

            var scrollView = listView.Q<ScrollView>();
            Assert.That(scrollView, Is.Not.Null, "The ListView has no ScrollView; it never built its hierarchy.");

            scrollView.scrollOffset = new Vector2(0, offsetY);
        }

        #region List callbacks, no panel

        [Test]
        public void ViewBindingsList_ReleasingTheBindingDisposesEveryRowViewAndDetachesTheList()
        {
            var listView = new ListView();
            var items = Cells(5);
            var bindings = new ViewBindings();

            bindings.List<CellViewModel, CellView>(listView, items, this.NewCell);

            Assert.That(bindings.LiveCount, Is.GreaterThan(0), "the list registered something to release");
            Assert.That(listView.itemsSource, Is.SameAs(items), "the list is handed over as-is, not copied");

            var first = listView.makeItem();
            var second = listView.makeItem();
            listView.bindItem(first, 0);
            listView.bindItem(second, 1);

            Assert.That(this.cells.Count, Is.EqualTo(2));
            Assert.That(this.cells[0].Item, Is.SameAs(items[0]));
            Assert.That(this.cells[1].Item, Is.SameAs(items[1]));

            listView.destroyItem(second);

            Assert.That(this.cells[1].IsDisposed, Is.True, "a destroyed row's view is disposed");
            Assert.That(this.cells[0].IsDisposed, Is.False, "other rows are untouched");

            bindings.Dispose();

            Assert.That(this.cells.Select(cell => cell.IsDisposed), Is.All.True, "a row's bindings must not outlive the screen's binding");
            Assert.That(listView.makeItem, Is.Null, "release left the list wired to the control");
            Assert.That(listView.bindItem, Is.Null);
            Assert.That(listView.unbindItem, Is.Null);
            Assert.That(listView.destroyItem, Is.Null);
            Assert.That(listView.itemsSource, Is.Null);

            Assert.DoesNotThrow(() => items.Add(new CellViewModel("late")), "a released binding no longer reacts to the list");
        }

        [Test]
        public void ViewBindingsList_RecyclingASlotRebindsTheSameViewInsteadOfDisposingIt()
        {
            var listView = new ListView();
            var items = Cells(5);
            var bindings = new ViewBindings();

            bindings.List<CellViewModel, CellView>(listView, items, this.NewCell);

            var row = listView.makeItem();
            listView.bindItem(row, 0);
            listView.unbindItem(row, 0);

            Assert.That(this.cells[0].Item, Is.Null, "unbinding detaches the row");
            Assert.That(this.cells[0].UnboundCount, Is.EqualTo(1));

            listView.bindItem(row, 3);

            Assert.That(this.cells.Count, Is.EqualTo(1), "recycling must not build views");
            Assert.That(this.cells[0].Item, Is.SameAs(items[3]));
            Assert.That(this.cells[0].BoundCount, Is.EqualTo(2));
            Assert.That(this.cells[0].IsDisposed, Is.False, "a live view must not be disposed while it is only being rebound");

            bindings.Dispose();
        }

        [Test]
        public void ViewBindingsList_ValidatesItsArgumentsAndRefusesUseAfterDispose()
        {
            var listView = new ListView();
            var items = Cells(1);
            var bindings = new ViewBindings();

            Assert.Throws<ArgumentNullException>(() => bindings.List<CellViewModel, CellView>(null, items, this.NewCell));
            Assert.Throws<ArgumentNullException>(() => bindings.List<CellViewModel, CellView>(listView, null, this.NewCell));
            Assert.Throws<ArgumentNullException>(() => bindings.List<CellViewModel, CellView>(listView, items, null));

            bindings.Dispose();

            Assert.Throws<ObjectDisposedException>(() => bindings.List<CellViewModel, CellView>(listView, items, this.NewCell));
            Assert.That(this.cells, Is.Empty);
        }

        #endregion

        #region Grid callbacks, no panel

        [Test]
        public void Grid_BuildsOneCellViewPerCellAndBindsARowByItemIndex()
        {
            var listView = new ListView();
            var items = Cells(7);
            using var adapter = new UIToolkitGridAdapter<CellViewModel, CellView>(listView, items, 3, this.NewCell, RowHeight);

            Assert.That(adapter.RowCount, Is.EqualTo(3), "7 items at 3 per row are 3 rows");
            Assert.That(listView.itemsSource.Count, Is.EqualTo(3), "the list view's items are the ROWS");

            var row = listView.makeItem();

            Assert.That(row.childCount, Is.EqualTo(3));
            Assert.That(this.cells.Count, Is.EqualTo(3));
            Assert.That(adapter.CreatedRowCount, Is.EqualTo(1));
            Assert.That(adapter.CreatedCellCount, Is.EqualTo(3));
            Assert.That(this.cells.Select(cell => cell.Root.parent), Is.All.SameAs(row), "every cell root sits in the row");

            listView.bindItem(row, 1);

            Assert.That(this.cells[0].Item, Is.SameAs(items[3]));
            Assert.That(this.cells[1].Item, Is.SameAs(items[4]));
            Assert.That(this.cells[2].Item, Is.SameAs(items[5]));
            Assert.That(this.cells.Select(cell => cell.BoundCount), Is.All.EqualTo(1));
        }

        [Test]
        public void Grid_RecyclingARowRebindsTheSameViewsToOtherItems()
        {
            var listView = new ListView();
            var items = Cells(9);
            using var adapter = new UIToolkitGridAdapter<CellViewModel, CellView>(listView, items, 3, this.NewCell, RowHeight);

            var row = listView.makeItem();
            listView.bindItem(row, 0);
            listView.unbindItem(row, 0);

            Assert.That(this.cells.Select(cell => cell.Item), Is.All.Null, "unbinding detaches every cell");
            Assert.That(this.cells.Select(cell => cell.UnboundCount), Is.All.EqualTo(1));

            listView.bindItem(row, 2);

            Assert.That(this.cells.Select(cell => cell.Item), Is.EqualTo(new[] { items[6], items[7], items[8] }));
            Assert.That(this.cells.Select(cell => cell.BoundCount), Is.All.EqualTo(2));
            Assert.That(adapter.CreatedCellCount, Is.EqualTo(3), "recycling must not build views");
            Assert.That(this.cells.Select(cell => cell.IsDisposed), Is.All.False, "recycling must not dispose views");
        }

        [Test]
        public void Grid_TheTrailingPartialRowHidesAndUnbindsItsUnusedCells()
        {
            var listView = new ListView();
            var items = Cells(7);
            using var adapter = new UIToolkitGridAdapter<CellViewModel, CellView>(listView, items, 3, this.NewCell, RowHeight);

            var row = listView.makeItem();
            listView.bindItem(row, 0);
            listView.unbindItem(row, 0);
            listView.bindItem(row, 2);

            Assert.That(this.cells[0].Item, Is.SameAs(items[6]));
            Assert.That(this.cells[0].Root.style.display.value, Is.EqualTo(DisplayStyle.Flex));

            foreach (var unused in this.cells.Skip(1))
            {
                Assert.That(unused.Item, Is.Null, "a cell with no item must not keep showing the previous one");
                Assert.That(unused.Root.style.display.value, Is.EqualTo(DisplayStyle.None));
            }

            listView.unbindItem(row, 2);
            listView.bindItem(row, 0);

            Assert.That(this.cells.Select(cell => cell.Root.style.display.value), Is.All.EqualTo(DisplayStyle.Flex), "a full row shows every cell again");
            Assert.That(this.cells.Select(cell => cell.Item), Is.EqualTo(new[] { items[0], items[1], items[2] }));
        }

        [Test]
        public void Grid_DestroyingARowDisposesItsCellViewsOnce()
        {
            var listView = new ListView();
            using var adapter = new UIToolkitGridAdapter<CellViewModel, CellView>(listView, Cells(6), 3, this.NewCell, RowHeight);

            var kept = listView.makeItem();
            var destroyed = listView.makeItem();
            var destroyedCells = this.cells.Skip(3).ToList();

            listView.destroyItem(destroyed);

            Assert.That(destroyedCells.Select(cell => cell.IsDisposed), Is.All.True, "a destroyed row's cells are disposed");
            Assert.That(this.cells.Take(3).Select(cell => cell.IsDisposed), Is.All.False, "other rows are untouched");
            Assert.That(kept.childCount, Is.EqualTo(3));

            adapter.Dispose();

            Assert.That(this.cells.Select(cell => cell.IsDisposed), Is.All.True);
        }

        [Test]
        public void Grid_FollowsTheListWhenItGrowsAndShrinks()
        {
            var listView = new ListView();
            var items = Cells(7);
            using var adapter = new UIToolkitGridAdapter<CellViewModel, CellView>(listView, items, 3, this.NewCell, RowHeight);

            Assert.That(adapter.RowCount, Is.EqualTo(3));

            items.Add(new CellViewModel("item 7"));
            items.Add(new CellViewModel("item 8"));
            Assert.That(adapter.RowCount, Is.EqualTo(3), "9 items still fit 3 rows");

            items.Add(new CellViewModel("item 9"));
            Assert.That(adapter.RowCount, Is.EqualTo(4));
            Assert.That(listView.itemsSource.Count, Is.EqualTo(4), "the list view sees the new row count");

            items.ReplaceAll(new[] { new CellViewModel("only") });
            Assert.That(adapter.RowCount, Is.EqualTo(1));
            Assert.That(listView.itemsSource.Count, Is.EqualTo(1));

            items.Clear();
            Assert.That(adapter.RowCount, Is.Zero);
        }

        [Test]
        public void Grid_DisposeDisposesEveryCellViewAndStopsObservingTheList()
        {
            var listView = new ListView();
            var items = Cells(6);
            var adapter = new UIToolkitGridAdapter<CellViewModel, CellView>(listView, items, 3, this.NewCell, RowHeight);

            listView.makeItem();
            listView.makeItem();

            Assert.That(this.cells.Count, Is.EqualTo(6));

            adapter.Dispose();

            Assert.That(adapter.IsDisposed, Is.True);
            Assert.That(this.cells.Select(cell => cell.IsDisposed), Is.All.True, "every cell the adapter made is disposed");
            Assert.That(listView.makeItem, Is.Null);
            Assert.That(listView.bindItem, Is.Null);
            Assert.That(listView.unbindItem, Is.Null);
            Assert.That(listView.destroyItem, Is.Null);
            Assert.That(listView.itemsSource, Is.Null);

            Assert.DoesNotThrow(() => items.Add(new CellViewModel("late")), "a disposed adapter no longer reacts to the list");
            Assert.DoesNotThrow(adapter.Dispose, "Dispose is idempotent");
        }

        [Test]
        public void Grid_ValidatesItsArguments()
        {
            var listView = new ListView();
            var items = Cells(1);

            Assert.Throws<ArgumentNullException>(() => new UIToolkitGridAdapter<CellViewModel, CellView>(null, items, 3, this.NewCell));
            Assert.Throws<ArgumentNullException>(() => new UIToolkitGridAdapter<CellViewModel, CellView>(listView, null, 3, this.NewCell));
            Assert.Throws<ArgumentNullException>(() => new UIToolkitGridAdapter<CellViewModel, CellView>(listView, items, 3, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => new UIToolkitGridAdapter<CellViewModel, CellView>(listView, items, 0, this.NewCell));
        }

        [Test]
        public void Grid_AFactoryThatReturnsNull_ThrowsAndReleasesTheCellsAlreadyBuilt()
        {
            var listView = new ListView();
            var calls = 0;

            using var adapter = new UIToolkitGridAdapter<CellViewModel, CellView>(listView, Cells(6), 3, () => ++calls < 3 ? this.NewCell() : null);

            Assert.Throws<InvalidOperationException>(() => listView.makeItem());
            Assert.That(this.cells.Count, Is.EqualTo(2));
            Assert.That(this.cells.Select(cell => cell.IsDisposed), Is.All.True, "a row that never reached the list view must not leak its cells");
        }

        #endregion

        #region MultiTemplateList callbacks, no panel

        [Test]
        public void MultiTemplate_SwapsViewsInsideTheShellAndPoolsThePreviousOne()
        {
            var listView = new ListView();
            var items = Kinds(3);
            using var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, item => item.Kind, this.KindFactories(), RowHeight);

            var shell = listView.makeItem();
            Assert.That(shell.childCount, Is.Zero, "a shell starts empty");

            listView.bindItem(shell, 0);
            Assert.That(this.kinds.Select(kind => kind.KindName), Is.EqualTo(new[] { "a" }));
            Assert.That(shell.Children().Single(), Is.SameAs(this.kinds[0].Root));
            Assert.That(this.kinds[0].Item, Is.SameAs(items[0]));

            listView.unbindItem(shell, 0);
            listView.bindItem(shell, 1);

            Assert.That(this.kinds.Select(kind => kind.KindName), Is.EqualTo(new[] { "a", "b" }));
            Assert.That(shell.Children().Single(), Is.SameAs(this.kinds[1].Root), "the shell holds exactly the view of the row's kind");
            Assert.That(this.kinds[0].Root.parent, Is.Null, "the swapped-out view leaves the shell");
            Assert.That(this.kinds[0].Item, Is.Null);
            Assert.That(adapter.PooledSlotReuseCount, Is.Zero);

            listView.unbindItem(shell, 1);
            listView.bindItem(shell, 2);

            Assert.That(this.kinds.Count, Is.EqualTo(2), "the pooled 'a' view is reused, not rebuilt");
            Assert.That(adapter.CreatedSlotCount, Is.EqualTo(2));
            Assert.That(adapter.PooledSlotReuseCount, Is.EqualTo(1));
            Assert.That(shell.Children().Single(), Is.SameAs(this.kinds[0].Root));
            Assert.That(this.kinds[0].Item, Is.SameAs(items[2]));
            Assert.That(this.kinds.Select(kind => kind.IsDisposed), Is.All.False, "swapping must not dispose views");
        }

        [Test]
        public void MultiTemplate_AKeySwitchUnbindsTheOldViewBeforePoolingIt()
        {
            var listView = new ListView();
            var items = Kinds(2);
            using var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, item => item.Kind, this.KindFactories(), RowHeight);

            var shell = listView.makeItem();

            listView.bindItem(shell, 0);

            var old = this.kinds[0];
            Assert.That(old.Item, Is.SameAs(items[0]));

            // No unbindItem in between: the list view may rebind a shell straight away.
            listView.bindItem(shell, 1);

            Assert.That(old.Item, Is.Null, "the old view is unbound when the shell switches kind");
            Assert.That(old.Root.parent, Is.Null);
            Assert.That(old.IsDisposed, Is.False);
        }

        [Test]
        public void MultiTemplate_RebindingTheSameKindKeepsTheView()
        {
            var listView = new ListView();
            var items = Kinds(5);
            using var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, item => item.Kind, this.KindFactories(), RowHeight);

            var shell = listView.makeItem();
            listView.bindItem(shell, 0);
            listView.unbindItem(shell, 0);
            listView.bindItem(shell, 2);

            Assert.That(this.kinds.Count, Is.EqualTo(1));
            Assert.That(this.kinds[0].Item, Is.SameAs(items[2]));
            Assert.That(adapter.PooledSlotReuseCount, Is.Zero);
        }

        [Test]
        public void MultiTemplate_AnUnknownKey_ThrowsNamingTheKeyAndLeavesTheShellIntact()
        {
            var listView = new ListView();
            var items = Kinds(2);
            items.Add(new KindViewModel("zzz", "stranger"));
            using var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, item => item.Kind, this.KindFactories(), RowHeight);

            var shell = listView.makeItem();
            listView.bindItem(shell, 0);
            listView.unbindItem(shell, 0);

            var thrown = Assert.Throws<KeyNotFoundException>(() => listView.bindItem(shell, 2));

            Assert.That(thrown.Message, Does.Contain("zzz"));
            Assert.That(thrown.Message, Does.Contain("a, b"), "the message lists the registered keys");
            Assert.That(shell.Children().Single(), Is.SameAs(this.kinds[0].Root), "a failed swap must not strip the shell of its view");

            Assert.DoesNotThrow(() => listView.bindItem(shell, 0), "the shell is still usable");
            Assert.That(this.kinds.Count, Is.EqualTo(1));
        }

        [Test]
        public void MultiTemplate_DestroyingAShellPoolsItsViewInsteadOfDisposingIt()
        {
            var listView = new ListView();
            var items = Kinds(2);
            using var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, item => item.Kind, this.KindFactories(), RowHeight);

            var first = listView.makeItem();
            listView.bindItem(first, 0);

            listView.destroyItem(first);

            Assert.That(this.kinds[0].IsDisposed, Is.False, "the list view destroys shells on every rebuild; the view is still good");
            Assert.That(this.kinds[0].Root.parent, Is.Null);

            var second = listView.makeItem();
            listView.bindItem(second, 0);

            Assert.That(this.kinds.Count, Is.EqualTo(1), "the next shell takes the pooled view");
            Assert.That(adapter.PooledSlotReuseCount, Is.EqualTo(1));
        }

        [Test]
        public void MultiTemplate_DisposeDisposesEveryViewIncludingPooledOnes()
        {
            var listView = new ListView();
            var items = Kinds(2);
            var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, item => item.Kind, this.KindFactories(), RowHeight);

            var shell = listView.makeItem();
            var other = listView.makeItem();
            listView.bindItem(shell, 0);
            listView.unbindItem(shell, 0);
            listView.bindItem(shell, 1);
            listView.bindItem(other, 1);

            Assert.That(this.kinds.Count, Is.EqualTo(3), "two held views and one pooled");

            adapter.Dispose();

            Assert.That(this.kinds.Select(kind => kind.IsDisposed), Is.All.True);
            Assert.That(adapter.IsDisposed, Is.True);
            Assert.That(listView.makeItem, Is.Null);
            Assert.That(listView.itemsSource, Is.Null);
            Assert.DoesNotThrow(() => items.Add(new KindViewModel("a", "late")));
            Assert.DoesNotThrow(adapter.Dispose, "Dispose is idempotent");
        }

        [Test]
        public void MultiTemplate_ValidatesItsArguments()
        {
            var listView = new ListView();
            var items = Kinds(1);
            var factories = this.KindFactories();

            Assert.Throws<ArgumentNullException>(() => new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(null, items, item => item.Kind, factories));
            Assert.Throws<ArgumentNullException>(() => new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, null, item => item.Kind, factories));
            Assert.Throws<ArgumentNullException>(() => new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, null, factories));
            Assert.Throws<ArgumentNullException>(() => new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, item => item.Kind, null));
            Assert.Throws<ArgumentException>(() => new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, item => item.Kind, new Dictionary<string, Func<KindView>>()));
            Assert.Throws<ArgumentException>(() => new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, item => item.Kind, new Dictionary<string, Func<KindView>> { ["a"] = null }));
        }

        [Test]
        public void MultiTemplate_WithoutAFixedHeightChoosesDynamicVirtualization()
        {
            var listView = new ListView { virtualizationMethod = CollectionVirtualizationMethod.FixedHeight };

            using var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, Kinds(2), item => item.Kind, this.KindFactories());

            // Not incidental: rows of different kinds have different heights, and
            // FixedHeight can express exactly one.
            Assert.That(listView.virtualizationMethod, Is.EqualTo(CollectionVirtualizationMethod.DynamicHeight));
        }

        [Test]
        public void MultiTemplate_WithAFixedHeightTakesTheFastPathInstead()
        {
            var listView = new ListView();

            using var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, Kinds(2), item => item.Kind, this.KindFactories(), RowHeight);

            Assert.That(listView.virtualizationMethod, Is.EqualTo(CollectionVirtualizationMethod.FixedHeight));
            Assert.That(listView.fixedItemHeight, Is.EqualTo(RowHeight).Within(0.001f));
        }

        [Test]
        public void ItemView_RefusesToBeBuiltAroundANullElement()
        {
            Assert.Throws<ArgumentNullException>(() => new NullRootView());
        }

        [Test]
        public void MultiTemplate_AFactoryThatReturnsNull_Throws()
        {
            var listView = new ListView();
            var factories = new Dictionary<string, Func<KindView>> { ["a"] = () => null, ["b"] = () => this.NewKind("b") };
            using var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, Kinds(2), item => item.Kind, factories, RowHeight);

            var shell = listView.makeItem();

            Assert.Throws<InvalidOperationException>(() => listView.bindItem(shell, 0));
            Assert.That(shell.childCount, Is.Zero);
        }

        #endregion

        #region ViewBindings

        [Test]
        public void ViewBindingsGrid_ReleasingTheBindingDisposesEveryRowViewAndDetachesTheList()
        {
            var listView = new ListView();
            var items = Cells(9);
            var bindings = new ViewBindings();

            bindings.Grid<CellViewModel, CellView>(listView, items, 3, this.NewCell, RowHeight);

            Assert.That(bindings.LiveCount, Is.GreaterThan(0), "the grid registered something to release");

            var rows = new[] { listView.makeItem(), listView.makeItem(), listView.makeItem() };
            for (var i = 0; i < rows.Length; ++i) listView.bindItem(rows[i], i);

            Assert.That(this.cells.Count, Is.EqualTo(9));
            Assert.That(this.cells.Select(cell => cell.Item), Is.All.Not.Null);

            bindings.Dispose();

            Assert.That(bindings.LiveCount, Is.Zero);
            Assert.That(bindings.IsDisposed, Is.True);
            Assert.That(this.cells.Select(cell => cell.IsDisposed), Is.All.True, "a row's bindings must not outlive the screen's binding");
            Assert.That(listView.itemsSource, Is.Null);
            Assert.That(listView.makeItem, Is.Null);
        }

        [Test]
        public void ViewBindingsMultiTemplateList_ReleasingTheBindingDisposesEveryRowViewIncludingPooledOnes()
        {
            var listView = new ListView();
            var items = Kinds(4);
            var bindings = new ViewBindings();

            bindings.MultiTemplateList<KindViewModel, KindView>(listView, items, item => item.Kind, this.KindFactories(), RowHeight);

            var shell = listView.makeItem();
            var other = listView.makeItem();
            listView.bindItem(shell, 0);
            listView.unbindItem(shell, 0);
            listView.bindItem(shell, 1);
            listView.bindItem(other, 1);

            Assert.That(this.kinds.Count, Is.EqualTo(3));

            bindings.Dispose();

            Assert.That(this.kinds.Select(kind => kind.IsDisposed), Is.All.True);
            Assert.That(listView.itemsSource, Is.Null);
            Assert.That(listView.makeItem, Is.Null);
        }

        [Test]
        public void ViewBindingsGridAndMultiTemplateList_AfterDispose_Throw()
        {
            var bindings = new ViewBindings();
            bindings.Dispose();

            Assert.Throws<ObjectDisposedException>(() => bindings.Grid<CellViewModel, CellView>(new ListView(), Cells(1), 3, this.NewCell));
            Assert.Throws<ObjectDisposedException>(() => bindings.MultiTemplateList<KindViewModel, KindView>(new ListView(), Kinds(1), item => item.Kind, this.KindFactories()));
            Assert.That(this.cells, Is.Empty);
            Assert.That(this.kinds, Is.Empty);
        }

        #endregion

        #region On a real panel

        [UnityTest]
        public IEnumerator List_OnAPanel_VirtualizesAndBindsEachVisibleRowThroughItsViewModel() => UniTask.ToCoroutine(async () =>
        {
            var listView = this.BuildPanelListView();
            listView.fixedItemHeight = RowHeight;
            var items = Cells(500);
            var bindings = new ViewBindings();

            bindings.List<CellViewModel, CellView>(listView, items, this.NewCell);
            await SettleLong();

            Assert.That(this.cells, Is.Not.Empty, "No row was ever built; the list view never laid out, so nothing here is being measured.");

            // The claim that matters. A ListView that is not virtualizing builds one
            // element per item, and nothing else in the API tells you that happened.
            Assert.That(this.cells.Count, Is.LessThan(100), $"{this.cells.Count} row views for 500 items in a 200px viewport: the list is not virtualizing.");

            // Bound, not merely created: the row shows its own item's text.
            var first = this.cells.FirstOrDefault(cell => cell.Item == items[0]);
            Assert.That(first, Is.Not.Null, "Row 0 is on screen but no view shows it.");
            Assert.That(first.Label.text, Is.EqualTo("item 0"));
            Assert.That(first.BoundCount, Is.GreaterThanOrEqualTo(1));

            bindings.Dispose();
        });

        [UnityTest]
        public IEnumerator List_OnAPanel_ScrollingFarDownRebindsTheSameViewsRatherThanBuildingMore() => UniTask.ToCoroutine(async () =>
        {
            var listView = this.BuildPanelListView();
            listView.fixedItemHeight = RowHeight;

            // Let the panel resolve the viewport BEFORE the source is set: the virtualization
            // controller sizes the scrollable content when it first runs, and running it
            // against a not-yet-laid-out ListView leaves the ScrollView believing the content
            // is only as tall as the handful of realized rows, so there is nothing to scroll.
            await SettleLong();

            var items = Cells(500);
            var bindings = new ViewBindings();

            bindings.List<CellViewModel, CellView>(listView, items, this.NewCell);
            await SettleLong();

            Assert.That(this.cells, Is.Not.Empty, "The list never laid out.");

            var builtAfterFirstFill = this.cells.Count;
            var boundBefore = this.cells.Where(cell => cell.Item != null).Select(cell => items.IndexOf(cell.Item)).OrderBy(index => index).ToList();

            ScrollDown(listView, 400, 400 * RowHeight);
            await SettleLong();

            Assert.That(this.cells.Count, Is.EqualTo(builtAfterFirstFill), "Scrolling built new row views; the pool is not being reused.");

            var boundAfter = this.cells.Where(cell => cell.Item != null).Select(cell => items.IndexOf(cell.Item)).OrderBy(index => index).ToList();
            Assert.That(boundAfter, Is.Not.Empty, "Nothing is bound after scrolling.");

            // The window MOVED, i.e. the same views now carry different items: the observable
            // difference between recycling and not scrolling at all. Movement rather than a
            // specific destination because in this headless panel the ScrollView clamps its
            // range to the realized rows; that is a property of the test panel, not of the list.
            Assert.That(boundAfter.Min(), Is.GreaterThan(boundBefore.Min()),
                $"The bound window did not advance. Before: [{string.Join(",", boundBefore)}]; after: [{string.Join(",", boundAfter)}].");

            Assert.That(this.cells.Any(cell => cell.BoundCount > 1), Is.True, "No view was rebound, so the scroll did not recycle anything.");

            // A view is disposed when its element dies, never on a rebind.
            Assert.That(this.cells.Select(cell => cell.IsDisposed), Is.All.False, "A live row view was disposed while it was still in use.");

            bindings.Dispose();

            Assert.That(this.cells.Select(cell => cell.IsDisposed), Is.All.True);
        });

        [UnityTest]
        public IEnumerator List_OnAPanel_AnEmptyListBuildsNothingAndRecoversWhenFilled() => UniTask.ToCoroutine(async () =>
        {
            var listView = this.BuildPanelListView();
            listView.fixedItemHeight = RowHeight;
            var items = Cells(0);
            var bindings = new ViewBindings();

            Assert.DoesNotThrow(() => bindings.List<CellViewModel, CellView>(listView, items, this.NewCell));
            await SettleLong();

            Assert.That(this.cells, Is.Empty, "An empty list built row views.");

            // Non-empty after empty still works, i.e. the empty pass did not wedge it.
            items.ReplaceAll(Cells(20));
            await SettleLong();

            Assert.That(this.cells, Is.Not.Empty, "The list never recovered from being bound to an empty source.");
            Assert.That(this.cells.Any(cell => cell.Item != null), Is.True);

            bindings.Dispose();
        });

        [UnityTest]
        public IEnumerator List_OnAPanel_ShrinkingTheListDropsTheRowsThatNoLongerExist() => UniTask.ToCoroutine(async () =>
        {
            var listView = this.BuildPanelListView();
            listView.fixedItemHeight = RowHeight;
            var items = Cells(50);
            var bindings = new ViewBindings();

            bindings.List<CellViewModel, CellView>(listView, items, this.NewCell);
            await SettleLong();

            Assert.That(this.cells.Count(cell => cell.Item != null), Is.GreaterThan(2), "The list never laid out.");

            items.ReplaceAll(Cells(2));
            await SettleLong();

            Assert.That(this.cells.Count(cell => cell.Item != null), Is.LessThanOrEqualTo(2),
                "Rows past the end of a shrunken list are still bound.");

            bindings.Dispose();
        });

        [UnityTest]
        public IEnumerator Grid_OnAPanel_VirtualizesByRowRatherThanByCell() => UniTask.ToCoroutine(async () =>
        {
            var listView = this.BuildPanelListView();
            var items = Cells(1000);
            using var adapter = new UIToolkitGridAdapter<CellViewModel, CellView>(listView, items, 4, this.NewCell, RowHeight);

            await SettleLong();

            Assert.That(adapter.RowCount, Is.EqualTo(250));
            Assert.That(this.cells, Is.Not.Empty, "The grid never laid out.");
            Assert.That(adapter.CreatedCellCount, Is.EqualTo(adapter.CreatedRowCount * 4), "every row holds exactly its cell count");
            Assert.That(adapter.CreatedRowCount, Is.LessThan(60), $"{adapter.CreatedRowCount} rows built for 250: the grid is not virtualizing.");
            Assert.That(adapter.CreatedCellCount, Is.LessThan(1000), "Every cell was built; the grid is materialising the whole list.");
        });

        [UnityTest]
        public IEnumerator Grid_OnAPanel_AnEmptyListBuildsNoCells() => UniTask.ToCoroutine(async () =>
        {
            var listView = this.BuildPanelListView();
            using var adapter = new UIToolkitGridAdapter<CellViewModel, CellView>(listView, Cells(0), 3, this.NewCell, RowHeight);

            await SettleLong();

            Assert.That(adapter.RowCount, Is.Zero);
            Assert.That(adapter.CreatedCellCount, Is.Zero, "An empty grid built cells.");
            Assert.That(this.cells, Is.Empty);
        });

        [UnityTest]
        public IEnumerator MultiTemplateList_OnAPanel_ScrollingBuildsFewViewsAndAKindSwapReusesThePool() => UniTask.ToCoroutine(async () =>
        {
            const int rowCount = 80;

            var listView = this.BuildPanelListView();
            await SettleLong();

            var items = Kinds(rowCount);

            // No fixed height: the dynamic path, which is the one this adapter defaults to.
            using var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, items, item => item.Kind, this.KindFactories());

            await SettleLong();

            Assert.That(this.kinds, Is.Not.Empty, "The multi-template list never laid out.");

            // Deliberately modest: DynamicHeight measures every row it binds, and a
            // several-hundred-row dynamic list in a headless panel trips Unity's own
            // "layout update is struggling" recursion guard. That is the cost of the
            // dynamic path, not what this test is about, so the list is sized below it.
            ScrollDown(listView, rowCount - 1, rowCount * 45f);
            await SettleLong();

            Assert.That(this.kinds.Any(kind => kind.Item != null), Is.True, "Nothing is bound after scrolling.");

            // The point of the shell-plus-pool shape: a scroll through alternating rows
            // must not build one view per row.
            Assert.That(adapter.CreatedSlotCount, Is.LessThan(rowCount / 2),
                $"{adapter.CreatedSlotCount} views built for {rowCount} rows: the pool is not being used.");

            // A pure scroll may legitimately never touch the pool: a pool is only used when a
            // shell is rebound to a row of a different kind. Rows alternate a, b, a, b and both
            // kinds here have the same height, so when the list keeps an even number of shells,
            // recycling a shell from row i to row i + N keeps its kind and no swap is needed.
            // Whether that happens depends on viewport geometry, so the scroll cannot prove
            // pooling. A one-row shift can: it moves every row down by one, so every realized
            // shell is rebound to a row of the other kind, whatever the geometry.
            Assert.That(adapter.CreatedShellCount, Is.GreaterThanOrEqualTo(2),
                "Fewer than two shells were realized, so a kind swap cannot be told from a first bind.");

            var reuseBeforeShift = adapter.PooledSlotReuseCount;

            items.Insert(0, new KindViewModel("b", "inserted"));
            await SettleLong();

            Assert.That(adapter.PooledSlotReuseCount, Is.GreaterThan(reuseBeforeShift),
                "Shifting every row by one made every shell change kind, yet no bind took a view out of a pool; the swap path builds every time.");
        });

        [UnityTest]
        public IEnumerator MultiTemplateList_OnAPanel_AnEmptyListBuildsNoViews() => UniTask.ToCoroutine(async () =>
        {
            var listView = this.BuildPanelListView();
            using var adapter = new UIToolkitMultiTemplateListAdapter<KindViewModel, KindView>(listView, Kinds(0), item => item.Kind, this.KindFactories());

            await SettleLong();

            Assert.That(adapter.CreatedSlotCount, Is.Zero, "An empty list built a row view.");
            Assert.That(this.kinds, Is.Empty);
        });

        [UnityTest]
        public IEnumerator Grid_OnAPanel_ShowsItemsRecyclesRowsAndDisposesEveryRealizedCellOnRelease() => UniTask.ToCoroutine(async () =>
        {
            var listView = this.BuildPanelListView();
            var items = Cells(300);
            var bindings = new ViewBindings();

            bindings.Grid<CellViewModel, CellView>(listView, items, 3, this.NewCell, RowHeight);
            await Settle();

            Assert.That(this.cells, Is.Not.Empty, "No cell was ever built; the list view never laid out, so nothing here is being measured.");
            Assert.That(this.cells.Count, Is.LessThan(100), $"{this.cells.Count} cell views for 300 items in a 200px viewport: the grid is not virtualizing.");

            var realized = this.cells.Count;
            Assert.That(this.cells[0].Item, Is.SameAs(items[0]), "the first cell shows the first item");
            Assert.That(this.cells[0].Label.text, Is.EqualTo("item 0"), "a row ViewModel's value must reach its cell through the binding");

            items.RemoveAt(0);
            await Settle();

            Assert.That(this.cells.Count, Is.EqualTo(realized), "a list change rebinds cells; it must not build new ones");
            Assert.That(this.cells[0].Item, Is.SameAs(items[0]));
            Assert.That(this.cells[0].Label.text, Is.EqualTo("item 1"));

            bindings.Dispose();

            Assert.That(this.cells.Count, Is.EqualTo(realized));
            Assert.That(this.cells.Select(cell => cell.IsDisposed), Is.All.True, "releasing the binding disposes every cell view");
            Assert.That(listView.itemsSource, Is.Null);
        });

        [UnityTest]
        public IEnumerator Grid_OnAPanel_ShowsAShortListWithItsTrailingCellsHidden() => UniTask.ToCoroutine(async () =>
        {
            var listView = this.BuildPanelListView();
            var items = Cells(7);
            var bindings = new ViewBindings();

            bindings.Grid<CellViewModel, CellView>(listView, items, 3, this.NewCell, RowHeight);
            await Settle();

            Assert.That(this.cells.Count, Is.GreaterThanOrEqualTo(9), "7 items at 3 per row are 3 rows of 3 cells, all within the viewport");

            var shown = this.cells.Where(cell => cell.Item != null).ToList();
            var hidden = this.cells.Where(cell => cell.Root.style.display.value == DisplayStyle.None).ToList();

            Assert.That(shown.Count, Is.EqualTo(7));
            Assert.That(hidden.Count, Is.EqualTo(2), "the two unused cells of the trailing row are hidden");
            Assert.That(hidden.Select(cell => cell.Item), Is.All.Null, "a hidden cell shows no item");

            bindings.Dispose();

            Assert.That(this.cells.Select(cell => cell.IsDisposed), Is.All.True);
        });

        [UnityTest]
        public IEnumerator MultiTemplateList_OnAPanel_ShowsEachKindAndDisposesEveryViewOnRelease() => UniTask.ToCoroutine(async () =>
        {
            var listView = this.BuildPanelListView();
            var items = Kinds(60);
            var bindings = new ViewBindings();

            bindings.MultiTemplateList<KindViewModel, KindView>(listView, items, item => item.Kind, this.KindFactories(), RowHeight);
            await Settle();

            Assert.That(this.kinds, Is.Not.Empty, "No row view was ever built; the list view never laid out, so nothing here is being measured.");
            Assert.That(this.kinds.Count, Is.LessThan(60), $"{this.kinds.Count} row views for 60 items in a 200px viewport: the list is not virtualizing.");
            Assert.That(this.kinds.Select(kind => kind.KindName).Distinct().OrderBy(name => name), Is.EqualTo(new[] { "a", "b" }), "both kinds of row are realized");

            var first = this.kinds.First(kind => kind.Item == items[0]);
            Assert.That(first.KindName, Is.EqualTo("a"));
            Assert.That(((Label)first.Root).text, Is.EqualTo("item 0"));

            var built = this.kinds.Count;

            items.ReplaceAll(Kinds(60).Reverse());
            await Settle();

            Assert.That(this.kinds.Count, Is.LessThanOrEqualTo(built + 2), "a reset reuses pooled views instead of building a fresh set per row");

            bindings.Dispose();

            Assert.That(this.kinds.Select(kind => kind.IsDisposed), Is.All.True, "releasing the binding disposes every row view, pooled ones included");
            Assert.That(listView.itemsSource, Is.Null);
        });

        #endregion
    }
}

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
    /// The MVVM item-view path of the collection adapters: <c>ViewBindings.Grid</c> and
    /// <c>ViewBindings.MultiTemplateList</c> over <see cref="BaseBindableItemView{TItem}"/>.
    /// </summary>
    /// <remarks>
    /// <para>Two layers, for the reason the presenter-based tests give: virtualization is a
    /// consequence of layout, but binding, recycling and disposal are plain callbacks. The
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

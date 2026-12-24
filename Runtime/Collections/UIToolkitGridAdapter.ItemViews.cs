namespace Cuvara.UIToolkit.Collections
{
    using System;
    using System.Collections.Generic;
    using Cuvara.UIToolkit.ViewModel;
    using UnityEngine.UIElements;

    /// <summary>
    /// A grid of <see cref="BaseBindableItemView{TItem}"/> cells over a virtualizing
    /// <see cref="ListView"/> whose items are the ROWS.
    /// </summary>
    /// <remarks>
    /// <para>Bind it from a View with <c>ViewBindings.Grid</c>; construct it directly only
    /// when there is no <c>ViewBindings</c> to own it. Like <c>ViewBindings.List</c>, it
    /// takes the <see cref="BindableList{T}"/> as-is, builds each cell view once per slot with
    /// <c>createItemView</c>, rebinds it with <see cref="BaseBindableItemView{TItem}.BindItem"/>
    /// and <see cref="BaseBindableItemView{TItem}.UnbindItem"/> as the row recycles, and
    /// refreshes whenever the list changes.</para>
    ///
    /// <para><b>Why a ListView of rows.</b> UI Toolkit 6000.3 ships no virtualizing grid.
    /// <see cref="MultiColumnListView"/> is not one — its columns are fields of a single item,
    /// sized and reordered by a header, not cells of a flow. A <see cref="ScrollView"/> with
    /// <c>flex-wrap: wrap</c> is a real grid but has no virtualization at all: 500 cells means
    /// 500 live elements. So the grid is a list of rows: <c>itemsSource</c> is the row count,
    /// one element is created per visible ROW, and each holds <see cref="CellsPerRow"/> cell
    /// views. The trailing partial row hides its unused cells with <c>display: none</c> and
    /// unbinds them, so no cell keeps showing a stale item.</para>
    ///
    /// <para><b>Ownership.</b> Every cell view this adapter made is disposed exactly once:
    /// when its row is destroyed by the list view, or when the adapter is disposed. Disposing
    /// the adapter also unsubscribes from the list and detaches the list view's callbacks.</para>
    ///
    /// <para>Virtualization is <see cref="CollectionVirtualizationMethod.FixedHeight"/> when
    /// <c>fixedRowHeight</c> is set: every row of a grid has the same height by construction,
    /// so the dynamic path would be measuring rows it already knows the size of.</para>
    /// </remarks>
    /// <typeparam name="TItem">The cell ViewModel.</typeparam>
    /// <typeparam name="TItemView">The cell view.</typeparam>
    public sealed class UIToolkitGridAdapter<TItem, TItemView> : IDisposable
        where TItem : class
        where TItemView : BaseBindableItemView<TItem>
    {
        /// <summary>USS class put on the row element, so a project can style the row flow.</summary>
        public const string RowUssClassName = "cuvara-grid-row";

        /// <summary>USS class put on each cell view's root.</summary>
        public const string CellUssClassName = "cuvara-grid-cell";

        private readonly ListView listView;
        private readonly BindableList<TItem> items;
        private readonly Func<TItemView> createItemView;
        private readonly Dictionary<VisualElement, TItemView[]> rowToViews = new();
        private readonly List<int> rowIndex = new();

        /// <param name="listView">The control to drive. Its callbacks are overwritten.</param>
        /// <param name="items">The cells' ViewModels. Handed over as-is and observed through <see cref="BindableList{T}.Changed"/>.</param>
        /// <param name="cellsPerRow">Cells per row. Fixed for the life of the adapter.</param>
        /// <param name="createItemView">Builds one cell view. Runs <see cref="CellsPerRow"/> times per row element, not once per item.</param>
        /// <param name="fixedRowHeight">Row height in pixels; <c>0</c> leaves the control's own virtualization settings alone.</param>
        public UIToolkitGridAdapter(ListView listView, BindableList<TItem> items, int cellsPerRow, Func<TItemView> createItemView, float fixedRowHeight = 0f)
        {
            this.listView = listView ?? throw new ArgumentNullException(nameof(listView));
            this.items = items ?? throw new ArgumentNullException(nameof(items));
            this.createItemView = createItemView ?? throw new ArgumentNullException(nameof(createItemView));

            if (cellsPerRow <= 0) throw new ArgumentOutOfRangeException(nameof(cellsPerRow), cellsPerRow, "A grid needs at least one cell per row.");
            this.CellsPerRow = cellsPerRow;

            if (fixedRowHeight > 0f)
            {
                this.listView.virtualizationMethod = CollectionVirtualizationMethod.FixedHeight;
                this.listView.fixedItemHeight = fixedRowHeight;
            }

            this.SyncRowCount();

            this.listView.makeItem = this.MakeRow;
            this.listView.bindItem = this.BindRow;
            this.listView.unbindItem = this.UnbindRow;
            this.listView.destroyItem = this.DestroyRow;
            this.listView.itemsSource = this.rowIndex;

            this.items.Changed += this.OnChanged;
        }

        /// <summary>The <see cref="ListView"/> this adapter drives.</summary>
        public ListView ListView => this.listView;

        /// <summary>The cell ViewModels shown.</summary>
        public BindableList<TItem> Items => this.items;

        /// <summary>Cells per row.</summary>
        public int CellsPerRow { get; }

        /// <summary>The number of rows the current items occupy.</summary>
        public int RowCount => this.rowIndex.Count;

        /// <summary>How many row elements were ever allocated. Stays far below <see cref="RowCount"/> on a virtualizing grid.</summary>
        public int CreatedRowCount { get; private set; }

        /// <summary>How many cell views were ever built. Equals <see cref="CreatedRowCount"/> times <see cref="CellsPerRow"/>.</summary>
        public int CreatedCellCount { get; private set; }

        /// <summary>Whether <see cref="Dispose"/> has run.</summary>
        public bool IsDisposed { get; private set; }

        #region ListView callbacks

        private VisualElement MakeRow()
        {
            var row = new VisualElement { name = RowUssClassName };
            row.AddToClassList(RowUssClassName);
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexGrow = 1;

            var views = new TItemView[this.CellsPerRow];

            try
            {
                for (var cell = 0; cell < this.CellsPerRow; ++cell)
                {
                    var view = this.createItemView() ?? throw new InvalidOperationException($"The item view factory for {this.listView.name} returned null.");
                    views[cell] = view;

                    var root = view.Root;
                    root.AddToClassList(CellUssClassName);

                    // Equal share of the row width: the grid part of "grid".
                    root.style.flexGrow = 1;
                    root.style.flexBasis = 0;

                    row.Add(root);
                    ++this.CreatedCellCount;
                }
            }
            catch
            {
                // A row that never reaches the list view is never destroyed by it: release the cells made so far.
                foreach (var view in views)
                {
                    view?.Dispose();
                }

                throw;
            }

            this.rowToViews[row] = views;
            ++this.CreatedRowCount;

            return row;
        }

        private void BindRow(VisualElement row, int rowNumber)
        {
            if (!this.rowToViews.TryGetValue(row, out var views))
            {
                throw new InvalidOperationException($"{nameof(UIToolkitGridAdapter<TItem, TItemView>)} was asked to bind a row it did not create.");
            }

            for (var cell = 0; cell < views.Length; ++cell)
            {
                var view = views[cell];
                var index = rowNumber * this.CellsPerRow + cell;

                if (index >= this.items.Count)
                {
                    // Trailing partial row: nothing to show, and leaving the previous item on screen is the bug this prevents.
                    view.UnbindItem();
                    view.Root.style.display = DisplayStyle.None;
                    continue;
                }

                view.Root.style.display = DisplayStyle.Flex;
                view.BindItem(this.items[index]);
            }
        }

        private void UnbindRow(VisualElement row, int rowNumber)
        {
            if (!this.rowToViews.TryGetValue(row, out var views)) return;

            foreach (var view in views) view.UnbindItem();
        }

        private void DestroyRow(VisualElement row)
        {
            if (!this.rowToViews.Remove(row, out var views)) return;

            ItemViewDisposal.DisposeAll(views, "One or more grid cells threw while being released.");
        }

        #endregion

        private void OnChanged(BindableListChange change)
        {
            if (this.IsDisposed) return;

            this.SyncRowCount();

            // RefreshItems also picks up a changed row count; the source list is mutated in place, never replaced.
            this.listView.RefreshItems();
        }

        private void SyncRowCount()
        {
            var rows = (this.items.Count + this.CellsPerRow - 1) / this.CellsPerRow;

            while (this.rowIndex.Count < rows) this.rowIndex.Add(this.rowIndex.Count);

            if (this.rowIndex.Count > rows) this.rowIndex.RemoveRange(rows, this.rowIndex.Count - rows);
        }

        /// <summary>Stops observing the list, detaches the list view and disposes every cell view this adapter made. Idempotent.</summary>
        public void Dispose()
        {
            if (this.IsDisposed) return;
            this.IsDisposed = true;

            this.items.Changed -= this.OnChanged;

            try
            {
                // Same order as ViewBindings.List: the list view may destroy realized rows while its source is cleared.
                this.listView.itemsSource = null;
                this.listView.makeItem = null;
                this.listView.bindItem = null;
                this.listView.unbindItem = null;
                this.listView.destroyItem = null;
            }
            finally
            {
                // A destroyItem or unbindItem that throws must not leave the other cell views alive.
                var remaining = new List<TItemView>();

                foreach (var views in this.rowToViews.Values) remaining.AddRange(views);

                this.rowToViews.Clear();
                this.rowIndex.Clear();

                ItemViewDisposal.DisposeAll(remaining, "One or more grid cells threw while being released.");
            }
        }
    }
}

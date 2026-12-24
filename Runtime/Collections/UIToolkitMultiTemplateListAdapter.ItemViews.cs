namespace Cuvara.UIToolkit.Collections
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Cuvara.UIToolkit.ViewModel;
    using UnityEngine.UIElements;

    /// <summary>
    /// Heterogeneous rows of <see cref="BaseBindableItemView{TItem}"/>, each kind with its own
    /// view factory, over one virtualizing <see cref="ListView"/>.
    /// </summary>
    /// <remarks>
    /// <para>Bind it from a View with <c>ViewBindings.MultiTemplateList</c>. The row ViewModels
    /// share a base type <typeparamref name="TItem"/>; <c>templateOf</c> maps each one to a key
    /// into <c>itemViewFactories</c>, and every kind's view derives from
    /// <c>BaseBindableItemView&lt;TItem&gt;</c> (it downcasts <c>Item</c> itself). A row model
    /// needs no view type of its own — the factory is the only place a view is
    /// named.</para>
    ///
    /// <para><b>The awkward case, and the shape chosen for it.</b> A <see cref="ListView"/>
    /// has exactly ONE <c>makeItem</c>, so the obvious readings of "heterogeneous rows" have
    /// to be weighed:</para>
    ///
    /// <list type="number">
    /// <item><description><b>A superset element with toggled <c>display</c></b> — clone
    /// every kind into every row and show one. Rejected: the cost is
    /// <i>kinds × pooled elements</i>, so adding a fourth row kind makes every existing row
    /// heavier whether or not it is ever that kind, and the hidden subtrees still take part
    /// in style resolution.</description></item>
    /// <item><description><b><see cref="TreeView"/></b> — rejected. <c>TreeView</c> models
    /// <i>hierarchy</i>: expand/collapse state, indentation, an id per item. It has the same
    /// single <c>makeItem</c>, so it does not solve heterogeneity and costs a flat list a data
    /// model it has no use for.</description></item>
    /// <item><description><b>An empty shell plus per-key pools</b> — chosen.</description></item>
    /// </list>
    ///
    /// <para><b>Shape: an empty shell plus per-key pools.</b> <c>makeItem</c> returns a bare
    /// container; binding a row either rebinds the view the shell already holds (same key) or
    /// returns that view to its key's pool and takes one from the pool the new row wants, building it with the factory only
    /// when the pool is empty. Cost is bounded by what is on screen, and a scroll through a run
    /// of same-kind rows never touches the pools.</para>
    ///
    /// <para><b>Ownership.</b> Views are built once per slot and disposed exactly once, when
    /// the adapter is disposed — pooled views included. A shell destroyed by the list view
    /// returns its view to the pool rather than disposing it, because the list view destroys
    /// elements whenever it rebuilds and the views are still good for the next build.</para>
    ///
    /// <para>Virtualization is <see cref="CollectionVirtualizationMethod.DynamicHeight"/>
    /// unless <c>fixedItemHeight</c> is given, and this is the deliberate exception to the
    /// fixed-height rule the grid follows. Rows of different kinds have different heights —
    /// that is what makes them different kinds — and <c>FixedHeight</c> can express exactly one
    /// height for the whole list. The dynamic path is slower; it is used because the
    /// alternative is wrong. A caller whose kinds genuinely share a height can pass
    /// <c>fixedItemHeight</c> and get the fast path back.</para>
    /// </remarks>
    /// <typeparam name="TItem">The shared row ViewModel base type.</typeparam>
    /// <typeparam name="TItemView">The shared row view base type.</typeparam>
    public sealed class UIToolkitMultiTemplateListAdapter<TItem, TItemView> : IDisposable
        where TItem : class
        where TItemView : BaseBindableItemView<TItem>
    {
        /// <summary>USS class on the shell element each row is swapped inside.</summary>
        public const string ShellUssClassName = "cuvara-multi-template-shell";

        private sealed class Slot
        {
            public string Key;
            public TItemView View;
        }

        private readonly ListView listView;
        private readonly BindableList<TItem> items;
        private readonly Func<TItem, string> templateOf;
        private readonly Dictionary<string, Func<TItemView>> factories;
        private readonly Dictionary<string, Stack<Slot>> pools = new();
        private readonly Dictionary<VisualElement, Slot> shellToSlot = new();
        private readonly List<Slot> allSlots = new();

        /// <param name="listView">The control to drive. Its callbacks are overwritten.</param>
        /// <param name="items">The rows' ViewModels. Handed over as-is and observed through <see cref="BindableList{T}.Changed"/>.</param>
        /// <param name="templateOf">The factory key a row wants.</param>
        /// <param name="itemViewFactories">View factory per key. Copied; later edits to the caller's dictionary are not seen.</param>
        /// <param name="fixedItemHeight">Non-zero switches this list to the fixed-height fast path. Only correct when every kind really is that tall.</param>
        public UIToolkitMultiTemplateListAdapter(
            ListView listView,
            BindableList<TItem> items,
            Func<TItem, string> templateOf,
            IReadOnlyDictionary<string, Func<TItemView>> itemViewFactories,
            float fixedItemHeight = 0f)
        {
            this.listView = listView ?? throw new ArgumentNullException(nameof(listView));
            this.items = items ?? throw new ArgumentNullException(nameof(items));
            this.templateOf = templateOf ?? throw new ArgumentNullException(nameof(templateOf));

            if (itemViewFactories == null) throw new ArgumentNullException(nameof(itemViewFactories));
            if (itemViewFactories.Count == 0) throw new ArgumentException("A multi-template list needs at least one item view factory.", nameof(itemViewFactories));

            this.factories = itemViewFactories.ToDictionary(
                pair => pair.Key,
                pair => pair.Value ?? throw new ArgumentException($"The item view factory '{pair.Key}' is null.", nameof(itemViewFactories)));

            if (fixedItemHeight > 0f)
            {
                this.listView.virtualizationMethod = CollectionVirtualizationMethod.FixedHeight;
                this.listView.fixedItemHeight = fixedItemHeight;
            }
            else
            {
                this.listView.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
            }

            this.listView.makeItem = this.MakeShell;
            this.listView.bindItem = this.BindShell;
            this.listView.unbindItem = this.UnbindShell;
            this.listView.destroyItem = this.DestroyShell;
            this.listView.itemsSource = this.items;

            this.items.Changed += this.OnChanged;
        }

        /// <summary>The <see cref="ListView"/> this adapter drives.</summary>
        public ListView ListView => this.listView;

        /// <summary>The row ViewModels shown.</summary>
        public BindableList<TItem> Items => this.items;

        /// <summary>How many shell elements <c>makeItem</c> ever produced.</summary>
        public int CreatedShellCount { get; private set; }

        /// <summary>How many row views were ever built. The number the pooling exists to hold down.</summary>
        public int CreatedSlotCount { get; private set; }

        /// <summary>How many times a bind took a view out of a pool instead of building one.</summary>
        public int PooledSlotReuseCount { get; private set; }

        /// <summary>Whether <see cref="Dispose"/> has run.</summary>
        public bool IsDisposed { get; private set; }

        #region ListView callbacks

        private VisualElement MakeShell()
        {
            var shell = new VisualElement { name = ShellUssClassName };
            shell.AddToClassList(ShellUssClassName);
            shell.style.flexGrow = 1;

            ++this.CreatedShellCount;
            return shell;
        }

        private void BindShell(VisualElement shell, int index)
        {
            if (index < 0 || index >= this.items.Count) return;

            var item = this.items[index];

            if (item == null) throw new InvalidOperationException($"Row {index} of a multi-template list is null; a row ViewModel must at least say which view it wants.");

            var key = this.templateOf(item) ?? throw new InvalidOperationException($"The template key of row {index} ({item.GetType().Name}) is null.");

            this.shellToSlot.TryGetValue(shell, out var current);

            if (current == null || current.Key != key)
            {
                // Take the new slot before letting go of the old one: a missing factory or a
                // factory that throws must not leave the shell holding a view that is also in a pool.
                var slot = this.Rent(key, item);

                if (current != null)
                {
                    current.View.UnbindItem();
                    current.View.Root.RemoveFromHierarchy();
                    this.Pool(current.Key).Push(current);
                }

                shell.Add(slot.View.Root);
                this.shellToSlot[shell] = slot;
                current = slot;
            }

            current.View.BindItem(item);
        }

        private void UnbindShell(VisualElement shell, int index)
        {
            if (this.shellToSlot.TryGetValue(shell, out var slot)) slot.View.UnbindItem();
        }

        private void DestroyShell(VisualElement shell)
        {
            // The view the shell holds goes back to its pool rather than being disposed: the list
            // view destroys elements when its source is rebuilt, and the views are still good for
            // the next build. Everything is disposed for real in Dispose().
            if (!this.shellToSlot.Remove(shell, out var slot)) return;

            slot.View.UnbindItem();
            slot.View.Root.RemoveFromHierarchy();
            this.Pool(slot.Key).Push(slot);
        }

        #endregion

        #region Slots

        private Stack<Slot> Pool(string key)
        {
            if (!this.pools.TryGetValue(key, out var pool)) this.pools[key] = pool = new Stack<Slot>();
            return pool;
        }

        private Slot Rent(string key, TItem item)
        {
            var pool = this.Pool(key);

            if (pool.Count > 0)
            {
                ++this.PooledSlotReuseCount;
                return pool.Pop();
            }

            if (!this.factories.TryGetValue(key, out var factory))
            {
                throw new KeyNotFoundException(
                    $"No item view factory registered under '{key}', wanted by {item.GetType().Name}. Registered: {string.Join(", ", this.factories.Keys.OrderBy(name => name))}.");
            }

            var view = factory() ?? throw new InvalidOperationException($"The item view factory '{key}' returned null.");
            view.Root.style.flexGrow = 1;

            var slot = new Slot { Key = key, View = view };

            this.allSlots.Add(slot);
            ++this.CreatedSlotCount;

            return slot;
        }

        #endregion

        private void OnChanged(BindableListChange change)
        {
            if (this.IsDisposed) return;

            this.listView.RefreshItems();
        }

        /// <summary>Stops observing the list, detaches the list view and disposes every row view this adapter made, pooled ones included. Idempotent.</summary>
        public void Dispose()
        {
            if (this.IsDisposed) return;
            this.IsDisposed = true;

            this.items.Changed -= this.OnChanged;

            var views = this.allSlots.Select(slot => slot.View).ToList();

            try
            {
                // Same order as ViewBindings.List: the list view may destroy realized shells while its source is cleared.
                this.listView.itemsSource = null;
                this.listView.makeItem = null;
                this.listView.bindItem = null;
                this.listView.unbindItem = null;
                this.listView.destroyItem = null;
            }
            finally
            {
                // A destroyItem or unbindItem that throws must not leave the other row views alive.
                this.allSlots.Clear();
                this.pools.Clear();
                this.shellToSlot.Clear();

                ItemViewDisposal.DisposeAll(views, "One or more list rows threw while being released.");
            }
        }
    }
}

namespace Cuvara.UIToolkit.Collections
{
    using System;
    using Cuvara.UIToolkit.View;
    using UnityEngine.UIElements;

    /// <summary>
    /// One row of a bound list: built once per visible slot, re-pointed at a different row
    /// ViewModel as the list recycles.
    /// </summary>
    /// <remarks>
    /// <para>Declare bindings once, in <see cref="OnBind"/>, with paths relative to the row
    /// ViewModel (<c>nameof(RowVm.Name)</c>). Recycling only moves <see cref="Root"/>'s data
    /// source, so a slot scrolled onto a new row re-evaluates its bindings without being
    /// rebuilt and without registering anything again.</para>
    ///
    /// <para>For a row button, <see cref="ViewBindings.Clicked"/> with the current
    /// <see cref="Item"/>: <c>b.Clicked(this.Buy, () =&gt; parent.Buy.Execute(this.Item))</c>,
    /// where <c>parent</c> is passed to the item view's constructor by the screen view's
    /// factory lambda.</para>
    ///
    /// <para>Shown through <c>ViewBindings.List</c> (a <c>ListView</c>), <c>ViewBindings.Grid</c>
    /// (cells in rows) or <c>ViewBindings.MultiTemplateList</c> (a different row view per kind
    /// of item), which own construction, binding and disposal.</para>
    /// </remarks>
    /// <typeparam name="TItem">The row ViewModel type.</typeparam>
    public abstract class BaseBindableItemView<TItem> : IDisposable
        where TItem : class
    {
        private readonly ViewBindings bindings = new();
        private bool bound;

        /// <summary>Builds a row around an already-constructed root element.</summary>
        protected BaseBindableItemView(VisualElement root)
        {
            this.Root = root ?? throw new ArgumentNullException(nameof(root));
        }

        /// <summary>Builds a row by cloning <paramref name="visualTreeAsset"/>.</summary>
        protected BaseBindableItemView(VisualTreeAsset visualTreeAsset)
            : this(visualTreeAsset != null ? visualTreeAsset.CloneTree() : throw new ArgumentNullException(nameof(visualTreeAsset)))
        {
        }

        /// <summary>The row's root element.</summary>
        public VisualElement Root { get; }

        /// <summary>The row ViewModel currently shown; null while the slot is unbound.</summary>
        public TItem Item { get; private set; }

        /// <summary>Points this slot at <paramref name="item"/>.</summary>
        public void BindItem(TItem item)
        {
            if (!this.bound)
            {
                // Bindings are declared lazily on first bind rather than in the base
                // constructor, so a subclass's own constructor (element queries) has run.
                this.OnBind(this.bindings);
                this.bound = true;
            }

            this.Item = item;
            this.Root.dataSource = item;
            this.OnItemBound(item);
        }

        /// <summary>Detaches this slot from its row.</summary>
        /// <remarks>
        /// The data source is deliberately left on the last row. Clearing it would make the
        /// row's bindings resolve against the inherited source — the screen ViewModel — so a
        /// pooled slot could show a screen property that happens to share a row property's
        /// name. The slot is hidden until it is bound again; <see cref="Dispose"/> clears it.
        /// </remarks>
        public void UnbindItem()
        {
            var previous = this.Item;
            this.Item = null;
            if (previous != null) this.OnItemUnbound(previous);
        }

        /// <summary>Declare the row's bindings, relative to the row ViewModel. Runs once per slot.</summary>
        protected abstract void OnBind(ViewBindings bindings);

        /// <summary>The slot now shows <paramref name="item"/>. Optional.</summary>
        protected virtual void OnItemBound(TItem item)
        {
        }

        /// <summary>The slot stopped showing <paramref name="item"/>. Optional.</summary>
        protected virtual void OnItemUnbound(TItem item)
        {
        }

        /// <summary>Releases the row's bindings.</summary>
        public void Dispose()
        {
            this.bindings.Dispose();
            this.Item = null;
            this.Root.dataSource = null;
        }

        /// <summary>Whether <see cref="Dispose"/> has run.</summary>
        public bool IsDisposed => this.bindings.IsDisposed;
    }
}

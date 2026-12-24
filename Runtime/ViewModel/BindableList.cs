namespace Cuvara.UIToolkit.ViewModel
{
    using System;
    using System.Collections;
    using System.Collections.Generic;

    /// <summary>What happened to a <see cref="BindableList{T}"/>.</summary>
    public enum BindableListChangeKind
    {
        /// <summary>One item was inserted at <see cref="BindableListChange.Index"/>.</summary>
        Add,

        /// <summary>One item was removed from <see cref="BindableListChange.Index"/>.</summary>
        Remove,

        /// <summary>The item at <see cref="BindableListChange.Index"/> was replaced.</summary>
        Replace,

        /// <summary>One item moved from <see cref="BindableListChange.Index"/> to <see cref="BindableListChange.ToIndex"/>.</summary>
        Move,

        /// <summary>The whole content changed (clear, replace-all).</summary>
        Reset,
    }

    /// <summary>A change notification from a <see cref="BindableList{T}"/>.</summary>
    public readonly struct BindableListChange
    {
        public BindableListChange(BindableListChangeKind kind, int index, int toIndex = -1)
        {
            this.Kind = kind;
            this.Index = index;
            this.ToIndex = toIndex;
        }

        public BindableListChangeKind Kind { get; }

        /// <summary>The affected index; -1 for <see cref="BindableListChangeKind.Reset"/>.</summary>
        public int Index { get; }

        /// <summary>The destination of a <see cref="BindableListChangeKind.Move"/>; -1 otherwise.</summary>
        public int ToIndex { get; }
    }

    /// <summary>
    /// A list a ViewModel exposes and a View shows in a <c>ListView</c>: it raises
    /// <see cref="Changed"/> on every mutation.
    /// </summary>
    /// <remarks>
    /// <para>It implements the non-generic <see cref="IList"/> because that is what
    /// <c>ListView.itemsSource</c> takes, so the View hands the instance over as-is — no copy.
    /// <c>ViewBindings.List</c> subscribes to <see cref="Changed"/> and refreshes the list
    /// view; the ViewModel never touches the control.</para>
    ///
    /// <para>Expose it as a get-only property created in the constructor. The View captures
    /// the instance at bind time; replacing the instance would leave the View showing the old
    /// one. To swap the content use <see cref="ReplaceAll"/>, which raises one
    /// <see cref="BindableListChangeKind.Reset"/> instead of one event per item.</para>
    ///
    /// <para>Not thread-safe, deliberately: main thread only, like every ViewModel.</para>
    /// </remarks>
    /// <typeparam name="T">The item type, typically a row ViewModel.</typeparam>
    public sealed class BindableList<T> : IList<T>, IReadOnlyList<T>, IList
    {
        private readonly List<T> items;

        public BindableList()
        {
            this.items = new List<T>();
        }

        public BindableList(IEnumerable<T> initial)
        {
            this.items = initial == null ? new List<T>() : new List<T>(initial);
        }

        /// <summary>Raised after every mutation.</summary>
        public event Action<BindableListChange> Changed;

        public int Count => this.items.Count;

        public bool IsReadOnly => false;

        bool IList.IsFixedSize => false;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        public T this[int index]
        {
            get => this.items[index];
            set
            {
                if (EqualityComparer<T>.Default.Equals(this.items[index], value)) return;

                this.items[index] = value;
                this.Raise(BindableListChangeKind.Replace, index);
            }
        }

        object IList.this[int index]
        {
            get => this[index];
            set => this[index] = (T)value;
        }

        public void Add(T item)
        {
            this.items.Add(item);
            this.Raise(BindableListChangeKind.Add, this.items.Count - 1);
        }

        public void Insert(int index, T item)
        {
            this.items.Insert(index, item);
            this.Raise(BindableListChangeKind.Add, index);
        }

        public bool Remove(T item)
        {
            var index = this.items.IndexOf(item);
            if (index < 0) return false;

            this.RemoveAt(index);
            return true;
        }

        public void RemoveAt(int index)
        {
            this.items.RemoveAt(index);
            this.Raise(BindableListChangeKind.Remove, index);
        }

        public void Move(int fromIndex, int toIndex)
        {
            if (fromIndex == toIndex) return;

            var item = this.items[fromIndex];
            this.items.RemoveAt(fromIndex);
            this.items.Insert(toIndex, item);
            this.Raise(BindableListChangeKind.Move, fromIndex, toIndex);
        }

        public void Clear()
        {
            if (this.items.Count == 0) return;

            this.items.Clear();
            this.Raise(BindableListChangeKind.Reset, -1);
        }

        /// <summary>Replaces the whole content and raises a single <see cref="BindableListChangeKind.Reset"/>.</summary>
        /// <remarks>
        /// The input is copied before the list is cleared, so a query over this list
        /// (<c>Rows.ReplaceAll(Rows.OrderBy(r =&gt; r.Name))</c>) sorts or filters it rather than
        /// emptying it.
        /// </remarks>
        public void ReplaceAll(IEnumerable<T> newItems)
        {
            var next = newItems == null ? null : new List<T>(newItems);
            this.items.Clear();
            if (next != null) this.items.AddRange(next);
            this.Raise(BindableListChangeKind.Reset, -1);
        }

        public bool Contains(T item) => this.items.Contains(item);

        public int IndexOf(T item) => this.items.IndexOf(item);

        public void CopyTo(T[] array, int arrayIndex) => this.items.CopyTo(array, arrayIndex);

        public List<T>.Enumerator GetEnumerator() => this.items.GetEnumerator();

        IEnumerator<T> IEnumerable<T>.GetEnumerator() => this.items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => this.items.GetEnumerator();

        int IList.Add(object value)
        {
            this.Add((T)value);
            return this.items.Count - 1;
        }

        bool IList.Contains(object value) => value is T item && this.Contains(item);

        int IList.IndexOf(object value) => value is T item ? this.IndexOf(item) : -1;

        void IList.Insert(int index, object value) => this.Insert(index, (T)value);

        void IList.Remove(object value)
        {
            if (value is T item) this.Remove(item);
        }

        void ICollection.CopyTo(Array array, int index) => ((ICollection)this.items).CopyTo(array, index);

        private void Raise(BindableListChangeKind kind, int index, int toIndex = -1)
        {
            this.Changed?.Invoke(new BindableListChange(kind, index, toIndex));
        }
    }
}

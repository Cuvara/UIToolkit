namespace Cuvara.UIToolkit.SourceGenerator
{
    using System;
    using System.Collections;
    using System.Collections.Generic;

    /// <summary>
    /// An immutable array compared by its elements. The incremental pipeline compares every
    /// step's output with the previous run's; an ordinary array compares by reference and would
    /// make every step look modified, so every collection in a model is one of these.
    /// </summary>
    internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T>
        where T : IEquatable<T>
    {
        public static readonly EquatableArray<T> Empty = new EquatableArray<T>(Array.Empty<T>());

        private readonly T[] items;

        public EquatableArray(T[] items)
        {
            this.items = items ?? Array.Empty<T>();
        }

        public int Count => this.Items.Length;

        public T this[int index] => this.Items[index];

        private T[] Items => this.items ?? Array.Empty<T>();

        public bool Equals(EquatableArray<T> other)
        {
            var a = this.Items;
            var b = other.Items;
            if (a.Length != b.Length) return false;

            for (var i = 0; i < a.Length; ++i)
            {
                if (!EqualityComparer<T>.Default.Equals(a[i], b[i])) return false;
            }

            return true;
        }

        public override bool Equals(object obj) => obj is EquatableArray<T> other && this.Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = 17;
                foreach (var item in this.Items) hash = (hash * 31) + (item == null ? 0 : item.GetHashCode());

                return hash;
            }
        }

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)this.Items).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
    }
}

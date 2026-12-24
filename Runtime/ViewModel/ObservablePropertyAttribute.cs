namespace Cuvara.UIToolkit.ViewModel
{
    using System;

    /// <summary>
    /// Generates a notifying, bindable property from a private instance field of a
    /// <c>partial</c> <see cref="BindableViewModel"/> subclass.
    /// </summary>
    /// <remarks>
    /// <para>Opt-in. The package's source generator (<c>Runtime/Analyzers</c>) reads this
    /// attribute at compile time; nothing reads it at run time. A class that does not use it
    /// compiles exactly as before.</para>
    ///
    /// <para><b>Name.</b> A leading <c>_</c> or <c>m_</c> is stripped, then the first letter
    /// is upper-cased: <c>gold</c>, <c>_gold</c> and <c>m_gold</c> all generate <c>Gold</c>.</para>
    ///
    /// <para><b>What is generated</b>, into the same partial class:</para>
    /// <code>
    /// [CreateProperty]
    /// public int Gold
    /// {
    ///     get => this.gold;
    ///     set
    ///     {
    ///         if (this.Set(ref this.gold, value, "Gold"))
    ///         {
    ///             this.Notify("GoldCaption");   // one per AlsoNotify name, in order
    ///             this.OnGoldChanged(value);
    ///         }
    ///     }
    /// }
    /// partial void OnGoldChanged(int value);
    /// </code>
    ///
    /// <para>The setter raises only when the value actually changed, because it goes through
    /// <c>Set</c>. Implement <c>partial void OnGoldChanged(int value)</c> to react to a change;
    /// leave it out and the call compiles away.</para>
    ///
    /// <para>Misuse is a compile error with a <c>CUVUI</c> diagnostic, never broken code: a class
    /// that is not <c>partial</c> (CUVUI001), not a <see cref="BindableViewModel"/> (CUVUI002), a
    /// name that clashes with an existing member (CUVUI003), or a static, readonly or const field
    /// (CUVUI004). An <see cref="AlsoNotify"/> name that is not a property of the class is a
    /// warning (CUVUI007). See <c>Documentation~/MVVM.md</c>.</para>
    /// </remarks>
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
    public sealed class ObservablePropertyAttribute : Attribute
    {
        /// <summary>Marks a field as the backing field of a generated notifying property.</summary>
        /// <param name="alsoNotify">Names of other properties — computed ones that read this
        /// field — to raise after this property changes, in order. Pass <c>nameof</c>.</param>
        public ObservablePropertyAttribute(params string[] alsoNotify)
        {
            this.AlsoNotify = alsoNotify ?? Array.Empty<string>();
        }

        /// <summary>Names of the properties raised after this one changes. Never null.</summary>
        public string[] AlsoNotify { get; }
    }
}

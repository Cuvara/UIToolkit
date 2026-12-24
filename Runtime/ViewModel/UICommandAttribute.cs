namespace Cuvara.UIToolkit.ViewModel
{
    using System;

    /// <summary>
    /// Generates a get-only command property from an instance method of a <c>partial</c>
    /// <see cref="BindableViewModel"/> subclass.
    /// </summary>
    /// <remarks>
    /// <para>Opt-in. The package's source generator (<c>Runtime/Analyzers</c>) reads this
    /// attribute at compile time; nothing reads it at run time. Write it <c>[UICommand]</c>: C#
    /// binds an attribute name to the class that derives from <see cref="Attribute"/>, so it
    /// means this type and not <see cref="UICommand"/> in the same namespace.</para>
    ///
    /// <para><b>Name.</b> The method name minus a trailing <c>Async</c>, plus <c>Command</c>:
    /// <c>Save</c> and <c>SaveAsync</c> both generate <c>SaveCommand</c>.</para>
    ///
    /// <para><b>Supported signatures</b> and the command type each generates:</para>
    /// <list type="bullet">
    /// <item><c>void M()</c>: <see cref="UICommand"/>.</item>
    /// <item><c>void M(T arg)</c>: <see cref="UICommand{T}"/>.</item>
    /// <item><c>UniTask M()</c> or <c>UniTask M(CancellationToken)</c>: <see cref="AsyncUICommand"/>.</item>
    /// <item><c>UniTask M(T arg)</c> or <c>UniTask M(T arg, CancellationToken)</c>: <see cref="AsyncUICommand{T}"/>.</item>
    /// </list>
    ///
    /// <para>The command is created on first get and the same instance is returned after that.
    /// An async command also gets the class's <c>Lifetime</c> token when the class has one
    /// (every <c>BaseScreenViewModel</c> does), so a screen that closes cancels the run.</para>
    ///
    /// <para>Misuse is a compile error with a <c>CUVUI</c> diagnostic, never broken code: a static
    /// or generic method, a <c>ref</c>/<c>out</c>/<c>in</c> parameter, too many parameters or
    /// another return type (CUVUI005), or a <see cref="CanExecute"/> name that is not a
    /// <c>bool</c> property, field or parameterless method (CUVUI006). See
    /// <c>Documentation~/MVVM.md</c>.</para>
    /// </remarks>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class UICommandAttribute : Attribute
    {
        /// <summary>
        /// The name of a <c>bool</c> property, a <c>bool</c> field or a parameterless
        /// <c>bool</c> method of the class that says whether the command can run. Null (the
        /// default) means always. Pass <c>nameof</c>.
        /// </summary>
        /// <remarks>The command caches the value: call the generated command's
        /// <c>RaiseCanExecuteChanged</c> when what it reads changes.</remarks>
        public string CanExecute { get; set; }
    }
}

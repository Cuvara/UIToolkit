namespace Cuvara.UIToolkit.TestSupport
{
    using System;
    using Cuvara.UIToolkit.View;

    /// <summary>
    /// Assertion helpers for <see cref="ViewBindings"/> in tests.
    /// </summary>
    /// <remarks>
    /// Ends a view test the same way every time:
    /// <code>
    /// view.Unbind();
    /// ViewBindingsAssertions.AssertReleased(bindings);
    /// </code>
    /// </remarks>
    public static class ViewBindingsAssertions
    {
        /// <summary>
        /// Throws if <paramref name="bindings"/> is not disposed or still holds registrations.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// The bindings were not disposed, or some registrations survived disposal.
        /// </exception>
        public static void AssertReleased(ViewBindings bindings)
        {
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));

            if (!bindings.IsDisposed)
                throw new InvalidOperationException(
                    "ViewBindings has not been disposed yet. Unbind the view or call Dispose() before asserting.");

            if (bindings.LiveCount != 0)
                throw new InvalidOperationException(
                    $"ViewBindings has {bindings.LiveCount} live registration(s) after disposal — a leak.");
        }
    }
}

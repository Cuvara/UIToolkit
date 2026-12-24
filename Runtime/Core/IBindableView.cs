namespace Cuvara.UIToolkit.Core
{
    using System;

    /// <summary>
    /// A view that binds itself to a ViewModel: the View half of the package's MVVM pattern.
    /// </summary>
    /// <remarks>
    /// <para>The screen flow calls <see cref="BindTo"/> with the screen's ViewModel when the
    /// screen binds, and <see cref="Unbind"/> when the screen's subscriptions are released.
    /// A host that shows a view outside the navigator (a HUD panel, a hand-placed widget)
    /// calls the two itself.</para>
    ///
    /// <para>Typed as <see cref="object"/> because the navigator never knows a ViewModel's
    /// concrete type; <c>BaseBindableView&lt;TViewModel&gt;</c> checks it and names both sides
    /// when they do not match.</para>
    /// </remarks>
    public interface IBindableView
    {
        /// <summary>The ViewModel type this view binds to.</summary>
        Type ViewModelType { get; }

        /// <summary>Whether the view is currently bound.</summary>
        bool IsBound { get; }

        /// <summary>Binds the view to <paramref name="viewModel"/>, unbinding any previous one first.</summary>
        void BindTo(object viewModel);

        /// <summary>Releases every binding and callback the view registered. Idempotent.</summary>
        void Unbind();
    }
}

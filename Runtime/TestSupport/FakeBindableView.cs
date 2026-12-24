namespace Cuvara.UIToolkit.TestSupport
{
    using System;
    using System.Collections.Generic;
    using Cuvara.UIToolkit.Core;
    using Cuvara.UIToolkit.View;
    using UnityEngine.UIElements;

    /// <summary>
    /// An <see cref="IBindableView"/> that records its <see cref="BindTo"/> and <see cref="Unbind"/>
    /// calls, with no UXML and no panel.
    /// </summary>
    /// <remarks>
    /// <para>Use it to assert what a ViewModel, a binder or a container does to a view: how often
    /// it binds, to which ViewModel, in what order, and whether it unbinds.</para>
    /// <para>It is a <see cref="BaseUIToolkitView"/> with the <c>(VisualTreeAsset)</c> constructor
    /// <c>UIToolkitViewFactory</c> needs, so a <c>ScreenNavigator</c> can host it without any UXML
    /// file: register it as a screen's view type and have the loader return an empty
    /// <c>ScriptableObject.CreateInstance&lt;VisualTreeAsset&gt;()</c>. Its surface is a VisualElement,
    /// so give the navigator <c>VisualElementViewLayer</c> layers (over plain, unattached elements).</para>
    /// </remarks>
    /// <typeparam name="TViewModel">The ViewModel type the view declares it binds to.</typeparam>
    public sealed class FakeBindableView<TViewModel> : BaseUIToolkitView, IBindableView
        where TViewModel : class
    {
        private readonly List<string> calls = new();

        /// <summary>Builds the view over a clone of <paramref name="visualTreeAsset"/>, which may be empty.</summary>
        public FakeBindableView(VisualTreeAsset visualTreeAsset) : base(visualTreeAsset) { }

        /// <summary>Every call in order: <c>"BindTo"</c> or <c>"Unbind"</c>.</summary>
        public IReadOnlyList<string> Calls => this.calls;

        /// <summary>How many times <see cref="BindTo"/> was called.</summary>
        public int BindCount { get; private set; }

        /// <summary>How many times <see cref="Unbind"/> was called, including calls on an unbound view.</summary>
        public int UnbindCount { get; private set; }

        /// <summary>The ViewModel passed to the latest <see cref="BindTo"/>, or null after <see cref="Unbind"/>.</summary>
        public TViewModel BoundViewModel { get; private set; }

        /// <inheritdoc/>
        public Type ViewModelType => typeof(TViewModel);

        /// <inheritdoc/>
        public bool IsBound { get; private set; }

        /// <summary>
        /// Binds to <paramref name="viewModel"/>. Like the real view, a previous binding is
        /// unbound first, and that unbind is recorded.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="viewModel"/> is null.</exception>
        /// <exception cref="InvalidCastException"><paramref name="viewModel"/> is not a <typeparamref name="TViewModel"/>.</exception>
        public void BindTo(object viewModel)
        {
            if (viewModel == null) throw new ArgumentNullException(nameof(viewModel));

            var typed = (TViewModel)viewModel;

            if (this.IsBound) this.Unbind();

            this.calls.Add(nameof(this.BindTo));
            ++this.BindCount;
            this.BoundViewModel = typed;
            this.IsBound        = true;
        }

        /// <inheritdoc/>
        public void Unbind()
        {
            this.calls.Add(nameof(this.Unbind));
            ++this.UnbindCount;
            this.BoundViewModel = null;
            this.IsBound        = false;
        }
    }
}

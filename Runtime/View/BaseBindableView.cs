namespace Cuvara.UIToolkit.View
{
    using System;
    using Cuvara.UIToolkit.Core;
    using UnityEngine.UIElements;

    /// <summary>
    /// The base for a screen View in the package's MVVM pattern: it binds its elements to a
    /// <typeparamref name="TViewModel"/> and does nothing else.
    /// </summary>
    /// <remarks>
    /// <para>Query elements in the constructor (or through the generated
    /// <c>AssignQueries</c>), then declare bindings in <see cref="OnBind"/>. There is no
    /// <c>IXxxView</c> interface to write and no C# event to raise: values arrive through
    /// bindings, actions leave through commands.</para>
    ///
    /// <para><b>Who calls <see cref="BindTo"/>.</b> For a screen registered with the navigator,
    /// the screen flow does, when the screen binds, and releases it with the screen's
    /// subscriptions. A view hosted by hand (a HUD panel) calls <see cref="BindTo"/> and
    /// <see cref="Unbind"/> itself.</para>
    ///
    /// <para>Destroying the view unbinds it, so no binding outlives its elements.</para>
    /// </remarks>
    /// <typeparam name="TViewModel">The ViewModel type this view binds to.</typeparam>
    public abstract class BaseBindableView<TViewModel> : BaseUIToolkitView, IBindableView
        where TViewModel : class
    {
        private ViewBindings bindings;

        /// <summary>Builds a view around an already-constructed root element.</summary>
        protected BaseBindableView(VisualElement root)
            : base(root)
        {
        }

        /// <summary>Builds a view by cloning <paramref name="visualTreeAsset"/>.</summary>
        protected BaseBindableView(VisualTreeAsset visualTreeAsset)
            : base(visualTreeAsset)
        {
        }

        /// <summary>The ViewModel this view is bound to; null while unbound.</summary>
        public TViewModel ViewModel { get; private set; }

        /// <inheritdoc/>
        public Type ViewModelType => typeof(TViewModel);

        /// <inheritdoc/>
        public bool IsBound => this.ViewModel != null;

        /// <summary>The live bindings; null while unbound. Exposed for tests (<see cref="ViewBindings.LiveCount"/>).</summary>
        public ViewBindings Bindings => this.bindings;

        /// <inheritdoc/>
        public void BindTo(object viewModel)
        {
            if (viewModel == null) throw new ArgumentNullException(nameof(viewModel));

            if (viewModel is not TViewModel typed)
            {
                throw new InvalidOperationException(
                    $"{this.GetType().Name} binds to {typeof(TViewModel).Name}, but was given {viewModel.GetType().Name}.");
            }

            this.Bind(typed);
        }

        /// <summary>Binds this view to <paramref name="viewModel"/>, unbinding any previous one first.</summary>
        public void Bind(TViewModel viewModel)
        {
            if (viewModel == null) throw new ArgumentNullException(nameof(viewModel));

            this.Unbind();

            this.ViewModel = viewModel;
            this.Root.dataSource = viewModel;
            this.bindings = new ViewBindings();
            this.OnBind(viewModel, this.bindings);
        }

        /// <inheritdoc/>
        public void Unbind()
        {
            if (this.ViewModel == null) return;

            var previous = this.ViewModel;
            var toRelease = this.bindings;
            this.bindings = null;
            this.ViewModel = null;

            try
            {
                toRelease?.Dispose();
            }
            finally
            {
                this.Root.dataSource = null;
                this.OnUnbind(previous);
            }
        }

        /// <summary>
        /// Declare the bindings: <c>b.Text(this.Title, nameof(Vm.Title))</c>,
        /// <c>b.Command(this.Close, vm.Close)</c>, <c>b.List(this.Rows, vm.Rows, RowView.Create)</c>.
        /// </summary>
        /// <remarks>Runs once per bind. Register nothing outside <paramref name="bindings"/>.</remarks>
        protected abstract void OnBind(TViewModel viewModel, ViewBindings bindings);

        /// <summary>Runs after the bindings were released. Optional.</summary>
        protected virtual void OnUnbind(TViewModel viewModel)
        {
        }

        /// <summary>Unbinds, then runs <see cref="OnDestroyView"/>.</summary>
        protected sealed override void OnDestroySelf()
        {
            try
            {
                this.Unbind();
            }
            finally
            {
                this.OnDestroyView();
            }
        }

        /// <summary>Override to release anything the view registered outside its bindings (schedulers).</summary>
        protected virtual void OnDestroyView()
        {
        }
    }
}

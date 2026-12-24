namespace Cuvara.UIToolkit.View
{
    using System;
    using System.Collections.Generic;
    using Cuvara.UIToolkit.Collections;
    using Cuvara.UIToolkit.ViewModel;
    using Unity.Properties;
    using UnityEngine.UIElements;

    /// <summary>
    /// Everything a View bound to its ViewModel, released in one call when it unbinds.
    /// </summary>
    /// <remarks>
    /// <para><b>The binding rules, enforced by the shape of this API</b>
    /// (<c>Documentation~/MVVM.md</c>):</para>
    /// <list type="bullet">
    /// <item><b>Values flow ViewModel → View</b> (<c>BindingMode.ToTarget</c>):
    /// <see cref="Text"/>, <see cref="Visible"/>, <see cref="Enabled"/>,
    /// <see cref="OneWay"/>, <see cref="OneWay{TSource,TTarget}"/>, <see cref="ClassToggle"/>.</item>
    /// <item><b>Only input controls write back</b> (<c>BindingMode.TwoWay</c>):
    /// <see cref="Value{T}"/>, which accepts nothing but a <see cref="BaseField{TValueType}"/>.</item>
    /// <item><b>Actions are commands</b>: <see cref="Command(Button, IUICommand)"/>; other input
    /// events through <see cref="On{TEvent}"/>.</item>
    /// <item><b>Lists are <see cref="BindableList{T}"/></b>: <see cref="List{TItem,TItemView}"/>,
    /// <see cref="Grid{TItem,TItemView}"/>, <see cref="MultiTemplateList{TItem,TItemView}"/>.</item>
    /// </list>
    ///
    /// <para>Every path is a property name of the element's resolved data source — the
    /// ViewModel for a screen, the row ViewModel inside a list row. Always pass
    /// <c>nameof(Vm.Property)</c>: a renamed property is then a compile error instead of a
    /// binding that silently shows stale data. Bound properties need
    /// <c>[CreateProperty]</c>; a TwoWay target property needs a public setter.</para>
    ///
    /// <para>Main thread only, like everything that touches a <see cref="VisualElement"/>.</para>
    /// </remarks>
    public sealed class ViewBindings : IDisposable
    {
        private readonly List<Action> releases = new();

        /// <summary>How many registrations are still live. Zero after <see cref="Dispose"/>.</summary>
        public int LiveCount => this.releases.Count;

        /// <summary>Whether <see cref="Dispose"/> has run.</summary>
        public bool IsDisposed { get; private set; }

        // ---- ViewModel -> View ----

        /// <summary>Binds <paramref name="property"/> of <paramref name="element"/> to <paramref name="path"/>, one way.</summary>
        /// <param name="element">The target element.</param>
        /// <param name="property">The element property, e.g. <c>nameof(Label.text)</c> or <c>"style.width"</c>.</param>
        /// <param name="path">The source property, <c>nameof(Vm.Property)</c>.</param>
        public void OneWay(VisualElement element, string property, string path)
        {
            this.SetBinding(element, property, NewBinding(path, BindingMode.ToTarget));
        }

        /// <summary>One-way binding through a converter — the only place a UI Toolkit type such as <c>StyleLength</c> should appear.</summary>
        public void OneWay<TSource, TTarget>(VisualElement element, string property, string path, Func<TSource, TTarget> convert)
        {
            if (convert == null) throw new ArgumentNullException(nameof(convert));

            var binding = NewBinding(path, BindingMode.ToTarget);
            binding.sourceToUiConverters.AddConverter((ref TSource value) => convert(value));
            this.SetBinding(element, property, binding);
        }

        /// <summary>Binds a label's or a button's text.</summary>
        public void Text(TextElement element, string path)
        {
            this.OneWay(element, nameof(TextElement.text), path);
        }

        /// <summary>Shows the element while the <c>bool</c> at <paramref name="path"/> is true (or false, with <paramref name="invert"/>).</summary>
        /// <remarks><c>display</c>, not <c>visibility</c>: a hidden element takes no space and no picks.</remarks>
        public void Visible(VisualElement element, string path, bool invert = false)
        {
            this.OneWay<bool, StyleEnum<DisplayStyle>>(
                element,
                "style.display",
                path,
                value => (value != invert) ? DisplayStyle.Flex : DisplayStyle.None);
        }

        /// <summary>Enables the element while the <c>bool</c> at <paramref name="path"/> is true.</summary>
        public void Enabled(VisualElement element, string path)
        {
            this.OneWay(element, nameof(VisualElement.enabledSelf), path);
        }

        /// <summary>
        /// Adds <paramref name="className"/> while the <c>bool</c> read by <paramref name="read"/> is true,
        /// re-reading it whenever <paramref name="source"/> notifies a change of <paramref name="path"/>.
        /// </summary>
        /// <remarks>
        /// A USS class has no bindable property, so this listens to the source directly. The
        /// getter is explicit rather than reflected, so it stays allocation-free and
        /// stripping-safe.
        /// </remarks>
        public void ClassToggle(VisualElement element, string className, INotifyBindablePropertyChanged source, string path, Func<bool> read)
        {
            if (element == null) throw new ArgumentNullException(nameof(element));
            if (string.IsNullOrEmpty(className)) throw new ArgumentException("A class name is required.", nameof(className));

            this.Observe(source, path, () => element.EnableInClassList(className, read()));
        }

        /// <summary>
        /// Runs <paramref name="apply"/> now and every time <paramref name="source"/> notifies a
        /// change of <paramref name="path"/>.
        /// </summary>
        /// <remarks>
        /// The escape hatch for what a <see cref="DataBinding"/> cannot express — an
        /// animation trigger, a scroll-to, a focus move. Keep it to presentation; anything with
        /// a decision in it belongs in the ViewModel.
        /// </remarks>
        public void Observe(INotifyBindablePropertyChanged source, string path, Action apply)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("A property path is required.", nameof(path));
            if (apply == null) throw new ArgumentNullException(nameof(apply));
            this.ThrowIfDisposed();

            void Handler(object sender, BindablePropertyChangedEventArgs args)
            {
                if (args.propertyName == path) apply();
            }

            source.propertyChanged += Handler;
            this.releases.Add(() => source.propertyChanged -= Handler);
            apply();
        }

        // ---- View -> ViewModel (input values only) ----

        /// <summary>
        /// Binds an input control's value both ways: the ViewModel sets it, the user edits it back.
        /// </summary>
        /// <remarks>
        /// The only TwoWay binding the package offers, and it takes only a
        /// <see cref="BaseField{TValueType}"/> (TextField, Toggle, Slider, IntegerField,
        /// DropdownField, EnumField…). The ViewModel property needs a public setter routed
        /// through <c>Set</c>; react to edits in that setter, not in the View.
        /// </remarks>
        public void Value<T>(BaseField<T> field, string path)
        {
            this.SetBinding(field, "value", NewBinding(path, BindingMode.TwoWay));
        }

        // ---- Commands ----

        /// <summary>
        /// Runs <paramref name="command"/> on click and keeps the button enabled exactly while
        /// it can execute.
        /// </summary>
        public void Command(Button button, IUICommand command)
        {
            if (button == null) throw new ArgumentNullException(nameof(button));
            if (command == null) throw new ArgumentNullException(nameof(command));
            this.ThrowIfDisposed();

            Action click = command.Execute;
            button.clicked += click;
            this.releases.Add(() => button.clicked -= click);

            this.Observe(command, nameof(IUICommand.CanExecute), () => button.SetEnabled(command.CanExecute));
        }

        /// <summary>
        /// Runs <paramref name="command"/> with the value <paramref name="parameter"/> returns at
        /// click time, and keeps the button enabled exactly while it can execute.
        /// </summary>
        public void Command<T>(Button button, IUICommand<T> command, Func<T> parameter)
        {
            if (button == null) throw new ArgumentNullException(nameof(button));
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (parameter == null) throw new ArgumentNullException(nameof(parameter));
            this.ThrowIfDisposed();

            Action click = () => command.Execute(parameter());
            button.clicked += click;
            this.releases.Add(() => button.clicked -= click);

            this.Observe(command, nameof(IUICommand<T>.CanExecute), () => button.SetEnabled(command.CanExecute));
        }

        /// <summary>
        /// Runs <paramref name="action"/> on click. For a row button whose command lives on a
        /// parent ViewModel and whose parameter is the row: <c>b.Clicked(buy, () =&gt; parent.Buy.Execute(Item))</c>.
        /// </summary>
        public void Clicked(Button button, Action action)
        {
            if (button == null) throw new ArgumentNullException(nameof(button));
            if (action == null) throw new ArgumentNullException(nameof(action));
            this.ThrowIfDisposed();

            button.clicked += action;
            this.releases.Add(() => button.clicked -= action);
        }

        /// <summary>
        /// Registers a UI Toolkit event callback for as long as the view is bound.
        /// </summary>
        /// <remarks>
        /// For input that is not a click — a key press that submits, a pointer gesture. Forward
        /// it to a command (<c>b.On&lt;KeyDownEvent&gt;(input, e =&gt; { if (e.keyCode == KeyCode.Return) vm.Send.Execute(); })</c>);
        /// keep the decision in the ViewModel.
        /// </remarks>
        public void On<TEvent>(VisualElement element, EventCallback<TEvent> callback, TrickleDown trickleDown = TrickleDown.NoTrickleDown)
            where TEvent : EventBase<TEvent>, new()
        {
            if (element == null) throw new ArgumentNullException(nameof(element));
            if (callback == null) throw new ArgumentNullException(nameof(callback));
            this.ThrowIfDisposed();

            element.RegisterCallback(callback, trickleDown);
            this.releases.Add(() => element.UnregisterCallback(callback, trickleDown));
        }

        // ---- Lists ----

        /// <summary>
        /// Shows <paramref name="items"/> in <paramref name="listView"/>, one
        /// <typeparamref name="TItemView"/> per visible slot, rebound as the list scrolls and
        /// refreshed whenever <paramref name="items"/> changes.
        /// </summary>
        /// <remarks>
        /// <paramref name="createItemView"/> runs once per visible slot, not once per item; an
        /// item view binds its elements once, with paths relative to the row, and only its data
        /// source moves as the list recycles. The list instance is captured here — expose it as
        /// a get-only property and swap content with <see cref="BindableList{T}.ReplaceAll"/>.
        /// </remarks>
        public void List<TItem, TItemView>(ListView listView, BindableList<TItem> items, Func<TItemView> createItemView)
            where TItem : class
            where TItemView : BaseBindableItemView<TItem>
        {
            if (listView == null) throw new ArgumentNullException(nameof(listView));
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (createItemView == null) throw new ArgumentNullException(nameof(createItemView));
            this.ThrowIfDisposed();

            // Every row view made for this binding, so unbinding can dispose them: the list view
            // only calls destroyItem when it rebuilds its pool, never when the screen goes away.
            var made = new List<TItemView>();

            listView.makeItem = () =>
            {
                var itemView = createItemView() ?? throw new InvalidOperationException($"The item view factory for {listView.name} returned null.");
                itemView.Root.userData = itemView;
                made.Add(itemView);
                return itemView.Root;
            };
            listView.bindItem = (element, index) => (element.userData as TItemView)?.BindItem(items[index]);
            listView.unbindItem = (element, index) => (element.userData as TItemView)?.UnbindItem();
            listView.destroyItem = element =>
            {
                if (element.userData is not TItemView itemView) return;

                made.Remove(itemView);
                itemView.Dispose();
            };
            listView.itemsSource = items;

            void OnChanged(BindableListChange change) => listView.RefreshItems();

            items.Changed += OnChanged;
            this.releases.Add(() =>
            {
                items.Changed -= OnChanged;

                try
                {
                    listView.itemsSource = null;
                    listView.makeItem = null;
                    listView.bindItem = null;
                    listView.unbindItem = null;
                    listView.destroyItem = null;
                }
                finally
                {
                    // A destroyItem or unbindItem that throws must not leave the other row views alive.
                    List<Exception> failures = null;

                    foreach (var itemView in made)
                    {
                        try
                        {
                            itemView.Dispose();
                        }
                        catch (Exception exception)
                        {
                            (failures ??= new()).Add(exception);
                        }
                    }

                    made.Clear();

                    if (failures != null) throw new AggregateException("One or more list rows threw while being released.", failures);
                }
            });
        }

        /// <summary>
        /// Shows <paramref name="items"/> as a grid of <paramref name="cellsPerRow"/> cells per
        /// row in <paramref name="listView"/>, one <typeparamref name="TItemView"/> per visible
        /// cell slot, rebound as the grid scrolls and refreshed whenever <paramref name="items"/> changes.
        /// </summary>
        /// <remarks>
        /// The grid counterpart of <see cref="List{TItem,TItemView}"/> and subject to the same
        /// rules: <paramref name="createItemView"/> runs once per cell slot, not once per item;
        /// the list instance is captured here. Every cell view is disposed when this binding is
        /// released. See <see cref="UIToolkitGridAdapter{TItem,TItemView}"/> for why the control
        /// is a <see cref="ListView"/> of rows.
        /// </remarks>
        /// <param name="listView">The control to drive. Its callbacks are overwritten.</param>
        /// <param name="items">The cells' ViewModels.</param>
        /// <param name="cellsPerRow">Cells per row; at least 1.</param>
        /// <param name="createItemView">Builds one cell view.</param>
        /// <param name="fixedRowHeight">Row height in pixels; <c>0</c> leaves the control's own virtualization settings alone.</param>
        public void Grid<TItem, TItemView>(ListView listView, BindableList<TItem> items, int cellsPerRow, Func<TItemView> createItemView, float fixedRowHeight = 0f)
            where TItem : class
            where TItemView : BaseBindableItemView<TItem>
        {
            if (listView == null) throw new ArgumentNullException(nameof(listView));
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (createItemView == null) throw new ArgumentNullException(nameof(createItemView));
            this.ThrowIfDisposed();

            var adapter = new UIToolkitGridAdapter<TItem, TItemView>(listView, items, cellsPerRow, createItemView, fixedRowHeight);
            this.releases.Add(adapter.Dispose);
        }

        /// <summary>
        /// Shows <paramref name="items"/> in <paramref name="listView"/> with a different row
        /// view per kind of item: <paramref name="templateOf"/> names the kind, and
        /// <paramref name="itemViewFactories"/> builds the view for it.
        /// </summary>
        /// <remarks>
        /// Every kind's view derives from <c>BaseBindableItemView&lt;TItem&gt;</c> for the shared
        /// row ViewModel base type <typeparamref name="TItem"/>. Views are built once per slot
        /// and pooled per kind; all of them, pooled ones included, are disposed when this binding
        /// is released. See <see cref="UIToolkitMultiTemplateListAdapter{TItem,TItemView}"/> for
        /// the pooling and the height policy.
        /// </remarks>
        /// <param name="listView">The control to drive. Its callbacks are overwritten.</param>
        /// <param name="items">The rows' ViewModels.</param>
        /// <param name="templateOf">The factory key a row wants.</param>
        /// <param name="itemViewFactories">View factory per key; at least one.</param>
        /// <param name="fixedItemHeight">Non-zero switches to the fixed-height fast path; only correct when every kind is that tall.</param>
        public void MultiTemplateList<TItem, TItemView>(
            ListView listView,
            BindableList<TItem> items,
            Func<TItem, string> templateOf,
            IReadOnlyDictionary<string, Func<TItemView>> itemViewFactories,
            float fixedItemHeight = 0f)
            where TItem : class
            where TItemView : BaseBindableItemView<TItem>
        {
            if (listView == null) throw new ArgumentNullException(nameof(listView));
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (templateOf == null) throw new ArgumentNullException(nameof(templateOf));
            if (itemViewFactories == null) throw new ArgumentNullException(nameof(itemViewFactories));
            this.ThrowIfDisposed();

            var adapter = new UIToolkitMultiTemplateListAdapter<TItem, TItemView>(listView, items, templateOf, itemViewFactories, fixedItemHeight);
            this.releases.Add(adapter.Dispose);
        }

        // ---- Lifetime ----

        /// <summary>
        /// Takes ownership of <paramref name="disposable"/> until the view unbinds — a theme
        /// attachment (<c>b.Add(theme.AttachScreen(this.Root))</c>), a motion handle, a schedule.
        /// </summary>
        /// <remarks>
        /// Anything that needs the view's elements belongs here, not in the ViewModel, which
        /// never sees an element. Adding after <see cref="Dispose"/> disposes the argument at
        /// once, so nothing is held past the view's binding.
        /// </remarks>
        public void Add(IDisposable disposable)
        {
            if (disposable == null) throw new ArgumentNullException(nameof(disposable));

            if (this.IsDisposed)
            {
                disposable.Dispose();
                return;
            }

            this.releases.Add(disposable.Dispose);
        }

        /// <summary>Releases every binding and callback, in reverse order. Idempotent.</summary>
        public void Dispose()
        {
            if (this.IsDisposed) return;
            this.IsDisposed = true;

            List<Exception> failures = null;

            for (var i = this.releases.Count - 1; i >= 0; --i)
            {
                try
                {
                    this.releases[i]();
                }
                catch (Exception exception)
                {
                    (failures ??= new()).Add(exception);
                }
            }

            this.releases.Clear();

            if (failures != null) throw new AggregateException("One or more view bindings threw while being released.", failures);
        }

        private static DataBinding NewBinding(string path, BindingMode mode)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("A property path is required; pass nameof(Vm.Property).", nameof(path));

            return new DataBinding
            {
                dataSourcePath = new PropertyPath(path),
                bindingMode = mode,
            };
        }

        private void SetBinding(VisualElement element, string property, DataBinding binding)
        {
            if (element == null) throw new ArgumentNullException(nameof(element));
            if (string.IsNullOrEmpty(property)) throw new ArgumentException("A target property is required.", nameof(property));
            this.ThrowIfDisposed();

            BindingId id = property;
            element.SetBinding(id, binding);
            this.releases.Add(() => element.ClearBinding(id));
        }

        private void ThrowIfDisposed()
        {
            if (this.IsDisposed) throw new ObjectDisposedException(nameof(ViewBindings), "This view has been unbound; bind again before adding bindings.");
        }
    }
}

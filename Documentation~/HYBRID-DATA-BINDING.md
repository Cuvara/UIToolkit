# Hybrid data binding (superseded)

Until 0.11 the package used runtime data binding only as a View-internal detail inside MVP
screens ("hybrid"): a Presenter wrote properties on a `BindableViewModel`, the View bound to
them `ToTarget`, and commands stayed on `ScreenSubscriptions`.

Since 0.12 binding is the screen pattern itself — **see [MVVM.md](MVVM.md)**, and
[MIGRATION-0.12.md](MIGRATION-0.12.md) to move a hybrid or MVP screen.

What carried over unchanged from the hybrid convention:

- **The mandatory-notify rule**: a binding source implements
  `INotifyBindablePropertyChanged` and raises only on real change (`BindableViewModel.Set`);
  a non-notifying source is version-polled every UI update.
- **`[CreateProperty]`** on every bound property.
- **`nameof` for every path**; UXML `<Bindings>` blocks are discouraged.
- **Converters live in the View**; the ViewModel exposes plain values.
- **The ECS path**: bridge → sink → ViewModel involves no UI type.

What changed:

| Hybrid (≤ 0.11) | MVVM (0.12) |
|---|---|
| Presenter owns the ViewModel and calls the View through `IView` | the screen *is* the ViewModel (`BaseScreenViewModel`); no `IView` |
| `ToTarget` only; inputs routed through the Presenter | `TwoWay` allowed for input values via `ViewBindings.Value` |
| commands as view events + `ScreenSubscriptions.Clicked` | `UICommand` / `AsyncUICommand` + `ViewBindings.Command` |
| collection rows: presenter adapters only | `BindableList` + `ViewBindings.List` + `BaseBindableItemView` |

# Migrating to 0.12: MVP → MVVM

> **0.13 removed the MVP types.** `BaseUIToolkitScreenPresenter`, `BaseUIToolkitPopupPresenter`,
> the item presenter bases and their adapters no longer exist, so a project that still uses
> them does not compile on 0.13. Move every screen on 0.12.x first, following this page, then
> take [MIGRATION-0.13.md](MIGRATION-0.13.md). The mapping below is the guide for that move.

0.12 made MVVM the package's screen pattern ([MVVM.md](MVVM.md)). The MVP presenter bases
still compiled in 0.12 — with an obsolete warning (CS0618) — and were **removed in 0.13**.
Nothing in the navigator, the registry, `ScreenOptions`, transitions, Back handling,
retention, `ScreenSubscriptions` or the ECS bridge changed, so a screen can move one at a time.

## Type mapping

| 0.11 (MVP) | 0.12 (MVVM) |
|---|---|
| `BaseUIToolkitScreenPresenter<IXxxView>` | `BaseScreenViewModel` |
| `BaseUIToolkitScreenPresenter<IXxxView, TModel>` | `BaseScreenViewModel<TModel>` |
| `BaseUIToolkitPopupPresenter<IXxxView[, TModel]>` | `BasePopupViewModel[<TModel>]` (same `Close()`) |
| `OnBindAsync(subs, ct)` / `OnBindAsync(model, subs, ct)` | `OnInitializeAsync(subs, ct)` / `OnInitializeAsync(model, subs, ct)` — optional now |
| `this.View.Something(...)` | a notifying property the View binds to |
| `interface IXxxView : IUIToolkitView` | deleted |
| `XxxView : BaseUIToolkitView, IXxxView` | `XxxView : BaseBindableView<XxxViewModel>` |
| `event Action BuyClicked` on the view + `+=` / `-=` in the presenter | `UICommand` on the ViewModel + `b.Command(button, vm.Buy)` |
| async click handler + "is busy" flag | `AsyncUICommand` (disabled while running) |
| `view.ShowRows(rows)` | `BindableList<RowVm>` + `b.List(listView, vm.Rows, factory)` |
| `field.RegisterValueChangedCallback` → presenter | `b.Value(field, nameof(Vm.Prop))` (TwoWay) |
| `subs.Clicked(this.View.Close, this.Close)` | `CloseCommand = new UICommand(this.Close)` + `b.Command(close, vm.CloseCommand)` |
| `IViewModelSink<T>` on the presenter | `IViewModelSink<T>` on the ViewModel |
| `RegisterScreen<XxxPresenter, XxxView>(key)` | `RegisterScreen<XxxViewModel, XxxView>(key)` |
| `PushAsync<XxxPresenter>()` | `PushAsync<XxxViewModel>()` |
| `XxxPresenterTests` against a fake `IXxxView` | `XxxViewModelTests`: construct, execute commands, assert properties — no fake view |

## Step by step

1. **Create the ViewModel.** Rename the presenter to `XxxViewModel` and derive from
   `BaseScreenViewModel[<TModel>]`. Move the presenter's (and any controller's) state into
   `[CreateProperty]` properties routed through `Set`. Turn every view event the presenter
   subscribed to into a command property created in the constructor.
2. **Turn view calls into state.** Every `this.View.ShowX(value)` becomes `this.X = value`.
   Every `ShowRows(rows)` becomes `this.Rows.ReplaceAll(...)` on a get-only `BindableList`.
3. **Rewrite the view.** Derive from `BaseBindableView<XxxViewModel>`, delete the events and
   the `ShowX` methods, and declare the bindings in `OnBind(vm, b)`. Delete `IXxxView`. If the
   view overrode `OnDestroySelf`, override `OnDestroyView` instead.
4. **Lists.** Rows become `BindableViewModel`s; the row view becomes a
   `BaseBindableItemView<RowVm>` with bindings relative to the row.
5. **Registration and call sites.** `RegisterScreen<XxxViewModel, XxxView>`; every
   `PushAsync<XxxPresenter...>` → `PushAsync<XxxViewModel...>`. A view registered with the
   wrong ViewModel type now fails at registration, naming both types.
6. **Tests.** Replace fake views with direct ViewModel assertions. Keep one PlayMode wiring
   test per screen if the bindings are non-trivial (converters, TwoWay, lists).
7. **Hand-hosted views** (HUD panels): `view.Bind(vm)` / `view.Unbind()` replace
   `view.Bind(viewModel)` + manual event wiring.

## Before and after

Before (0.11): four files — `IShopView`, `ShopView` (events + `ShowOffers/ShowBag/ShowError`),
`ShopPresenter` (subscribes to view events), `ShopController` (renders rows into the view).

```csharp
public interface IShopView : IUIToolkitView
{
    event Action<string> BuyClicked;
    event Action CloseClicked;
    void ShowOffers(IReadOnlyList<ShopRow> rows);
    void ShowError(string error);
}

public sealed class ShopPresenter : BaseUIToolkitScreenPresenter<IShopView, string>
{
    protected override async UniTask OnBindAsync(string vendorId, ScreenSubscriptions subs, CancellationToken ct)
    {
        Action close = () => this.Nav.PopAsync().Forget();
        this.View.CloseClicked += close;
        subs.AddAction(() => this.View.CloseClicked -= close);
        this.View.BuyClicked += this.Buy;
        subs.AddAction(() => this.View.BuyClicked -= this.Buy);
        this.View.ShowOffers(await this.Load(vendorId, ct));
    }
}
```

After (0.12): two classes — see the `ShopViewModel` / `ShopView` example in
[MVVM.md](MVVM.md#a-screen).

## Not changed in 0.12

- Nothing about item rows changed in 0.12.0: the item presenter APIs were still supported.
  They were `[Obsolete]` (CS0618) in 0.12.1 and were removed in 0.13; see the next section.
- `BaseUIToolkitView` stays: `BaseBindableView` derives from it, and non-bound views
  (a static splash) may still use it directly.

## Item presenters (0.12.1)

| 0.11 / 0.12.0 (item presenter) | 0.12.1 and later (item view) |
|---|---|
| `BaseUIToolkitItemPresenter<TView, TModel>`, `IUIToolkitItemPresenter*` | `BaseBindableItemView<TItem>`; the row ViewModel is `TItem` |
| `ActivatorPresenterInstantiator` | nothing: the `Func<TItemView>` factory builds the row view |
| `UIToolkitListAdapter` (presenter overloads) | `b.List(listView, items, () => new RowView(...))` |
| `UIToolkitGridAdapter` (presenter overloads) | `b.Grid(listView, items, cellsPerRow, () => new CellView(...))` |
| `UIToolkitMultiTemplateListAdapter` (presenter overloads) | `b.MultiTemplateList(listView, items, templateOf, factories)` |

Steps: derive the row from `BaseBindableItemView<TItem>` (bind in `OnBind`, read the row
ViewModel from `Item`), pass a factory instead of a presenter type, and bind from the screen
view's `OnBind` so the adapter is released with the screen. A released binding disposes every
row view. Tests: `FakeBindableView<T>` and `ViewBindingsAssertions.AssertReleased` in
`Cuvara.UIToolkit.TestSupport`.

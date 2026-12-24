# Upgrading to 0.13: the MVP types are removed

0.13 removes every type of the MVP screen pattern that 0.12 and 0.12.1 marked `[Obsolete]`
(warning CS0618), together with the types that only they used. MVVM ([MVVM.md](MVVM.md)) is
the package's only screen pattern. The navigator also drops the word "presenter" from its
public API: some names and parameter names change.

**Where you are decides the work:**

- **0.12.1 with zero CS0618 warnings** — you need the renames below, where your code names a
  renamed member. Five removed types were never `[Obsolete]`, so they gave no warning:
  `IPresenterInstantiator`, `MultiTemplateModel`, `IUIToolkitItemView`, `BaseUIToolkitItemView`
  and `UIToolkitItemViewFactory`. If your code names one, see the compile error table. Most
  projects need nothing else: `RegisterScreen`, `RegisterPopup`, `PushAsync`, `ReplaceAsync`
  and `StateOf` keep their call syntax.
- **0.12.x with CS0618 warnings, or any older version** — move each warned screen and list to
  MVVM on 0.12.1 first ([MIGRATION-0.12.md](MIGRATION-0.12.md)), then upgrade. 0.13 has no
  compatibility layer for the removed types.

## What was removed

| Removed in 0.13 | Use instead |
|---|---|
| `BaseUIToolkitScreenPresenter<TView>` | `BaseScreenViewModel` |
| `BaseUIToolkitScreenPresenter<TView, TModel>` | `BaseScreenViewModel<TModel>` |
| `BaseUIToolkitPopupPresenter<TView>` | `BasePopupViewModel` |
| `BaseUIToolkitPopupPresenter<TView, TModel>` | `BasePopupViewModel<TModel>` |
| `BaseUIToolkitItemPresenter<TView>`, `BaseUIToolkitItemPresenter<TView, TModel>` | a row ViewModel (`BindableViewModel`) plus `BaseBindableItemView<TItem>` |
| `IUIToolkitItemPresenter`, `IUIToolkitItemPresenter<TView, TModel>` | nothing: a row view is a `BaseBindableItemView<TItem>` |
| `ActivatorPresenterInstantiator`, `IPresenterInstantiator` | nothing: the `Func<TItemView>` factory you pass builds the row view |
| `MultiTemplateModel` | your own row ViewModel base type with a kind property; pass `templateOf` to `b.MultiTemplateList` |
| `IUIToolkitItemView`, `BaseUIToolkitItemView`, `UIToolkitItemViewFactory` | `BaseBindableItemView<TItem>` |
| `UIToolkitListAdapter<TModel, TView, TPresenter>` | `b.List(listView, items, () => new RowView(...))` from the view's `OnBind` |
| `UIToolkitGridAdapter<TModel, TView, TPresenter>` | `b.Grid(listView, items, cellsPerRow, () => new CellView(...))`, or `UIToolkitGridAdapter<TItem, TItemView>` |
| `UIToolkitMultiTemplateListAdapter<TModel, TView, TPresenter>` | `b.MultiTemplateList(listView, items, templateOf, factories)`, or `UIToolkitMultiTemplateListAdapter<TItem, TItemView>` |

`UIToolkitGridAdapter` and `UIToolkitMultiTemplateListAdapter` still exist, with two type
parameters (`<TItem, TItemView>`) instead of three. Prefer `b.Grid` and `b.MultiTemplateList`:
they release the adapter and dispose every row view with the screen's bindings.

## What was renamed

| 0.12 | 0.13 |
|---|---|
| `IUIToolkitScreenPresenter` | `IUIToolkitScreen` |
| `IUIToolkitScreenPresenter<TModel>` | `IUIToolkitScreen<TModel>` |
| `ScreenRegistration.PresenterType` | `ScreenRegistration.ScreenType` |
| `ScreenRegistry.PresenterTypes` | `ScreenRegistry.ScreenTypes` |
| `IScreenNavigator` generic parameter `TPresenter` (`PushAsync`, `ReplaceAsync`, `StateOf`) | `TScreen` |
| `RegisterScreen` / `RegisterPopup` generic parameter `TPresenter` | `TViewModel` |
| `ScreenRegistration` constructor parameter `presenterType` | `screenType` |
| `ScreenRegistry.Register`, `TryGet` and `Get` parameter `presenterType` | `screenType` |

The two generic-parameter renames are source compatible: C# has no named type arguments, so
`nav.PushAsync<ShopViewModel>()` and `builder.RegisterScreen<ShopViewModel, ShopView>("ui/shop")`
compile unchanged. The method-parameter renames are not: a call that passes the argument by
name, such as `registry.Register(presenterType: typeof(ShopViewModel), ...)`, fails with CS1739
until you write `screenType:`. Positional calls compile unchanged.

`IUIToolkitScreen` is the type of `IScreenNavigator.Top` and of the argument of the
`ScreenActivated` and `ScreenDeactivated` events. Every `BaseScreenViewModel` and
`BasePopupViewModel` implements it, so a handler `Action<IUIToolkitScreenPresenter>` becomes
`Action<IUIToolkitScreen>` and nothing else changes.

## Compile errors and their fix

| Error | Cause | Fix |
|---|---|---|
| CS0246 `BaseUIToolkitScreenPresenter<>` / `BaseUIToolkitPopupPresenter<>` | screen or popup still derives from a removed base | move the screen to MVVM on 0.12.1: [MIGRATION-0.12.md](MIGRATION-0.12.md), steps 1 to 6 |
| CS0246 `BaseUIToolkitItemPresenter<>`, `IUIToolkitItemPresenter<,>` | list row still a presenter | row ViewModel + `BaseBindableItemView<TItem>`; see the item-view section of [MIGRATION-0.12.md](MIGRATION-0.12.md) and the lists section of [MVVM.md](MVVM.md) |
| CS0246 `IUIToolkitItemView`, `BaseUIToolkitItemView`, `UIToolkitItemViewFactory` | row view built on the removed item-view types | derive the row view from `BaseBindableItemView<TItem>` |
| CS0246 `IPresenterInstantiator`, `ActivatorPresenterInstantiator` | custom row instantiation | pass a `Func<TItemView>` to `b.List`, `b.Grid` or `b.MultiTemplateList` |
| CS0246 `MultiTemplateModel` | multi-template rows keyed by it | give the row ViewModels a shared base type and return their kind from the `templateOf` delegate |
| CS0246 `UIToolkitListAdapter<,,>` | presenter-based list | `b.List(...)` from the view's `OnBind` |
| CS0305 `UIToolkitGridAdapter` / `UIToolkitMultiTemplateListAdapter` "requires 2 type arguments" | the three-argument (presenter) form | switch to `b.Grid` / `b.MultiTemplateList`, or use the two-argument adapter with a `Func<TItemView>` factory |
| CS0246 `IUIToolkitScreenPresenter` | renamed | `IUIToolkitScreen` (or `IUIToolkitScreen<TModel>`) |
| CS1061 `ScreenRegistration` has no `PresenterType` | renamed | `ScreenType` |
| CS1061 `ScreenRegistry` has no `PresenterTypes` | renamed | `ScreenTypes` |
| CS1739 no parameter named `presenterType` | parameter renamed | `screenType` |

Tests change with the code: a fake `IXxxView` and a presenter test become direct ViewModel
assertions, and a row view test can use `FakeBindableView<T>` and
`ViewBindingsAssertions.AssertReleased` from `Cuvara.UIToolkit.TestSupport`
([MVVM.md](MVVM.md#testing)).

## Not changed in 0.13

The navigator, `ScreenOptions`, transitions, Back handling, retention, `ScreenSubscriptions`,
the screen registry's registration rules, `EcsAutoSinkBinder`, the ECS bridge, Screen Creator
and the sample screens behave as in 0.12.1. `BaseUIToolkitView` stays: `BaseBindableView`
derives from it.

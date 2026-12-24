# Loading Flow Sample

Two-scene flow demonstrating the screen navigator across scene boundaries:

1. **LoadingScene** — progress bar animates, then loads MainScene
2. **MainScene** — three buttons, each opening a different popup

## Setup

1. Import this sample from the Package Manager
2. Add both scenes to Build Settings:
   - `Assets/Samples/Cuvara UI Toolkit/0.1.0/Loading Flow/LoadingScene.unity` (index 0)
   - `Assets/Samples/Cuvara UI Toolkit/0.1.0/Loading Flow/MainScene.unity` (index 1)
3. Open LoadingScene, press Play

## What it shows

Every screen is MVVM: a ViewModel (`BaseScreenViewModel` / `BasePopupViewModel`) plus a
bindable view (`BaseBindableView<TViewModel>`). The ViewModel never touches its view; the
view queries its elements in the constructor and declares its bindings once in `OnBind`.
The navigator binds and unbinds the view automatically.

- `ResourceAssetLoader` — `IVisualTreeAssetLoader` backed by `Resources.Load`
- `RegisterScreen<TViewModel, TView>` / `RegisterPopup<TViewModel, TView>` and
  `nav.PushAsync<TViewModel>()` / `PushAsync<TViewModel, TModel>(model)`
- `BaseScreenViewModel` — lifecycle hooks (`OnActivate`/`OnDeactivate`/`OnSuspend`/`OnResume`),
  `OnBackRequested`, navigation through `Nav` from `UICommand`s
- `BasePopupViewModel[<TModel>]` — modal popups (Info, Confirm, Settings, Inventory); the
  Confirm popup receives its `ConfirmModel` in `OnInitializeAsync(model, ...)`
- `b.Text`, `b.Command` for labels and buttons; `b.Value` (TwoWay) for the settings sliders
  and toggle, which are input controls
- `BindableList<T>` + `b.List` + `BaseBindableItemView<T>` — the inventory `ListView`
- `BackNavigationSource` wired to navigator (Escape / Android back closes popups)
- `ScreenOptions.Modal | ScreenOptions.DimsBelow` — overlay that dims but does not suspend
- `LoadingScreenDriver` — the loading scene is a plain MonoBehaviour, outside the navigator

## Screens

| Key | Type | Description |
|-----|------|-------------|
| LoadingScreen | Screen | Progress bar with 6 animated steps |
| MainScreen | Screen | Three buttons: Info, Confirm, Settings |
| InfoPopup | Popup | Single "Got it" close button |
| ConfirmPopup | Popup | Cancel / OK, logs on confirm |
| SettingsPopup | Popup | Music + SFX sliders, fullscreen toggle |

## Source generator

The ViewModels in this sample use the package's source generator (`[ObservableProperty]` and
`[UICommand]`), so they are `partial` classes:

- Generated properties: `LifecycleText`, `DepthText` (Main screen); `LifecycleText`, `StateText`,
  `DepthText` (Second screen); `Title`, `Body` (Confirm popup); `MusicVolume`, `SfxVolume`,
  `Fullscreen` (Settings popup). Each comes from a private field marked `[ObservableProperty]`.
  The settings log their change in an `On<Name>Changed` partial hook.
- Generated commands: `InfoCommand`, `ConfirmCommand`, `SettingsCommand`, `InventoryCommand`,
  `ReplaceCommand`, `PushCommand`, `ModalCommand`, `PopCommand`, `PopToRootCommand`,
  `CancelCommand`, `OkCommand`, and `CloseCommand` in three popups. Each comes from a method
  marked `[UICommand]`. The popups hide the protected base `Close()` with `private new void Close()`
  so the generated command keeps the name `CloseCommand`.
- A generated property has a public setter, where the hand-written version had a private one.
- The view code and every binding path are the same as before.

The other samples are hand-written on purpose, so you can compare both styles.

The generator ships inside the package as an analyzer: no setup, no extra package. See the
Source generator section of `Documentation~/MVVM.md`.

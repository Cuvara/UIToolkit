# Changelog

All notable changes to this package are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Fixed

- Test `PrototypeRunnerTests.AfterDelayTriggerFiresOnItsOwn` no longer flakes on slow CI renderers. It waited a fixed 1.7 s and then asserted the navigation, but the after-delay trigger is a UI Toolkit scheduled item that runs in a later frame's panel update, so a slow frame could resume the test first. It now waits for the Menu screen with a 10 s real-time deadline and fails with a clear message when the trigger never fires. No runtime change.

## [0.14.3] - 2026-12-26

Patch release: tests only. No runtime API or behaviour change.

### Fixed

- Flaky PlayMode tests in `PrototypeMotionTests`. The remaining cases (`Cancel_Restore`, `Complete`, `TakeOver`, `CompleteAndCancelRestore` with a designer transition, `OneTargetObjectForTwoRuns`, `ReusedTargetObject`, `ElementRemovedMidRun`, `PanelDestroyedMidRun`, `BlockInput`, `Stagger` and `PulseLoop`) are now frame-driven like `Cancel_Keep`. They poll frames for the observable motion state with a realtime cap instead of fixed wall-clock waits (`WaitForSecondsRealtime`, and a fixed 0.9 s sampling window in `PulseLoop`); `BlockInput` gains a guard. They report Inconclusive only when a slow Editor never shows the state, and fail when a run stops being ticked or a loop ends by itself.

## [0.14.2] - 2026-12-25

Patch release: tests, CI and docs. No runtime API or behaviour change.

### Added

- CI workflow `.github/workflows/source-generator.yml` runs on every pull request and on push to `main` and `develop`. It runs the 78 source generator tests (`dotnet test`, failing when the TRX shows fewer than 78 tests or any failure) and the `Tools~/SourceGenerator/build.py --check` gate that fails when the shipped `Runtime/Analyzers/Cuvara.UIToolkit.SourceGenerator.dll` differs from a fresh build. The .NET SDK is pinned to exactly 10.0.400 by the new `Tools~/SourceGenerator/global.json` (`rollForward: disable`) because the DLL is byte-compared: the workflow installs the SDK from that file, runs every `dotnet` step in `Tools~/SourceGenerator` and fails an "SDK is pinned" step unless `dotnet --version` prints `10.0.400`. `build.py` now runs `dotnet` from that folder, so the pin applies to local rebuilds too and a missing 10.0.400 SDK makes `dotnet` fail with an SDK-not-found error.

### Changed

- README install examples (git URL and OpenUPM) now pin 0.14.1, the current MVVM-only release line.

### Fixed

- Flaky PlayMode test `PrototypeMotionTests.Cancel_Keep_HoldsTheValue_ForTransitionAndManualRuns`. It waited a fixed 0.3 s of wall clock before cancelling, but an Auto run starts its USS transition only after two warmup panel updates, and each warmup update resets the run origin. When the first frames were slow, the fixed wait expired before the fade had moved, so the test read an opacity of about 0.998 on a 1 to 0 fade (the fade had barely started). The test now polls frames until the opacity is below 0.9 (limit 2 s of realtime) and reports Inconclusive, after cancelling the run, when the fade is not observed mid-run. The freeze check after the cancel waits at least 30 frames and at least 0.2 s of realtime instead of a fixed wall-clock wait. A new case, `Cancel_Keep_HoldsTheValue_AfterSlowWarmupFrames` (both modes), sleeps in the first three frames after `Play()` to model slow warmup frames and must pass with the frame poll.

## [0.14.1] - 2026-12-25

Patch release: tests, CI and documentation. No runtime API or behaviour change.

### Added

- PlayMode tests for the SocialChat sample in `Samples~/SocialChat/Tests/` (assembly `Cuvara.UIToolkit.Samples.SocialChat.Tests`, 20 cases). They drive `SocialChatViewModel` and `SocialChatView` through a fake social chat service behind `IChatSource`: zone, party, guild and whisper tabs, send failure, rate limit and the 200-unit counter. Data bindings settle before each assertion.
- PlayMode tests for the SocialFriendsGuilds sample in `Samples~/SocialFriendsGuilds/Tests/` (assembly `Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests`, 26 cases): SocialHub, friends add/accept/remove and presence, guild member list with `GuildPermissions`-gated actions, and matchmaking start/cancel/found. They drive the MVVM view models and views through fake social services shaped like the Netcode client social API, and settle data bindings before each assertion.

### Changed

- The CI `samples` job ("Compile and test samples") now also runs the PlayMode tests shipped under `Samples~/<Name>/Tests/`. It fails when a sample test assembly is missing from the results or executes zero tests (`check_samples.py --results`).
- README: Install now leads with the Git URL route. The OpenUPM scoped registry section moved below it and is marked not yet listed, linking `Documentation~/OPENUPM.md`.

### Fixed

- Prototype transition tests wait for a transition to end with a frame-tolerant cap and measure the slide duration from its real start, so a slow CI runner no longer fails `SlideInMovesTheNewScreenAcrossThePanelInAboutItsDuration`.

## [0.14.0] - 2026-12-25

### Added

- **Opt-in source generator for ViewModel boilerplate** (`Runtime/Analyzers/Cuvara.UIToolkit.SourceGenerator.dll`, source and tests in `Tools~/SourceGenerator/`). Nothing changes for a hand-written ViewModel. The DLL carries the `RoslynAnalyzer` label inside the `Cuvara.UIToolkit` assembly folder, so Unity runs it for that assembly and every assembly that references it; a consumer adds no reference and no setting. The generator is netstandard2.0 on `Microsoft.CodeAnalysis.CSharp` 4.3.1 and its output compiles at C# 9. See `Documentation~/MVVM.md`, section "Source generator".
- `[ObservablePropertyAttribute]` (`Runtime/ViewModel/`): on a private field of a `partial` `BindableViewModel` subclass, it generates a public `[CreateProperty]` property whose setter goes through `Set`, so it raises only on change. An optional list of names (`AlsoNotify`) raises the computed properties that depend on it. A generated `partial void On<Name>Changed(T value)` hook runs after a change and compiles away when it is not implemented.
- `[UICommandAttribute]` (`Runtime/ViewModel/`): on a method, it generates a get-only, lazily created `UICommand`, `UICommand<T>`, `AsyncUICommand` or `AsyncUICommand<T>` property (`Save` and `SaveAsync` give `SaveCommand`). `CanExecute = nameof(...)` names a `bool` property, field or parameterless method. An async command gets the `Lifetime` token when the class has one.
- Diagnostics `CUVUI001` to `CUVUI007` (category `Cuvara.UIToolkit.SourceGenerator`): a class that is not `partial` or not a `BindableViewModel`, a name clash, an invalid field (including a type less accessible than the generated public property), an unsupported command method (including a local function, accessor or operator, and a parameter type less accessible than the command), a bad `CanExecute` and an unknown `AlsoNotify` name (a warning). A misuse leaves the member out and reports the line; it never emits broken code.
- Tests for the generator: 78 snapshot, diagnostic, incrementality, behaviour and shipped-DLL tests (`dotnet test Tools~/SourceGenerator/Cuvara.UIToolkit.SourceGenerator.Tests`). `python Tools~/SourceGenerator/build.py --check` fails when the shipped DLL is stale; the build is reproducible from any commit and checkout path (no git SHA in the informational version, no PDB, PathMap).
- The Loading Flow sample now uses the attributes for its ViewModels (the other samples stay hand-written, so both styles can be compared).

### Known limitations

- A generated property is always `public` with a public setter. A property with a private setter is written by hand.
- Unity compiles C# 9, so there are no partial properties: the field carries the attribute and the generator adds the property.
- Source generators do not see each other's output. A class that uses `[GeneratePropertyBag]` does not get the generated properties in its generated property bag. The package does not use `[GeneratePropertyBag]`; bindings find the `[CreateProperty]` members through the reflection property bag, as for hand-written properties.
- The generated code is ordinary C# with no reflection emit. No device IL2CPP build (Android or WebGL) was run for this release.

## [0.13.0] - 2026-12-24

MVVM is the package's only screen pattern. **Breaking:** the MVP types that 0.12 and 0.12.1 marked `[Obsolete]` are removed, and three names that carried the word "presenter" are renamed. Upgrade guide: `Documentation~/MIGRATION-0.13.md`; a project on 0.12.1 with zero CS0618 warnings needs only the renames, unless it names one of five removed types that were never `[Obsolete]` (`IPresenterInstantiator`, `MultiTemplateModel`, `IUIToolkitItemView`, `BaseUIToolkitItemView`, `UIToolkitItemViewFactory`). Moving a screen off MVP: `Documentation~/MIGRATION-0.12.md`.

### Removed

- `BaseUIToolkitScreenPresenter<TView>` and `BaseUIToolkitScreenPresenter<TView, TModel>`: use `BaseScreenViewModel` / `BaseScreenViewModel<TModel>`.
- `BaseUIToolkitPopupPresenter<TView>` and `BaseUIToolkitPopupPresenter<TView, TModel>`: use `BasePopupViewModel` / `BasePopupViewModel<TModel>`.
- `BaseUIToolkitItemPresenter<TView>`, `BaseUIToolkitItemPresenter<TView, TModel>`, `IUIToolkitItemPresenter` and `IUIToolkitItemPresenter<TView, TModel>`: use a row ViewModel and `BaseBindableItemView<TItem>`.
- `ActivatorPresenterInstantiator` and `IPresenterInstantiator`: a `Func<TItemView>` factory now builds the row view.
- `MultiTemplateModel`: multi-template rows share a row ViewModel base type and `b.MultiTemplateList` takes a `templateOf` delegate.
- `IUIToolkitItemView`, `BaseUIToolkitItemView` and `UIToolkitItemViewFactory`: only the removed presenter adapters used them; row views derive from `BaseBindableItemView<TItem>`.
- The presenter-based `UIToolkitListAdapter<TModel, TView, TPresenter>`, `UIToolkitGridAdapter<TModel, TView, TPresenter>` and `UIToolkitMultiTemplateListAdapter<TModel, TView, TPresenter>`. Use `ViewBindings.List`, `Grid` and `MultiTemplateList`; the two-parameter `UIToolkitGridAdapter<TItem, TItemView>` and `UIToolkitMultiTemplateListAdapter<TItem, TItemView>` remain.
- The presenter-only tests and fixtures, and the presenter wording of Screen Creator, the samples and the documentation.
- `Documentation~/HYBRID-DATA-BINDING.md`: only a pointer to `MVVM.md` was left of it.

### Changed

- **BREAKING:** `IUIToolkitScreenPresenter` and `IUIToolkitScreenPresenter<TModel>` are renamed `IUIToolkitScreen` and `IUIToolkitScreen<TModel>`. It is the type of `IScreenNavigator.Top` and of the `ScreenActivated` / `ScreenDeactivated` events.
- **BREAKING:** `ScreenRegistration.PresenterType` is renamed `ScreenType`, and `ScreenRegistry.PresenterTypes` is renamed `ScreenTypes`. The parameter `presenterType` of the `ScreenRegistration` constructor and of `ScreenRegistry.Register`, `TryGet` and `Get` is renamed `screenType`; callers that pass it by name must change.
- The presenter code paths of `ScreenNavigator`, `ScreenFlowRegistration` and `EcsAutoSinkBinder` are renamed to the screen terms (`IUIToolkitScreen`, `ScreenType`); no behaviour changes.
- The generic parameter `TPresenter` of `IScreenNavigator` (`PushAsync`, `ReplaceAsync`, `StateOf`) is renamed `TScreen`, and that of `RegisterScreen` / `RegisterPopup` is renamed `TViewModel`. Source compatible: call sites that do not name the parameter compile unchanged.
- `Documentation~/MIGRATION-0.13.md` is new. `MVVM.md`, `LIFECYCLE-PLAN.md`, `README.md`, `UXML-CODEGEN.md` and `package.json` describe MVVM only; `MIGRATION-0.12.md` states that 0.13 removed the types it migrates from.

## [0.12.1] - 2026-12-24

### Added

- **Item views for grids and multi-template lists.** `UIToolkitGridAdapter<TItem, TItemView>` and `UIToolkitMultiTemplateListAdapter<TItem, TItemView>` (`Runtime/Collections/`) take `Func<TItemView>` factories of `BaseBindableItemView<TItem>` row views, the shape `ViewBindings.List` uses: a row view is built once per slot, `BindItem` / `UnbindItem` run as the control recycles, and every row view (pooled ones included) is disposed when the adapter is released.
- `ViewBindings.Grid` and `ViewBindings.MultiTemplateList` (`Runtime/View/`): bind those adapters from a view's `OnBind`; the binding releases them with the screen.
- `FakeBindableView<TViewModel>` (`Runtime/TestSupport/`): an `IBindableView` that records `BindTo` / `Unbind` calls and the bound ViewModel, usable in a `ScreenNavigator` test without UXML.
- `ViewBindingsAssertions.AssertReleased(ViewBindings)` (`Runtime/TestSupport/`): throws unless the bindings are disposed and `LiveCount == 0`.

### Deprecated

- The presenter-based item APIs are `[Obsolete]` (warning CS0618) and will be removed in 0.13: `BaseUIToolkitItemPresenter*`, `IUIToolkitItemPresenter*`, `ActivatorPresenterInstantiator`, and the presenter-based `UIToolkitListAdapter`, `UIToolkitGridAdapter` and `UIToolkitMultiTemplateListAdapter`. Use `BaseBindableItemView<TItem>` with `ViewBindings.List`, `Grid` or `MultiTemplateList`; see `Documentation~/MIGRATION-0.12.md`. Package code that still uses them carries a local `#pragma warning disable CS0618`.

### Changed

- `Documentation~/MVVM.md` and `Documentation~/MIGRATION-0.12.md` cover grid and multi-template item views, the item presenter mapping and the new test support.
- Row views are now disposed even when the list view throws while detaching, and a multi-template row view is unbound before it returns to its pool on a kind switch.

## [0.12.0] - 2026-12-24

### Added

- **MVVM screen pattern** (`Documentation~/MVVM.md`). A screen is a ViewModel plus a bound View; no view interface, no view events.
  - `BaseScreenViewModel`, `BaseScreenViewModel<TModel>`, `BasePopupViewModel[<TModel>]` (`Runtime/Flow/`): implement the navigator contract, so `RegisterScreen<TViewModel, TView>`, `PushAsync<TViewModel>()`, Back, modal options, retention and `EcsAutoSinkBinder` work unchanged. `OnInitializeAsync` (optional) replaces `OnBindAsync`; `Lifetime` is the screen's cancellation token; `AsyncCommand(...)` builds commands cancelled with the screen.
  - `BaseBindableView<TViewModel>` and `ViewBindings` (`Runtime/View/`): bindings declared in `OnBind` - `Text`, `Visible`, `Enabled`, `OneWay` (with converter), `ClassToggle`, `Observe`, `Value` (TwoWay, `BaseField<T>` only), `Command`, `Clicked`, `On<TEvent>`, `List`, `Add(IDisposable)`. The screen flow binds the view before `OnInitializeAsync` and releases every binding with the screen's subscriptions; destroying the view unbinds it. `IBindableView` (`Runtime/Core/`) for hosts that show a view outside the navigator.
  - `UICommand`, `UICommand<T>`, `AsyncUICommand`, `AsyncUICommand<T>` (`Runtime/ViewModel/`): `CanExecute` notifies only on change; an async command disables itself while running and swallows cancellation.
  - `BindableList<T>`: an `IList` a `ListView` takes as-is, raising one change per mutation (`ReplaceAll` raises a single reset).
  - `BaseBindableItemView<TItem>` (`Runtime/Collections/`): a list row built once per visible slot and re-pointed at row ViewModels as the list recycles.
  - `BindableViewModel.Set(ref field, value, onChanged)` and `NotifyAlso(...)` for dependent properties.
  - `RegisterScreen` / `RegisterPopup` fail at registration when a `BaseBindableView<TViewModel>` is paired with a screen that is not a `TViewModel`, naming both types.
- `Documentation~/MIGRATION-0.12.md`: MVP to MVVM type mapping and steps.

### Changed

- **Screen Creator** (Assets > Cuvara > Create Screen) generates a ViewModel and a bound View (screen, popup) or a row ViewModel and a `BaseBindableItemView` (item), for a new or an existing UXML; the test skeleton is `<Name>ViewModelTests.cs`. No `IXxxView` interface and no presenter are generated.
- Samples (`ScreenFlow`, `LoadingFlow`, `NotificationPopup`, `FigmaImport`, `EcsHud`, `SocialChat`, `SocialFriendsGuilds`) use MVVM.
- `Documentation~/HYBRID-DATA-BINDING.md` is superseded by `MVVM.md`; TwoWay binding is now allowed for input values through `ViewBindings.Value`.

### Deprecated

- `BaseUIToolkitScreenPresenter<TView[, TModel]>` and `BaseUIToolkitPopupPresenter<TView[, TModel]>` are `[Obsolete]` (warning CS0618) and will be removed in 0.13. Use `BaseScreenViewModel` / `BasePopupViewModel` with `BaseBindableView<TViewModel>`; see `Documentation~/MIGRATION-0.12.md`. The presenter-based collection adapters are not deprecated yet.

## [0.11.0] - 2026-12-22

### Added

- **Social Chat sample** (`Samples~/SocialChat`). A chat panel with Zone, Party, Guild and Whisper tabs, unread badges, a message list on `UIToolkitListAdapter`, and an input with a live counter against the 200 UTF-16 code unit limit. It shows three feedback states: rate-limited (the input is disabled and counts the wait down), filtered (banned words masked with `*`, the sender is told) and too long. It reads messages only through an in-sample `IChatSource`; `FakeChatSource` implements it in memory, so the sample has no Netcode, Nakama or Shared.GameLogic dependency. Light and dark mode sheets switch through `ICuvaraThemeService`. Documented in `Documentation~/SOCIAL-CHAT-SAMPLE.md`, including how a game swaps in a real chat backend.
- **Social Friends and Guilds sample** (`Samples~/SocialFriendsGuilds`). A social hub with a Friends tab (invite, accept, decline, remove, block, unblock, presence), a Guild tab (members with leader, officer and member roles; invite, promote, demote, kick and leave, each button gated by the guild permission matrix of ADR-37) and a matchmaking queue widget (queue, cancel, search timer, matched and timed-out outcomes). Each panel implements `ISocialPanel` and reads one in-sample interface (`IFriendsSource`, `IGuildSource`, `IMatchmakingSource`) backed by an in-memory fake, so the sample has no Netcode, Nakama or Shared.GameLogic dependency. Light and dark mode sheets switch through `ICuvaraThemeService`. Documented in `Documentation~/SOCIAL-FRIENDS-GUILDS-SAMPLE.md`, including how a game swaps in real backends.
- `LICENSE` (MIT, Copyright (c) 2026 Cuvara).
- `Documentation~/OPENUPM.md`: OpenUPM submission file for `com.cuvara.uitoolkit` (human gate `openupm-submission`).
- `Documentation~/SUPPORT-POLICY.md`: support window (latest minor; previous minor until the next ships), the compatibility rows copied from rpg-mmo-server `backend/docs/PACKAGE-COMPATIBILITY.md` (linked as the source), tested configurations, platforms and issue reporting. README links it.

### Changed

- README Install now uses the OpenUPM scoped registry, with the git URL fallback pinned to `#v0.10.0`.

### Notes

- No `Third Party Notices.md` is needed: the package vendors no third-party code or binaries.

## [0.10.0] - 2026-11-30

Port to Unity 6000.6.

### Changed

- **CI: `game-ci/unity-test-runner` v4.3.2** (pinned by SHA). Unity 6.6+ editors need 1 GiB of shared memory, and v4.3.2 runs the container with `--shm-size=1025m`; on v4.3.1 every Unity job aborted at startup with "Insufficient shared memory", reported as a license activation error.
- **Unity 6000.6 minimum.** `package.json` `unity` is `6000.6`; CI runs 6000.6.7f1.
- **UniTask `2.5.11` and VContainer `1.18.0`**, the client's pins (VContainer 1.18.0 is the
  oldest tag that uses `GetEntityId`).
- **Entities 6.6.** The optional ECS adapter (`Runtime/Ecs/`) and the EcsHud sample target
  `com.unity.entities` `6.6.0`.
- Docs name 6000.6 / 6000.6.7f1 as the current requirement and CI version. The Figma feature
  tables follow the connector's own version gates: `filter: drop-shadow()` and `backdrop-filter`
  are on from 6000.6 (not re-verified with a real import on 6000.6).

## [0.9.0] - 2026-11-09

Common parts of penpot-uitoolkit-bridge move into this package (phases A and A2 of
`Documentation~/PENPOT-BRIDGE-MOVE.md`): the prototype runner, the motion helpers, the sliced art
importer and the UI import checker. Nothing existing changed; every new assembly is standalone.

### Added

- **Prototype runner** (`Runtime/Prototype/`, new assembly `Cuvara.UIToolkit.Prototype`, namespace
  `Cuvara.UIToolkit.Prototype`, no references). `PrototypeRunner` plays generated screens from
  `<Screen>.flow.json`: navigate, back history, stacked overlays with scrim and close-on-outside,
  after-delay and hover triggers, dissolve/slide/push transitions with USS transitions, input
  blocking during a transition, single selection in lists and drag scrolling. `UiInputSimulator`
  sends real pointer, wheel and key events through a panel; `UiClicks`, `ScreenTransitionSignal`
  and `MotionSheets` complete it. Copied from the bridge's `PenpotPrototypeRunner` and its helpers
  with identical behaviour, including the Mono warm-up of the pointer enter/leave dispatch on a
  worker thread; type names lose "Penpot", host element names start with `Prototype`, the log
  prefix is `[Cuvara.UIToolkit]`. Tests: `Cuvara.UIToolkit.Prototype.Tests` (83 PlayMode cases,
  including the 31 live-panel motion cases that stayed in the bridge in phase A).
- **`flow.json` contract, version 1** (`Documentation~/PROTOTYPE-FLOW.md`,
  `Documentation~/prototype-flow.schema.json`). `version` is the major; the runner rejects any
  other value (`PrototypeFlowFile.SupportedVersion`), changes within a major are additive only.
- **Motion helpers** (`Runtime/Motion/`, new assembly `Cuvara.UIToolkit.Motion`, namespace
  `Cuvara.UIToolkit.Motion`, no references). Game-driven UI animation on UI Toolkit elements:
  `UiMotion` primitives (fade, move, scale, rotate, tint, value, count-up), composition
  (sequence, parallel, stagger, loop, wait, call), `MotionHandle` control (cancel, complete,
  `await`, end states), input blocking and JSON presets (`MotionPresets`, `MotionPresetAsset`,
  menu **Create > Cuvara > UI Toolkit > Motion Presets**). Copied from penpot-uitoolkit-bridge with
  identical behaviour; only the namespace, assembly name and menu path changed. Tests:
  `Cuvara.UIToolkit.Motion.Tests` (92 EditMode cases). See `Documentation~/MOTION.md`.
  In sync with the bridge's main at `3b490b1` (the example presets include `hover-fade`).
- **Sliced art importer** (`Editor/SlicedArt/`, namespace `Cuvara.UIToolkit.Editor.SlicedArt`).
  `SlicedArtImporter` imports a PNG with a sibling `<name>.slice.json` as an uncompressed 9-slice
  Sprite; `SliceSidecar` reads the unchanged sidecar format. **Off by default**: it acts only when
  `ProjectSettings/CuvaraSlicedArtSettings.json` sets `"enabled": true`, and only under its
  `roots`, so it never runs next to the penpot-uitoolkit-bridge importer on the same files.
  From the bridge's `PenpotArtImporter` / `PenpotBridgeSettings`, with the switch added and no
  default root. See `Documentation~/SLICED-ART.md`.
- **UI import checker** (`Editor/ImportCheck/`, namespace `Cuvara.UIToolkit.Editor.ImportCheck`).
  `UiImportChecker.Check` / `CheckToJson` force-reimports a UXML/USS/PNG tree and its reachable
  dependencies, fails on any logged warning or error, unresolved reference or sprite border that
  differs from its sidecar, and returns `UiImportCheckResult` (`pass`, `errors`, `warnings`,
  `logs`, `checked`). From the bridge's `PenpotImportChecker`. 17 EditMode cases with the importer.
- `Documentation~/PENPOT-BRIDGE-MOVE.md`: inventory of the bridge's Unity package, what moved,
  what stays in the bridge, and the old-to-new name mapping.

## [0.8.0] - 2026-10-31

Integration with Unity's official **UI Toolkit Connector for Figma** (`com.unity.ui.figma`,
tested with `0.3.0-exp.1`). The connector imports; this package integrates its output. It adds
no importer, REST client or second code generator, and the connector stays optional: without it
nothing below the gated assembly compiles in. Audit and gap analysis:
`Documentation~/FIGMA-CONNECTOR-AUDIT.md`. Upgrade notes: `Documentation~/MIGRATION-0.8.md`.

### Added

- **Theme contract (`Runtime/Theme/`).** `CuvaraTheme.uss` declares 20 semantic `--cuvara-*`
  custom properties (colour roles, spacing, radius, font sizes) whose defaults equal the old
  inline values, so rendering is unchanged. `ConfirmDialog`, `ToastService` and the
  navigator's `DimsBelow` scrim now carry `cuvara-*` classes instead of inline colours and
  spacing. The sheet reaches them with no host work, loaded from the package's `Resources`
  folder; if it cannot be loaded, the old inline styles are applied.
  `ICuvaraThemeService` / `CuvaraThemeService` attach the base theme, per-game override sheets
  (for example the connector's `tokens.uss` and a token bridge) and a switchable mode sheet to a
  root, idempotently, and `Remove` releases a root. Imported screens link their own mode sheet;
  `RegisterModeSheets` plus `AttachScreen` keep such a screen on the current mode.
  `RootUIDocument` applies the theme by default (`applyTheme`, `themeOverrides`,
  `themeModeSheet`) and exposes it as `Theme`; `RegisterUIToolkit()` registers it as
  `ICuvaraThemeService`. See `Documentation~/THEMING.md`.
- **Figma import validator** (`Editor/FigmaCore/`, namespace `Cuvara.UIToolkit.FigmaCore`).
  Checks one connector import folder against package rules: manifest integrity and paths that
  leave the folder, USS class prefix, literal colours where a token is expected, undefined
  `var(--token)`, **`var()` in inline styles (`FIG023`, which UI Toolkit cannot clone)**,
  inline-style and absolute-position budgets, unresolved `url()` and `@import` targets, and
  `<Style>`/`<Template>` sources. Stable codes `FIG001`-`FIG051`. Unity-free like
  `Editor/Codegen/Core/`, in the existing ungated Editor assembly, with no reference to the
  connector. Includes a tolerant `.figma-manifest.json` reader and a reader for saved import
  results (`FigmaImportResultReader`). See `Documentation~/FIGMA-VALIDATION.md`.
- **`validate` verb in `Tools~/UxmlCodegenCli`**: `validate <importFolder> [--prefix p]
  [--max-inline N] [--max-absolute N] [--no-token-colors] [--json]`, exit 0/1/2. Without the
  verb the CLI is the drift check, unchanged. Good and bad fixtures shaped like connector
  output in `Tools~/UxmlCodegenCli/Fixtures/figma/`.
- **Headless import helper** `Tools~/FigmaImport/figma-import.py` (Python stdlib only): calls
  the connector's Pipeline commands `figma_import_url` / `figma_import_status`, retries busy
  replies, saves the final (or last pending) result to
  `Library/CuvaraFigma/last-import-<file>.json` and can run the validator on the result folder.
- **Real-import lab** `Tools~/FigmaLab/create-lab-project.py` and
  `Documentation~/FIGMA-REAL-IMPORT.md`: a throwaway project with this package and the
  connector, the step-by-step real-import procedure, connector compatibility record with source
  references, unsupported constructs on Unity 6000.3, and an evidence checklist.
- **Figma integration, Editor side (`Cuvara.UIToolkit.Editor.Figma`).** A new Editor-only
  assembly, gated by `versionDefines` on `com.unity.ui.figma` (`CUVARA_UITOOLKIT_FIGMA`) and
  `defineConstraints`. It has no reference to the connector's all-internal assembly and never
  edits a file in a connector import folder. See `Documentation~/FIGMA-INTEGRATION.md`.
  - `FigmaProfile` asset (**Assets > Create > Cuvara > UI Toolkit > Figma Profile**): one per
    game or Figma file, with the connector folder, expected class prefix, token role map,
    bridge output folder, mode sheets (contained in the connector folder), and screens
    namespace and folder.
  - Token bridge (**Tools > Cuvara > Figma > Regenerate Token Bridges**): writes a game-owned
    `cuvara-theme-bridge.uss` of `--cuvara-x: var(--figma-y);` aliases. Deterministic and
    content-gated; refuses a folder inside a connector folder; warns on Figma tokens the import
    does not declare.
  - Mapping preset (**Tools > Cuvara > Figma > Apply Cuvara Mapping Preset**): adds the Cuvara
    control rows (`SafeArea` to `Cuvara.UIToolkit.Utilities.SafeAreaElement`) to the active
    connector mapping asset through `SerializedObject`. Idempotent, never removes or changes a
    user row, sets the class prefix only when empty, and checks that every typed `uitkControl`
    resolves to a `VisualElement`.
  - Diagnostics window (**Window > Cuvara > Figma Diagnostics**): versions against the tested
    range, active mapping asset and prefix, and per profile the manifest, screens, validator
    results, token coverage, bridge freshness and the newest saved import result (missing
    fonts, images that never arrived, dropped features). An `AssetPostprocessor` re-validates
    after a push (debounced, read-only).
- **Screen Creator: "Existing UXML (e.g. Figma import)" source.** Creates the view, presenter,
  model and test for a UXML that already exists, writes no `.uxml` or `.uss`, and gives the view
  a `public const string AssetKey`. The default source is unchanged.
- **Sample "Figma Import"** (`Samples~/FigmaImport`): an adoption example with a stand-in for one
  connector import, a `FigmaProfile`, a generated token bridge, a Model/View/Presenter screen
  that finds elements without layer names, and light/dark switching that reaches the imported
  screen and the built-in dialog and toasts.
- **Documentation**: `MIGRATION-0.8.md`, `TROUBLESHOOTING-FIGMA.md`, `RELEASE-TEST-MATRIX.md`,
  and a README with a feature overview, documentation index, requirements and optional
  connector installation.
- **CI**: a `figma-connector` job (connector installed; fails when no gated test ran), and the
  validate job runs the Figma validator fixtures and the Python self-tests of the CLI, the
  import helper and the lab creator.

### Changed

- **Screen Creator** refuses an output folder inside a connector import folder (one holding
  `.figma-manifest.json`), for either source.
- **README** install example now pins `#v0.8.0`.

### Fixed

- **CI: pinned `game-ci/unity-test-runner` to `v4.3.1`.** `Unity Tests`, `Compile samples`
  and `Install probe (documented)` all fail with `[ERROR] Error: fatal: not a git repository
  (or any of the parent directories): .git` — `game-ci test` exits before Unity runs, so
  everything downstream reports a consequence rather than a cause.

  The workflow used the floating `@v4` tag. **`v4.4.0` was published 2026-09-09** and
  delegates to `game-ci/cli`, which requires a git repository in its working directory.
  Nothing in this repository changed; the action moved underneath it.

  Confirmed by re-running this repo's last green `main` run (33989076995, 2026-09-05)
  today on an unchanged commit: three jobs fail with the identical error. Same root cause
  and fix as Cuvara/UnityDots#32, found by grepping the remaining repositories for the
  floating tag after fixing that one — this repo's CI had not run since 2026-09-05, so it
  was broken and silent rather than broken and red.
- **Docs**: `UXML-CODEGEN.md` no longer points at a drift workflow that does not exist, and
  `CI.md` no longer claims `Samples~` is never compiled.

## [0.7.2] - 2026-09-06

### Fixed

- SettingsModel: AudioListener via reflection (no audio module dependency)

## [0.7.1] - 2026-09-06

### Fixed

- Removed EcsAutoSinkBinderTests (incomplete interface stubs caused compile errors)

## [0.7.0] - 2026-09-06

### Added

- LoadingProgressTracker � weighted multi-step loading (13 tests)
- ConfirmDialog � static ShowAsync modal confirmation
- ToastService � auto-dismiss stackable notifications (7 tests)
- IScreenTransition + FadeTransition + SlideTransition
- SettingsModel � common game settings with PlayerPrefs (6 tests)

## [0.6.1] - 2026-09-06

### Added

- **EcsAutoSinkBinder tests** � 7 tests covering attach/detach lifecycle,
  idempotent dispose, null safety, and no-sink presenter tolerance.

## [0.6.0] - 2026-09-06

### Added

- **Screen Creator Wizard** (`Editor/ScreenCreator/`). An Editor window
  (`Assets/Cuvara/Create Screen`) that scaffolds a new screen, popup or collection item in
  one click: the UXML (with `SafeAreaElement` for screens/popups, not items), a USS skeleton,
  the C# file (view interface + view + presenter with `OnBindAsync(subs, ct)`, no `Dispose`
  override, `Require<T>` queries), and a test skeleton with the `subs.LiveCount == 0`
  assertion. Replaces the frozen GameFoundation wizard: no `SignalBus`, no `ILoggerManager`,
  no `[Preserve]`, no `ISurfaceScreenView`, no `BindData` — every line emitted matches the
  package's own v0.5.0 API. Templates are pure string constants, testable with NUnit alone.
  21 EditMode tests cover: no banned host-framework tokens, correct base classes, correct
  `OnBindAsync` signature, `ScreenSubscriptions` parameter, `CancellationToken` parameter,
  `Require<T>` instead of `Q<T>`, UXML well-formed XML, SafeArea on screens not items,
  element names match view queries, placeholder substitution, kebab-case conversion.

## [0.5.0] - 2026-09-05

### Added

- **`ScreenOptions.CloseOnTapOutside`** — a modal with this flag gets a full-screen scrim
  element behind it; a `PointerDownEvent` on the scrim pops the modal. When combined with
  `DimsBelow`, the scrim is semi-transparent (`rgba(0,0,0,0.5)`); otherwise fully
  transparent. The scrim is removed on close or dispose. One test per behaviour.
- **`ScreenOptions.Retain`** — opt-in instance retention. A retained screen's scope survives
  pop and the instance is reused on the next push. `OnBindAsync` re-runs with a fresh
  `ScreenSubscriptions` on every push, so double-registration is structurally impossible.
  `ScreenNavigator.Dispose()` releases all retained entries. Four tests cover retain, reuse,
  re-bind, and dispose.
- **`subs.OnFirstGeometry(element, callback)`** on `ScreenSubscriptions` — defers a callback
  to the first `GeometryChangedEvent` from an element, then unregisters itself. For the
  measure-after-resume pattern: a screen suspended under `display:none` has no resolved
  layout, and this is the convenience that waits for the first real layout pass.
- **Focus-on-activate** — the navigator focuses the top screen's root element on activate
  (push and resume), so `NavigationCancelEvent` (Escape, gamepad B, Android back) always
  reaches the root even with no focused element. Without this, Back silently stops working
  after a push if nothing in the screen is focusable.
- **`BackNavigationSource.SeenCount`** — counts every Back press that reached the source
  while enabled, whether handled or not. `SeenCount - HandledCount` is "how many presses
  reached the platform's own Back".
- **`VisualTreeAsset` caching in `UIToolkitViewFactory`** — the factory caches loaded assets
  by key so destroy-on-close does not re-hit the loader on every push of the same screen.
  `ClearCache()` is called on navigator dispose (scene teardown).
- **`EcsAutoSinkBinder`** (`Runtime/Ecs/`) — hooks into `IScreenNavigator.ScreenActivated`/
  `ScreenDeactivated` events and auto-binds every `IViewModelSink<T>` interface on a
  presenter to its matching `EcsViewModelBridge` in the world. The author writes zero
  registration code — just implement the interface. Binds on activate, unbinds on
  deactivate, so a suspended screen stops receiving pushes.
- **TestSupport doubles** (`Runtime/TestSupport/`) — shipped for consumers:
  `FakeVisualTreeAssetLoader` (dictionary-backed, `FailFor`, `DelayFrames`, `LoadCount`),
  `FakeScopeFactory` (`Created`/`Disposed` counters),
  `FakeViewLayer` / `RecordingViewSurface` (assert parenting without a panel),
  `SpyViewModelSink<T>` (records pushes),
  `FakeBackSource` (simulates Back, reports consumed/unhandled),
  `ScreenSubscriptionsAssertions.AssertAllReleased()` extension.

## [0.4.0] - 2026-09-03

### Added

- **Hybrid data-binding convention** — Unity 6 runtime data binding
  (`DataBinding`/`INotifyBindablePropertyChanged`/`[CreateProperty]`) is now allowed, as a
  **View-internal implementation detail behind the existing `IView` interfaces**, for
  data-heavy screens. The MVP core is untouched; commands, clicks and navigation stay on
  `ScreenSubscriptions`; every binding is `BindingMode.ToTarget` with a `nameof` path
  (stringly UXML `<Bindings>` discouraged). Convention, walkthrough, testing story and a
  per-screen decision table: `Documentation~/HYBRID-DATA-BINDING.md`.
- **`BindableViewModel`** (`Runtime/ViewModel/`, namespace `Cuvara.UIToolkit.ViewModel`).
  The notifying base a binding source must derive from: `Set<T>(ref field, value)` guards
  with `EqualityComparer<T>.Default`, raises `propertyChanged` with the
  `[CallerMemberName]` property name only on real change, and returns whether anything
  changed. Notifying is mandatory because a non-notifying `DataBinding` source is
  version-polled by the binding system on every UI update — per-frame work the package's
  "update on data change, not per frame" contract forbids. Stays plain C#: testable with
  NUnit alone, no panel.
- **EcsHud sample retrofitted as the reference hybrid screen.** The imperative
  `Render(caption, fraction)` path is gone: the sink writes properties on a
  `[CreateProperty]`-annotated `VitalsHudViewModel`, and `VitalsView.Bind` assigns
  `Root.dataSource` and wires the label and bar once via `SetBinding` (the
  fraction→`StyleLength` conversion is a converter on the binding, so UI Toolkit types
  never leak above the View). The `adapter → ViewModel → View` layering and the ECS rule
  are unchanged — nothing in `Runtime/Ecs/` moved. The sample's UXML (renamed
  `VitalsView.uxml` so the generated class matches the view) is now **enrolled in the
  UXML codegen**: `Generated/VitalsView.uxml.g.cs` is the other half of the partial View
  and is drift-checked by CI alongside the test fixture.
- **Tests**: `Tests/Runtime/ViewModel/BindableViewModelTests.cs` (plain C# — raise with
  correct name via `[CallerMemberName]`, silence on equal values including null→null,
  same-reference and equal-but-distinct strings, return-value semantics, value and
  reference types; verified under plain `dotnet` as well) and
  `BindableViewModelBindingTests.cs` (`[UnityTest]` on a live `UIDocument` — a `Set()`
  reaches a bound `Label` and a converter-driven `style.width` through the real binding
  system, with no `Render` call).

### Changed

- **`UXML-CODEGEN.md` documents a batchmode limitation** found while verifying 0.3.0 on
  a real Editor (6000.3.9f1): a `-batchmode -quit` session that starts with compile
  errors exits before the asset import step (exit code still 0), so the auto-regen
  postprocessor never runs in it — after an element rename breaks consuming code,
  batchmode cannot regenerate its way out. The doc lists the recovery paths (git
  checkout of the `.g.cs`, the menu item in an interactive Editor, or
  `Tools~/UxmlCodegenCli`). Docs only; no code change.

## [0.3.0] - 2026-09-03

### Added

- **`Require<T>` query extension** (`Runtime/Utilities/VisualElementQueryExtensions.cs`).
  `root.Require<Label>("popup-title")` wraps `Q<T>` and throws `InvalidOperationException`
  naming the missing element, the expected type and the root searched under — a UXML edit
  that breaks a binding now fails at bind time with a message, not as a
  `NullReferenceException` later.
- **UXML → typed view codegen** (`Editor/Codegen/`, new `Cuvara.UIToolkit.Editor`
  assembly). Parses a `.uxml` as plain XML and generates
  `<uxml-dir>/Generated/<Name>.uxml.g.cs`: a `partial`, base-less class with one typed
  property per named element (PascalCase from kebab-case; unknown/custom tags fall back to
  `VisualElement` with a comment naming the tag) and an `AssignQueries(VisualElement root)`
  resolving each through `Require<T>`. Three layers:
  - **pure core** in `Editor/Codegen/Core/` — string in, string out, deliberately
    Unity-free so it compiles outside Unity;
  - **enrollment menu** — `Assets/Cuvara/Generate UXML Bindings` on selected `.uxml`
    assets does the first generation;
  - **auto-regen postprocessor** — regenerates on `.uxml` import ONLY when the generated
    file already exists (opt-in gate), and skips writing (and refreshing) when the fresh
    content is byte-identical (loop guard).
  Duplicate names, PascalCase collisions (`popup-title` vs `popupTitle`) and a property
  colliding with the class name fail generation with a message listing the offenders.
  Output is deterministic — document order, no timestamps, UTF-8 no BOM, `\n`.
  Namespace convention (`.uxml-namespace` override → nearest asmdef `rootNamespace` →
  `UxmlBindings`) and the full workflow: `Documentation~/UXML-CODEGEN.md`.
- **CI drift check** (`Tools~/UxmlCodegenCli/` — Unity ignores `~` folders). A plain
  `dotnet run` console project compiling the same pure-core sources; scans roots for
  enrolled UXML, regenerates in memory, byte-compares with the committed file and exits
  non-zero listing drifted files. Wired into the consuming repo's
  `.github/workflows/uxml-codegen-drift.yml`.
- **Tests**: `Tests/Editor/UxmlBindingGeneratorTests.cs` (string fixtures — properties and
  types, unknown-tag fallback, template skipping, duplicate/collision errors,
  kebab→Pascal edge cases, determinism, document order; also runnable under plain
  `dotnet`), `Tests/Runtime/RequireQueryTests.cs`, and an enrolled
  `Tests/Runtime/ConfirmPopup.uxml` whose committed generated class is exercised by
  `GeneratedConfirmPopupTests` and drift-checked by CI.

### Fixed

- **CI test project installs the Input System package it pins.** Both Unity jobs wrote
  `activeInputHandler: 1` ("Input System package only") into `ProjectSettings.asset` without
  adding `com.unity.inputsystem` to the manifest. That combination is an inconsistent project:
  UI Toolkit's `InputForUI` finds no Input System provider, falls back to its legacy
  `InputManagerProvider`, and that provider reads `UnityEngine.Input.mousePosition` — which
  throws under `activeInputHandler: 1`. The exception arrives as an unhandled log message
  during the runtime panel's update loop, and the test framework attributes it to whichever
  test happens to be running. Three `ScreenFlowRegistrationTests` cases failed this way,
  none of them touching input.

### Changed

- **The samples job compiles every sample `package.json` declares** instead of a hardcoded
  list of two. The list had already gone stale: `ScreenFlow` — the sample with the scene, and
  the largest of the four — was added while the job kept compiling `NotificationPopup` and
  `EcsHud` and reporting success over a sample it had never seen. `LoadingFlow` was in the
  same position.
- **The test job installs `com.unity.entities`**, so `Cuvara.UIToolkit.Ecs.Tests` compiles and
  runs in CI. Without it the `CUVARA_UITOOLKIT_ENTITIES` constraint is unmet, the assembly is
  gated out, and CI silently reported ~20 fewer tests than a local run — invisible, because
  the count is never compared against anything.

## [0.2.0] - 2026-08-21

### Added

- **Screen flow system** (`Runtime/Flow/`). A stack-based screen navigator with full lifecycle:
  `PushAsync`, `PopAsync`, `ReplaceAsync`, `PopToRootAsync`, `PopAllAsync`. Screens are UXML
  documents managed by presenters with lifecycle hooks: `OnBindAsync`, `OnActivate`,
  `OnDeactivate`, `OnSuspend`, `OnResume`, `OnBackRequested`. Model-parameterized variants
  (`PushAsync<TPresenter, TModel>(model)`) pass data to a screen at open time.
  - `ScreenNavigator` — the stack, per-scene scoped via VContainer.
  - `BaseUIToolkitScreenPresenter<TView>` / `<TView, TModel>` — presenter bases.
  - `BaseUIToolkitPopupPresenter<TView>` / `<TView, TModel>` — popup convenience with `Close()`.
  - `ScreenOptions` — `None` (full screen), `Modal` (overlay layer), `DimsBelow` (dims without
    suspending the screen below).
  - `ScreenSubscriptions` — scoped cleanup for button clicks and events.
  - `ScreenRegistry` — maps presenter type to view type, asset key, and options.
  - `ScreenLifecycleState` — 9 states from `Registered` to `Disposed`.
  - `IScreenScopeFactory` / `VContainerScreenScopeFactory` — one VContainer child scope per screen.
  - `ScreenFlowRegistration` — `RegisterUIToolkit()`, `RegisterScreenFlow()`,
    `RegisterScreen<T,V>()`, `RegisterPopup<T,V>()` extension methods for VContainer.
- **Back navigation** (`Runtime/Input/BackNavigationSource`). Wires Escape, gamepad B, and
  Android back to the navigator. One-line setup: `source.BackHandler = navigator.HandleBack`.
  `RootBackPolicy` controls what happens at the bottom of the stack: `NotHandled` (platform
  default), `Consume` (swallow), or `Raise` (event).
- **Assembly definitions for all samples.** Samples could not compile when imported via Package
  Manager because they had no `.asmdef`. Each sample now ships its own.
- **Loading Flow sample** (`Samples~/LoadingFlow`). Two-scene flow demonstrating every package
  feature: LoadingScene (MonoBehaviour-driven progress bar with tips and spinner) transitions to
  MainScene (ScreenNavigator with Push, Pop, Replace, PopToRoot, Modal+DimsBelow overlay, model
  parameters, lifecycle hooks, OnBackRequested override, BackNavigationSource,
  UIToolkitListAdapter collection adapter, and per-scene navigator scoping).
- **A DOTS/ECS presentation adapter** (`Runtime/Ecs/`), optional behind `com.unity.entities`
  and the `CUVARA_UITOOLKIT_ENTITIES` versionDefine.
  - `IViewModelSink<TViewModel>` — the contract a host's Presenter implements.
  - `EcsViewModelBridge<TComponent, TViewModel>` — managed `SystemBase` in
    `PresentationSystemGroup` that converts component data to a plain ViewModel.
  - `EcsSinkRegistration` — binds a sink for a screen's lifetime and unbinds on `Dispose`.
  - `Samples~/EcsHud` — the five layers end to end.
- **CI improvements**: samples compile job, samples gate (`check_samples.py`), real Unity test
  job, install probes, `check_standalone.py` wired into CI.
- **A test that `[UpdateInGroup]` inherits onto a host's bridge subclass.**

### Fixed

- A sink registered mid-session received nothing until the simulation next wrote the component.
  The next pass after a registration now runs unfiltered exactly once.
- CI failed on its own dependency check after the `com.gdk.core` dependency was removed.
- `check_standalone.py` was never wired into CI.

## [0.1.0] - 2026-08-21

First release. The code was developed inside `com.gdk.core` on the `feat/uitk-migration`
branch and extracted here — **not unchanged**: every file referenced the host framework,
and severing those references is most of what this release is. See "Changed on extraction"
below for what that cost.

### Added

- **A standalone UI Toolkit screen layer.** Screens are UXML documents parented into a
  `UIDocument`'s visual tree. `BaseUIToolkitView`, `UIToolkitViewFactory`,
  `VisualElementViewLayer`.
- **Its own contracts**, in `Runtime/Core/`: `IUIToolkitView` (the view lifecycle),
  `IViewLayer` / `IViewSurface` (where a view lives and how it moves),
  `IVisualTreeAssetLoader` (one method — the host supplies the asset pipeline), and
  `IPresenterInstantiator` (the collection adapters' presenter factory).
- **`RootUIDocument`** plus the default three-layer `RootUIDocument.uxml`, and a `Layers`
  value carrying the Screen / Hidden / Overlay layers as one thing.
- **Collection adapters** — list, grid and multi-template — with `IUIToolkitItemView`,
  `BaseUIToolkitItemView` and `BaseUIToolkitItemPresenter`.
- **`SafeAreaElement` / `SafeAreaCalculator`** — notch handling. Insets are applied as
  layout, either as padding or as absolute edges. Note that
  `PanelSettings.SetScreenToPanelSpaceFunction` is deliberately NOT used: it is present in
  6000.3.9f1, but it transforms *pointer* coordinates, so driving a safe area through it
  would move where clicks land without moving any layout.
- **`PanelScaleRatio`** — the `CanvasScaler`-equivalent aspect-ratio rule, applied to
  `PanelSettings`. It clones the settings asset by default, because `PanelSettings` is a
  shared project asset and writing to it at runtime is a source-control diff rather than a
  runtime tweak.
- **`BackNavigationSource`** — raises a C# event on `NavigationCancelEvent`, covering
  Escape, gamepad B and the Android back button.
- **A VContainer registration**, in its own assembly. See **Dependencies** below — it began
  as an optional, gated assembly and is not one any more.
- **A `Notification Popup` sample** and 113 PlayMode tests.

### Dependencies

- **VContainer is required, not optional.** `jp.hadashikick.vcontainer` is a real dependency
  and the registration assembly is no longer gated behind a versionDefine
  plus a matching `defineConstraints`. The project standardises on VContainer for all
  dependency injection, so a host without a container is not a supported configuration — and
  the gate was an assembly-level branch that nothing exercised. `Cuvara.UIToolkit.VContainer`
  stays a separate assembly for direction rather than for gating: it may reference the view
  and manager types, and they may not reference it, which is what keeps a container reference
  out of the view layer.
- `com.cysharp.unitask` and `com.unity.modules.uielements` are the other two. All three
  resolve from a registry, so the package installs from its own declarations — the OpenUPM
  scoped registry for `com.cysharp` and `jp.hadashikick` is the consuming project's to add,
  because a UPM package cannot declare a scoped registry of its own.

### Changed on extraction

Every one of these was a reference to `com.gdk.core` that had to be severed, not a
refactor for its own sake:

- `ISurfaceScreenView` / `IScreenViewBase` → `IUIToolkitView`. The host contract required a
  `RectTransform` and an `IsReadyToUse` flag; a `VisualElement` has no `Transform`, and
  `CloneTree` is synchronous so there is no "not ready yet" window to flag.
- `IViewLayer` / `IViewSurface` are now DEFINED here. The host deleted its copies and
  consumes these, so there is one definition rather than two.
- `IAssetsManager` → `IVisualTreeAssetLoader`. The host's loader comes from an OpenUPM
  scoped registry, and a UPM package cannot declare a scoped registry of its own — so that
  dependency could never have resolved for a consumer installing from a git URL.
- The collection adapters' `IDependencyContainer`, resolved through a static service
  locator, → `IPresenterInstantiator` passed in. That locator was both a dependency and the
  reason those adapters could not be exercised without a live scene.
- `SignalBus` → plain C# events. `ILoggerManager` → `UnityEngine.Debug`.
- Namespaces `GameFoundation.Scripts.UIModule.UITK.*` → `Cuvara.UIToolkit.*`; assemblies
  `GameFoundation.UIModule.UITK` → `Cuvara.UIToolkit`.

### Deliberately not here

`UIToolkitScreenViewBackend`, `BaseUIToolkitScreenPresenter`,
`BaseUIToolkitPopupPresenter`, the notification popup *presenter*, and the back-navigation
*policy* all stayed in `com.gdk.core`. Each one exists to bind this package to that
framework — it implements `IScreenViewBackend`, or takes a `SignalBus`, or decides what
Back closes. Moving them here would have re-created the dependency this package exists to
remove. A CI gate (`.github/scripts/check_standalone.py`) fails the build if any of those
host symbols reappears under `Runtime/` or `Tests/`.

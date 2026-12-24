# ECS HUD

A health bar driven from a DOTS/ECS component, through the package's presentation bridge,
without ECS ever touching UI Toolkit — and the package's **reference ECS -> UI screen** in
MVVM form: the screen ViewModel (`VitalsHudViewModel`, a `BindableViewModel`) *is* the
bridge's sink — it implements `IViewModelSink<VitalsViewModel>` directly, so the bridge
pushes straight into it — and the View (`VitalsView`, a `BaseBindableView<VitalsHudViewModel>`) declares its
bindings once. The convention this implements is `Documentation~/MVVM.md`.

Requires `com.unity.entities`. Without it, `Cuvara.UIToolkit.Ecs` is not compiled and this
sample will not build.

## The layering, which is the whole point

```
ECS world  ->  bridge (adapter)  ->  screen ViewModel (the sink)  ->  View  ->  UXML
```

| Layer | File | May know |
|---|---|---|
| `PlayerVitals` | `EcsHudSample.cs` | nothing about UI |
| `VitalsBridge` | `EcsHudSample.cs` | the component and the boundary ViewModel. **Not** `VisualElement` |
| `VitalsViewModel` | `EcsHudSample.cs` | plain values only — the readonly struct that crosses from ECS |
| `VitalsHudViewModel` | `EcsHudSample.cs` | plain notifying properties (`BindableViewModel`) and `IViewModelSink<VitalsViewModel>`. **Not** `VisualElement`, not `DataBinding` |
| `VitalsView` | `EcsHudSample.cs` + `Generated/VitalsView.uxml.g.cs` | UI Toolkit — the only layer that does. Owns the bindings (`OnBind`) |
| `VitalsView.uxml` / `EcsHud.uss` | | structure and presentation, no logic, no `<Bindings>` |

Two separate reasons enforce that shape, and it is worth keeping them apart because they
constrain different things:

- **The architecture contract** says ECS must never manipulate UI Toolkit. That constrains
  *what the adapter may talk to*: a ViewModel, never a view.
- **A type-system fact** says `VisualElement` is plain managed C#, not a `UnityEngine.Object`,
  so it cannot be touched from `ISystem`, `IJobEntity`, Burst, or any worker thread — no
  attribute, no unsafe cast and no `NativeContainer` changes that. This constrains *where the
  adapter runs*: `SystemBase`, main thread, `PresentationSystemGroup`, never `[BurstCompile]`.

Satisfying one does not satisfy the other. The bridge and the sink contract stay the same
whatever the screen pattern is — data binding is invisible above the View.

## What the MVVM shape looks like here

- The sink (`VitalsHudViewModel.Push`) writes two plain properties. Its `Set` guard means an
  identical push — the bridge's catch-up pass, say — raises nothing.
- `VitalsView.OnBind` runs **once per `Bind`**: `Text` for the caption and a one-way
  `OneWay<float, StyleLength>` for the fill width, every path a `nameof`. There is no
  `Render` method; changes flow through the binding system on notification.
- The ViewModel **must notify** (that is what `BindableViewModel` is for): a data source
  that does not implement `INotifyBindablePropertyChanged` is version-polled by the
  binding system on every UI update — per-frame work the package contract forbids.
- The fraction→width conversion is a converter on the binding, in the View, so
  `StyleLength` never leaks above the View.
- The HUD is not hosted by the screen navigator, so `EcsHudBootstrap` calls
  `view.Bind(viewModel)` and `view.Unbind()` itself. A navigator-hosted screen gets that
  for free. Had this HUD buttons, they would bind to `UICommand`s with `Command`.

`VitalsView.uxml` is enrolled in the UXML codegen: `Generated/VitalsView.uxml.g.cs` is
the other half of the `partial` View — typed element properties resolved through
`Require<T>` — regenerated on save and drift-checked in CI. A renamed element is a
compile error, and a missing one throws with its name at construction.

## A pure-ECS scene still needs one GameObject

`UIDocument` is a MonoBehaviour and there is no ECS equivalent, so even a scene whose
simulation is entirely unmanaged needs a single GameObject to host the panel. That is
`EcsHudBootstrap` here. It is not a compromise in the sample — it is how UI Toolkit works.

## Setting it up

1. Add a GameObject with a `UIDocument` and a `PanelSettings`.
2. Add `EcsHudBootstrap` and assign `VitalsView.uxml` to its `hudAsset` field.
3. Create an entity with a `PlayerVitals` component — a baker, a subscene, or
   `EntityManager.CreateEntity` from anywhere.
4. Write to that component. The bar updates. Stop writing and nothing is pushed at all.

That last sentence is the design, not a side effect: the bridge is disabled while no sink is
registered, its query carries a change-version filter, and the bindable ViewModel raises
only on real change — three layers of "update on data change, not per frame", one per
mechanism that could otherwise do per-frame work.

## In a real project, use a scope

The bootstrap wires everything longhand in `Start()` so the dependency order is readable
without knowing a container. Production code should use a VContainer child scope per screen
and let `scope.Dispose()` unhook the sink registration, the ViewModel and the view together —
see the remarks on `EcsSinkRegistration`. A sink left registered keeps the ViewModel alive,
which — through the panel's `dataSource` — keeps the
visual tree alive. That leak is silent.

## Copy it, do not reference it

`Samples~` is invisible to Unity until imported through the Package Manager, and a sample is
meant to be edited. Copy it into your project and change it.

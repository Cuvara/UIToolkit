# MVVM

Since 0.12 the package's screen pattern is **Model–View–ViewModel** on Unity 6 runtime data
binding. A screen is two classes:

- a **ViewModel** — plain C#: state as notifying properties, actions as commands, navigation
  through the navigator. It never sees its View.
- a **View** — the only layer that knows UI Toolkit: it queries its elements and declares
  bindings to the ViewModel. It has no interface to implement and raises no events.

The MVP presenter bases (`BaseUIToolkitScreenPresenter`, `BaseUIToolkitPopupPresenter`) are
deprecated in 0.12 and removed in 0.13. Moving an existing screen:
[MIGRATION-0.12.md](MIGRATION-0.12.md).

## Layers

```
Services / ECS bridge  ->  ViewModel  ->  (data binding)  ->  View  ->  UI Toolkit
                              ^                                 |
                              +------ commands / TwoWay inputs -+
```

| Layer | Type | May know | Must not know |
|---|---|---|---|
| Screen ViewModel | `BaseScreenViewModel[<TModel>]`, `BasePopupViewModel[<TModel>]` | services, `Nav`, its model, commands, row ViewModels | any `VisualElement`, `DataBinding`, `StyleLength`, the View |
| Row ViewModel | `BindableViewModel` | its row data | the list control, the parent View |
| Command | `UICommand[<T>]`, `AsyncUICommand[<T>]` | an action and a `CanExecute` predicate | buttons |
| View | `BaseBindableView<TViewModel>` | its UXML elements, `ViewBindings`, converters | services, navigation decisions |
| Row view | `BaseBindableItemView<TItem>` | its row elements | the list's data source |

The navigator drives a ViewModel exactly as it drove a presenter — it implements the same
`IUIToolkitScreenPresenter` contract — so `RegisterScreen<TViewModel, TView>`,
`PushAsync<TViewModel>()`, `PushAsync<TViewModel, TModel>(model)`, Back, modal options,
suspend/resume, retention and the ECS auto-sink binder are unchanged.

## A screen

```csharp
public sealed class ShopViewModel : BaseScreenViewModel<string>    // model: the vendor id
{
    private readonly IShopService shop;
    private string error = string.Empty;

    public ShopViewModel(IShopService shop)
    {
        this.shop  = shop;
        this.Buy   = this.AsyncCommand<string>((id, ct) => this.shop.BuyAsync(this.Model, id, ct));
        this.Close = new UICommand(() => this.Nav.PopAsync().Forget());
    }

    public BindableList<ShopRowViewModel> Offers { get; } = new();

    public AsyncUICommand<string> Buy { get; }

    public UICommand Close { get; }

    [CreateProperty]
    public string Error
    {
        get => this.error;
        private set
        {
            if (this.Set(ref this.error, value)) this.NotifyAlso(nameof(this.HasError));
        }
    }

    [CreateProperty]
    public bool HasError => this.error.Length > 0;

    protected override async UniTask OnInitializeAsync(string vendorId, ScreenSubscriptions subs, CancellationToken ct)
    {
        this.shop.Changed += this.Refresh;
        subs.AddAction(() => this.shop.Changed -= this.Refresh);

        var offers = await this.shop.ListAsync(vendorId, ct);
        this.Offers.ReplaceAll(offers.Select(o => new ShopRowViewModel(o)));
    }

    private void Refresh() => this.Error = this.shop.LastError ?? string.Empty;
}

public sealed partial class ShopView : BaseBindableView<ShopViewModel>
{
    public const string AssetKey = "ui/shop";

    public ShopView(VisualTreeAsset asset) : base(asset)
    {
        this.StretchToParent();
        this.AssignQueries(this.Root);              // generated typed queries (UXML-CODEGEN.md)
    }

    protected override void OnBind(ShopViewModel vm, ViewBindings b)
    {
        b.Text(this.ErrorLabel, nameof(ShopViewModel.Error));
        b.Visible(this.ErrorLabel, nameof(ShopViewModel.HasError));
        b.Command(this.CloseButton, vm.Close);
        b.List(this.OfferList, vm.Offers, () => new ShopRowView(vm));
    }
}

// Composition:
builder.RegisterScreen<ShopViewModel, ShopView>(ShopView.AssetKey);
// Opening it:
await nav.PushAsync<ShopViewModel, string>(vendorId);
```

### Lifecycle

| Step | ViewModel | View |
|---|---|---|
| construct | constructor: create commands and `BindableList`s here | constructor: query elements |
| model | `Model` set (model-taking screens) | — |
| bind | `Lifetime` becomes the screen's token | `OnBind(vm, b)` — `Root.dataSource = vm` |
| initialize | `OnInitializeAsync(...)` — load data, subscribe to services in `subs` | bindings already live: values appear as they load |
| open | `OnActivate()` | intro transition |
| covered / uncovered | `OnSuspend()` / `OnResume()` | hidden / shown, still bound |
| Back | `OnBackRequested()` — return true to consume | — |
| close | `Lifetime` cancelled, `subs` released | unbound (`ViewBindings` released), destroyed |
| close, `ScreenOptions.Retain` | `Lifetime` cancelled; `subs` kept until the next push | hidden, still bound; on reopen unbound, then `OnBind` and `OnInitializeAsync` run again |

The View binds **before** `OnInitializeAsync`, so anything the View binds to must exist when
the ViewModel is constructed: expose commands and lists as get-only properties assigned in
the constructor. `BindableList` content is swapped with `ReplaceAll`, never by replacing the
instance.

If `OnInitializeAsync` throws, the half-built screen is disposed and never reaches the stack —
the same guarantee as before.

## Binding rules

| Concern | Mechanism | Mode |
|---|---|---|
| Values that change during the screen's life | `b.Text`, `b.Visible`, `b.Enabled`, `b.OneWay`, `b.OneWay<TSrc,TDst>` (converter), `b.ClassToggle` | ViewModel → View (`ToTarget`) |
| Input values (TextField, Toggle, Slider, IntegerField, DropdownField, EnumField…) | `b.Value(field, path)` | **TwoWay — inputs only** |
| Actions (buy, send, close, retry) | `UICommand` / `AsyncUICommand` + `b.Command(button, cmd)` | the button is enabled exactly while `CanExecute` |
| Row buttons | `b.Clicked(button, () => parent.Cmd.Execute(this.Item))` in a `BaseBindableItemView` | — |
| Lists | `BindableList<TRowVm>` + `b.List(listView, list, factory)` | refreshed on every list change |
| Navigation | `Nav.PushAsync/PopAsync` from a command in the ViewModel | never a side effect of a binding |
| Animation, focus, scroll-to | `b.Observe(source, path, apply)` or USS transitions in the View | presentation only |
| Other input events (Enter to submit, pointer gestures) | `b.On<TEvent>(element, e => vm.Cmd.Execute())` | forward to a command |
| Element-bound resources (theme attachment, motion handle) | `b.Add(theme.AttachScreen(this.Root))` | released when the view unbinds |

### The rules that are not negotiable

1. **Every bound source notifies, and only on real change.** Derive from `BindableViewModel`
   and route every mutable property through `Set`. A source that does not implement
   `INotifyBindablePropertyChanged` is version-polled by the binding system on every UI update
   — per-frame work the package's contract ("update on data change, not per frame") forbids.
   A source that notifies on every write wastes the same work by invitation. `UICommand`
   caches `CanExecute` for the same reason: call `RaiseCanExecuteChanged()` from the setter of
   whatever the predicate reads.
2. **`[CreateProperty]` on every bound property** so the binding system uses a generated
   property bag instead of reflection (also the IL2CPP-safe path). A TwoWay target needs a
   public setter.
3. **`nameof` for every path**: `b.Text(label, nameof(ShopViewModel.Error))`. UXML
   `<Bindings>` blocks with string `data-source-path` attributes are discouraged for the
   reason this package built `Require<T>` and the UXML codegen: a renamed property leaves a
   string binding pointing at nothing, and the binding system shows stale data instead of
   throwing.
4. **TwoWay only through `b.Value`**, which accepts nothing but a `BaseField<T>`. Behaviour
   never flows back through a binding: a click is a command. React to an edited value in the
   ViewModel property's setter (`Set(ref f, v, onChanged)`).
5. **No UI Toolkit element type above the View.** Converters (`StyleLength`, `DisplayStyle`)
   live in `OnBind`. The ViewModel touches only `INotifyBindablePropertyChanged` and its event
   args, both plain types, so it stays testable with NUnit alone.
6. **Main thread only.** ViewModels are not thread-safe, deliberately — everything that reads
   their notifications touches a `VisualElement`.

## Lists

```csharp
public sealed class ShopRowViewModel : BindableViewModel
{
    // [CreateProperty] Name, Price, CanAfford ...
}

public sealed class ShopRowView : BaseBindableItemView<ShopRowViewModel>
{
    private readonly ShopViewModel parent;
    private readonly Label name;
    private readonly Button buy;

    public ShopRowView(ShopViewModel parent, VisualTreeAsset rowAsset) : base(rowAsset)
    {
        this.parent = parent;
        this.name = this.Root.Require<Label>("name");
        this.buy  = this.Root.Require<Button>("buy");
    }

    protected override void OnBind(ViewBindings b)
    {
        b.Text(this.name, nameof(ShopRowViewModel.Name));           // relative to the row
        b.Enabled(this.buy, nameof(ShopRowViewModel.CanAfford));
        b.Clicked(this.buy, () => this.parent.Buy.Execute(this.Item.Id));
    }
}
```

**Where the row template comes from.** The view factory hands a screen view only its own
UXML, so a row template has to reach the row view another way. Preferred: set
`item-template` on the `ListView` in the screen UXML and clone it in the factory —
`b.List(this.OfferList, vm.Offers, () => new ShopRowView(vm, this.OfferList.itemTemplate))`.
A game that loads through Addressables or `Resources` may load the row asset in the view
instead; never pass assets through the ViewModel.

A row view is built once per **visible slot**; recycling only moves its data source to
another row ViewModel, so nothing is registered per scroll.

**Grids and heterogeneous rows (0.12.1).** `b.Grid` and `b.MultiTemplateList` take the same
`BaseBindableItemView<TItem>` row views as `b.List`:

```csharp
protected override void OnBind(ViewBindings b)
{
    var vm = this.ViewModel;

    // A grid: `cellsPerRow` cells per ListView row, one ItemView per visible cell slot.
    b.Grid(this.InventoryList, vm.Items, cellsPerRow: 4, () => new ItemCellView(vm, this.cellAsset));

    // Different row views per kind of item: templateOf names the kind, the dictionary builds it.
    b.MultiTemplateList(
        this.FeedList,
        vm.Entries,
        entry => entry.Kind,                       // e.g. "header", "message"
        new Dictionary<string, Func<FeedRowView>>
        {
            ["header"]  = () => new FeedRowView(this.headerAsset),
            ["message"] = () => new FeedRowView(this.messageAsset),
        });
}
```

Both follow the `b.List` rules: the factory runs once per slot (not per item), rows are
rebound as the control recycles, and **every row view, pooled ones included, is disposed when
the bindings are released**. For a multi-template list all kinds share one row ViewModel base
type (`TItem`) and one view type (`TItemView : BaseBindableItemView<TItem>`). The adapters
behind them are `UIToolkitGridAdapter<TItem, TItemView>` and
`UIToolkitMultiTemplateListAdapter<TItem, TItemView>`; the presenter-based, non-generic-view
adapters of the same names are `[Obsolete]` and are removed in 0.13.

## Views outside the navigator

A HUD panel or a hand-placed widget is a `BaseBindableView<TViewModel>` too. Its host calls
`view.Bind(viewModel)` and `view.Unbind()` (destroying the view also unbinds it).

## ECS

Nothing in `Runtime/Ecs/` changed. A ViewModel implements `IViewModelSink<TBoundary>` and
writes its properties in `Push`; the `Set` guard turns an identical push into no binding work.
`EcsAutoSinkBinder` attaches the sinks of an activated screen ViewModel exactly as it did for a
presenter. The ECS rule holds: ECS code never touches a `VisualElement`, and the bridge →
sink → ViewModel path involves no UI type. Reference: `Samples~/EcsHud`.

## Testing

| Layer | How | Needs |
|---|---|---|
| ViewModel (properties, commands, `CanExecute`, list content) | plain NUnit: construct with fakes, execute commands, assert properties | nothing — no panel, no element |
| ViewModel lifecycle (`OnInitializeAsync`, `Nav`, `Lifetime`) | push through a `ScreenNavigator` built with `Cuvara.UIToolkit.TestSupport` fakes — `Tests/Runtime/Flow/ScreenViewModelTests.cs` | Editor (loads a UXML) |
| Wiring (does a `Set` reach the element, does a field write back, does a click run the command) | `[UnityTest]` on a live `UIDocument` — `Tests/Runtime/ViewModel/ViewBindingsTests.cs` | a PlayMode panel: bindings apply only inside a panel's update loop |
| Leaks | `view.Bindings.LiveCount` and `ScreenSubscriptions.LiveCount` are zero after unbind / close | nothing |
| A host or navigator that binds views (without a UXML) | `FakeBindableView<TViewModel>` (`Cuvara.UIToolkit.TestSupport`): an `IBindableView` that records `BindTo` / `Unbind` (`Calls`, `BindCount`, `UnbindCount`, `BoundViewModel`, `IsBound`); give it an empty `VisualTreeAsset`, and in a `ScreenNavigator` use `VisualElementViewLayer` layers (its surface is a VisualElement) | Editor (an empty `VisualTreeAsset`) |
| Release check | `ViewBindingsAssertions.AssertReleased(view.Bindings)` throws unless the bindings are disposed and `LiveCount == 0` | nothing |

## Generating a screen

**Assets > Cuvara > Create Screen** writes a ViewModel + bound View (+ UXML, USS and a test
skeleton) for a screen, a popup or a list row, for a new UXML or an existing imported one.

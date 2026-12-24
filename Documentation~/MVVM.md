# MVVM

Since 0.12 the package's screen pattern is **Model–View–ViewModel** on Unity 6 runtime data
binding. A screen is two classes:

- a **ViewModel** — plain C#: state as notifying properties, actions as commands, navigation
  through the navigator. It never sees its View.
- a **View** — the only layer that knows UI Toolkit: it queries its elements and declares
  bindings to the ViewModel. It has no interface to implement and raises no events.

MVVM is the package's only screen pattern. Upgrading from 0.12: [MIGRATION-0.13.md](MIGRATION-0.13.md).
Moving a screen written before 0.12: [MIGRATION-0.12.md](MIGRATION-0.12.md).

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

Every screen ViewModel implements `IUIToolkitScreen[<TModel>]`, the contract the navigator
drives (`IScreenNavigator.Top`, `ScreenActivated` and `ScreenDeactivated` are typed by it).
The navigator, `RegisterScreen<TViewModel, TView>`, `PushAsync<TViewModel>()`,
`PushAsync<TViewModel, TModel>(model)`, Back, modal options, suspend/resume, retention and the
ECS auto-sink binder all work on it.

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

If `OnInitializeAsync` throws, the half-built screen is disposed and never reaches the stack.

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
`UIToolkitMultiTemplateListAdapter<TItem, TItemView>`.

## Views outside the navigator

A HUD panel or a hand-placed widget is a `BaseBindableView<TViewModel>` too. Its host calls
`view.Bind(viewModel)` and `view.Unbind()` (destroying the view also unbinds it).

## ECS

`Runtime/Ecs/` has no UI Toolkit type. A ViewModel implements `IViewModelSink<TBoundary>` and
writes its properties in `Push`; the `Set` guard turns an identical push into no binding work.
`EcsAutoSinkBinder` attaches the sinks of every activated screen ViewModel. The ECS rule
holds: ECS code never touches a `VisualElement`, and the bridge → sink → ViewModel path
involves no UI type. Reference: `Samples~/EcsHud`.

## Testing

| Layer | How | Needs |
|---|---|---|
| ViewModel (properties, commands, `CanExecute`, list content) | plain NUnit: construct with fakes, execute commands, assert properties | nothing — no panel, no element |
| ViewModel lifecycle (`OnInitializeAsync`, `Nav`, `Lifetime`) | push through a `ScreenNavigator` built with `Cuvara.UIToolkit.TestSupport` fakes — `Tests/Runtime/Flow/ScreenViewModelTests.cs` | Editor (loads a UXML) |
| Wiring (does a `Set` reach the element, does a field write back, does a click run the command) | `[UnityTest]` on a live `UIDocument` — `Tests/Runtime/ViewModel/ViewBindingsTests.cs` | a PlayMode panel: bindings apply only inside a panel's update loop |
| Leaks | `view.Bindings.LiveCount` and `ScreenSubscriptions.LiveCount` are zero after unbind / close | nothing |
| A host or navigator that binds views (without a UXML) | `FakeBindableView<TViewModel>` (`Cuvara.UIToolkit.TestSupport`): an `IBindableView` that records `BindTo` / `Unbind` (`Calls`, `BindCount`, `UnbindCount`, `BoundViewModel`, `IsBound`); give it an empty `VisualTreeAsset`, and in a `ScreenNavigator` use `VisualElementViewLayer` layers (its surface is a VisualElement) | Editor (an empty `VisualTreeAsset`) |
| Release check | `ViewBindingsAssertions.AssertReleased(view.Bindings)` throws unless the bindings are disposed and `LiveCount == 0` | nothing |

## Source generator

An opt-in Roslyn source generator writes the repetitive part of a ViewModel: the notifying
property around a field and the command property around a method. Nothing changes for a
hand-written ViewModel. A class that uses neither attribute gets no generated code, and every
type and sample in this page keeps working as written.

Two attributes drive it (`Cuvara.UIToolkit.ViewModel`):

- `[ObservableProperty]` on a field: the generator adds a public `[CreateProperty]` property whose
  setter goes through `Set` and raises only when the value changed.
- `[UICommand]` on a method: the generator adds a get-only `UICommand`, `UICommand<T>`,
  `AsyncUICommand` or `AsyncUICommand<T>` property, created on first get.

The class must be `partial` and derive from `BindableViewModel` (every ViewModel base in this
package does).

### Before and after

By hand:

```csharp
public sealed class WalletViewModel : BaseScreenViewModel
{
    private readonly IWalletService wallet;
    private int gold;
    private UICommand closeCommand;
    private AsyncUICommand<string> buyCommand;

    public WalletViewModel(IWalletService wallet) => this.wallet = wallet;

    [CreateProperty]
    public int Gold
    {
        get => this.gold;
        set
        {
            if (this.Set(ref this.gold, value)) this.NotifyAlso(nameof(this.GoldCaption));
        }
    }

    [CreateProperty]
    public string GoldCaption => $"{this.gold} gold";

    public UICommand Close => this.closeCommand ??= new UICommand(() => this.Nav.PopAsync().Forget());

    public AsyncUICommand<string> Buy => this.buyCommand ??= this.AsyncCommand<string>(
        (itemId, ct) => this.wallet.BuyAsync(itemId, ct), () => this.gold > 0);
}
```

With the attributes:

```csharp
public sealed partial class WalletViewModel : BaseScreenViewModel
{
    private readonly IWalletService wallet;

    [ObservableProperty(nameof(GoldCaption))]
    private int gold;

    public WalletViewModel(IWalletService wallet) => this.wallet = wallet;

    [CreateProperty]
    public string GoldCaption => $"{this.gold} gold";

    [UICommand]
    private void Close() => this.Nav.PopAsync().Forget();

    [UICommand(CanExecute = nameof(HasGold))]
    private UniTask BuyAsync(string itemId, CancellationToken ct) => this.wallet.BuyAsync(itemId, ct);

    private bool HasGold => this.gold > 0;
}
```

The generator adds `Gold`, `CloseCommand` and `BuyCommand` to the partial class. The View binds
`nameof(WalletViewModel.Gold)` and `vm.CloseCommand` as it did before.

### `[ObservableProperty]`

Put it on a private instance field. The property name comes from the field name: a leading `_` or
`m_` is removed, then the first letter is upper-cased. `gold`, `_gold` and `m_gold` all give `Gold`.

| Argument or member | Meaning |
|---|---|
| `[ObservableProperty("A", "B")]` | After the value changed, also raise `A` and `B` (computed properties), in that order. Use `nameof`. An unknown name is a warning (`CUVUI007`), and the code is still generated. |
| `partial void On<Name>Changed(T value)` | Generated declaration with no body. Implement it in your part of the class to react to a change. It runs after the notifications, once per change, and not when the value is equal. Left unimplemented, the call is removed by the compiler. |

The setter is the one you would write: `if (this.Set(ref field, value, "Name")) { Notify(...); On<Name>Changed(value); }`.
`Set` compares with `EqualityComparer<T>.Default`, so an equal write raises nothing.

### `[UICommand]`

Put it on an instance method. The command property is named after the method with a trailing
`Async` removed and `Command` added: `Save` and `SaveAsync` both give `SaveCommand`. The backing
field is the same name in camel case (`saveCommand`).

| Method signature | Generated type |
|---|---|
| `void M()` | `UICommand` |
| `void M(T arg)` | `UICommand<T>` |
| `UniTask M()` or `UniTask M(CancellationToken ct)` | `AsyncUICommand` |
| `UniTask M(T arg)` or `UniTask M(T arg, CancellationToken ct)` | `AsyncUICommand<T>` |

The return type is the non-generic `Cysharp.Threading.Tasks.UniTask`. A method without a
`CancellationToken` parameter is wrapped, and the token is dropped.

| Option | Effect |
|---|---|
| `CanExecute = nameof(X)` | `X` is a `bool` property, a `bool` field or a parameterless `bool` method of the class. The command reads it for `CanExecute`. Not set: the command can always execute. |
| `Lifetime` | When the class has an instance property named `Lifetime` of type `CancellationToken` (a `BaseScreenViewModel` has one), an async command gets it as its lifetime token. No such property: no lifetime token. |

The command is created on first get and is the same instance afterwards. The generated command
property has no setter.

`CanExecute` reads state; it does not subscribe to it. When the state changes, call
`RaiseCanExecuteChanged()` on the command, as for a hand-written command.

### Diagnostics

A misuse is an error from the generator, with a line in the source. It never produces broken
code: the generator leaves out the member (or the whole class for 001 and 002) and says why. The
category is `Cuvara.UIToolkit.SourceGenerator`.

| Id | Severity | Meaning | Fix |
|---|---|---|---|
| `CUVUI001` | Error | The class, or a type that contains it, is not `partial`. Nothing is generated for the class. | Add `partial` to the class and to each containing type. |
| `CUVUI002` | Error | The class does not derive from `BindableViewModel`. Nothing is generated for the class. | Derive from `BindableViewModel` or one of the screen ViewModel bases. |
| `CUVUI003` | Error | A generated member (property, command property, backing field or hook) has the name of an existing or inherited member, or of another generated member. | Rename the field or the method, or remove the hand-written member. An implemented `On<Name>Changed` is allowed. |
| `CUVUI004` | Error | The `[ObservableProperty]` field is `const`, `static` or `readonly`, its name gives no valid property name (`_`, `m_`, `_1st`), or its type is less accessible than the generated public property (for example a private nested type in a public class). Nothing is generated for the field. | Use a plain instance field with a name that gives an identifier and a type at least as accessible as the class. |
| `CUVUI005` | Error | The `[UICommand]` target is not an ordinary method of the class (a local function, a property or event accessor, an operator, a finalizer or an explicit interface implementation), or the method is `static` or generic, has a `ref`, `out` or `in` parameter, a ref-like or pointer parameter, a parameter type less accessible than the generated public command property, too many parameters, a second parameter that is not a `CancellationToken`, or a return type other than `void` or `UniTask`. | Use one of the signatures in the table above on a method of the class. |
| `CUVUI006` | Error | The `CanExecute` name is not a `bool` property, `bool` field or parameterless `bool` method of the class. | Name a member of that kind. It must be an instance member. |
| `CUVUI007` | Warning | An `AlsoNotify` name is not a property of the class. The property is still generated. | Fix the name. Use `nameof`. |

To silence `CUVUI007`, use `-nowarn` or an `.editorconfig` severity entry: a `#pragma warning disable`
in the source does not reach it.

### Where the generator lives

The built analyzer is `Runtime/Analyzers/Cuvara.UIToolkit.SourceGenerator.dll`. Its `.meta` carries
the `RoslynAnalyzer` label and enables no platform. It sits inside the folder of the
`Cuvara.UIToolkit` assembly definition, so Unity runs it for that assembly and for every assembly
that references it, and for no other. You add no reference and no setting. A consumer
assembly that references `Cuvara.UIToolkit` can use the attributes at once.

The source is in `Tools~/SourceGenerator/`. Unity ignores folders that end in `~`, so Unity never
compiles it. It has its own `dotnet test` project with snapshot tests of the generated code. See
`Tools~/SourceGenerator/README.md` to change the generator and rebuild the DLL.

Rider and Visual Studio read the analyzers that Unity writes into the generated `.csproj` files,
so the generated members show in code completion and in navigation. After you add an attribute,
let Unity regenerate the project files.

### Limits

- **The generated property is always `public` with a public getter and setter.** For a property
  with a private setter, write the property by hand, as in "A screen" above.
- **No partial properties.** Unity compiles C# 9, so the field carries the attribute and the
  generator adds the property. The field and the property are two members.
- **Other source generators do not see the generated members.** Roslyn generators run side by
  side and do not read each other's output. A class that uses `[GeneratePropertyBag]` does not get
  the generated properties in its generated property bag. This package does not use
  `[GeneratePropertyBag]`: a binding finds a `[CreateProperty]` member through the reflection
  property bag of `Unity.Properties`, as it does for a hand-written property.
- **IL2CPP.** The generated code is ordinary C# 9 compiled into the consumer assembly. It uses no
  reflection emit and no runtime code generation, and its `[CreateProperty]` members behave like
  hand-written ones. This was checked by compiling the generated code with Unity's own compiler.
  A device IL2CPP build (Android or WebGL) was not run for this release. Run one before you depend
  on it in a shipped game.
- **A pragma does not silence a diagnostic.** See the note under the table.
- **Fields that are not private** are accepted without a diagnostic. Keep the field private so
  that only the property is public.

## Generating a screen

**Assets > Cuvara > Create Screen** writes a ViewModel + bound View (+ UXML, USS and a test
skeleton) for a screen, a popup or a list row, for a new UXML or an existing imported one.

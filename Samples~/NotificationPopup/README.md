# Notification Popup

The smallest complete screen the package can express, with no host framework involved.

```csharp
var factory = new UIToolkitViewFactory(myLoader);            // your IVisualTreeAssetLoader
var popup   = await factory.CreateAsync<NotificationPopupView>("NotificationPopup");

var viewModel = new NotificationPopupViewModel(
    onConfirmed: Application.Quit,
    onCancelled: () => popup.DestroySelf());
viewModel.SetContent("Are you sure?", "Do you really want to quit?", NotificationType.Option);

popup.Bind(viewModel);                                       // hosted by hand: you bind it
popup.ViewSurface.SetParent(rootUIDocument.Layers.Overlay);
await popup.Open();
```

## What to notice

**It is MVVM, with no presenter.** `NotificationPopupViewModel` is plain C#: texts as
`[CreateProperty]` properties, the two actions as `UICommand`s. `NotificationPopupView`
(`BaseBindableView<NotificationPopupViewModel>`) queries its elements in the constructor and
declares its bindings in `OnBind`. There is no view interface and no C# event on the view.
Whoever creates the ViewModel decides what confirm and cancel do, and the ViewModel can be
driven in a test with no UI. Inside a screen flow the navigator binds the view for you; here
the host calls `Bind` (and `Unbind`, or destroys the view, which unbinds).

**The button row is picked with `display`, not `visibility`.** `bindings.Visible` binds
`style.display`, so the row that is not showing takes no space. A `visibility: hidden` element
still occupies its space, so the panel would keep a gap the exact size of it.

**The view is created invisible.** `BaseUIToolkitView`'s constructor sets opacity to 0, so
`Open()` is what reveals it — otherwise parenting into a visible layer flashes one
un-transitioned frame. `Open()` and `Close()` also move `pickingMode`, so a hidden popup
does not swallow clicks aimed at the screen behind it.

**Files:** `NotificationPopupView.cs` (ViewModel and view), `NotificationPopup.uxml`, `NotificationPopup.uss`.
Copy them into your project and change them; a sample is meant to be edited, not referenced.

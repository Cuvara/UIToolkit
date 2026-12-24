namespace Cuvara.UIToolkit.Samples.LoadingFlow
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using Cuvara.UIToolkit.Collections;
    using Cuvara.UIToolkit.Core;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.Input;
    using Cuvara.UIToolkit.Managers;
    using Cuvara.UIToolkit.View;
    using Cuvara.UIToolkit.ViewModel;
    using Cysharp.Threading.Tasks;
    using Unity.Properties;
    using UnityEngine;
    using UnityEngine.UIElements;

    // -------------------------------------------------------------------------------------
    // Two-scene flow demonstrating every UI Toolkit package feature:
    //   LoadingScene (MonoBehaviour-driven progress) → MainScene (navigator + all features)
    //
    // Features shown: Push, Pop, Replace, PopToRoot, Modal+DimsBelow, Model parameters,
    //   OnActivate/OnDeactivate/OnSuspend/OnResume lifecycle, OnBackRequested override,
    //   BackNavigationSource, ScreenSubscriptions, BindableList + BaseBindableItemView, lifecycle labels.
    //
    // Every screen is a ViewModel (BaseScreenViewModel / BasePopupViewModel) plus a bindable
    // view (BaseBindableView<TViewModel>). The ViewModel never touches its view; the view
    // declares its bindings once in OnBind and the navigator binds/unbinds it automatically.
    // -------------------------------------------------------------------------------------

    #region Asset loader

    public sealed class ResourceAssetLoader : IVisualTreeAssetLoader
    {
        public UniTask<VisualTreeAsset> LoadAsync(string key)
        {
            var asset = Resources.Load<VisualTreeAsset>(key);
            if (asset == null)
                throw new KeyNotFoundException($"No VisualTreeAsset in Resources for key '{key}'.");
            return UniTask.FromResult(asset);
        }
    }

    #endregion

    #region Main screen — 5 buttons, lifecycle label, depth display

    public sealed class MainScreenViewModel : BaseScreenViewModel
    {
        private string lifecycleText = "State: Opening";
        private string depthText = "Depth: -";

        public MainScreenViewModel()
        {
            this.InfoCommand = new UICommand(() => this.Nav.PushAsync<InfoPopupViewModel>().Forget());
            // Model parameter — pass custom message to ConfirmPopup
            this.ConfirmCommand = new UICommand(() =>
                this.Nav.PushAsync<ConfirmPopupViewModel, ConfirmModel>(
                    new ConfirmModel("Delete save data?", "This cannot be undone.")).Forget());
            this.SettingsCommand = new UICommand(() => this.Nav.PushAsync<SettingsPopupViewModel>().Forget());
            this.InventoryCommand = new UICommand(() => this.Nav.PushAsync<InventoryPopupViewModel>().Forget());
            // Replace — swaps this screen for SecondScreen (no stack push)
            this.ReplaceCommand = new UICommand(() => this.Nav.ReplaceAsync<SecondScreenViewModel>().Forget());
        }

        public UICommand InfoCommand { get; }
        public UICommand ConfirmCommand { get; }
        public UICommand SettingsCommand { get; }
        public UICommand InventoryCommand { get; }
        public UICommand ReplaceCommand { get; }

        [CreateProperty]
        public string LifecycleText
        {
            get => this.lifecycleText;
            private set => this.Set(ref this.lifecycleText, value);
        }

        [CreateProperty]
        public string DepthText
        {
            get => this.depthText;
            private set => this.Set(ref this.depthText, value);
        }

        protected override void OnActivate()
        {
            this.LifecycleText = "State: Active";
            this.DepthText = $"Depth: {this.Nav.Depth}";
        }

        protected override void OnSuspend()
        {
            this.LifecycleText = "State: Suspended";
        }

        protected override void OnResume()
        {
            this.LifecycleText = "State: Active (resumed)";
            this.DepthText = $"Depth: {this.Nav.Depth}";
        }
    }

    public sealed class MainScreenView : BaseBindableView<MainScreenViewModel>
    {
        private readonly Button infoButton;
        private readonly Button confirmButton;
        private readonly Button settingsButton;
        private readonly Button inventoryButton;
        private readonly Button replaceButton;
        private readonly Label lifecycleLabel;
        private readonly Label navDepthLabel;

        public MainScreenView(VisualTreeAsset asset) : base(asset)
        {
            this.StretchToParent();
            this.infoButton = this.Root.Q<Button>("btn-info");
            this.confirmButton = this.Root.Q<Button>("btn-confirm");
            this.settingsButton = this.Root.Q<Button>("btn-settings");
            this.inventoryButton = this.Root.Q<Button>("btn-inventory");
            this.replaceButton = this.Root.Q<Button>("btn-replace");
            this.lifecycleLabel = this.Root.Q<Label>("lifecycle-label");
            this.navDepthLabel = this.Root.Q<Label>("nav-depth");
        }

        protected override void OnBind(MainScreenViewModel vm, ViewBindings b)
        {
            b.Command(this.infoButton, vm.InfoCommand);
            b.Command(this.confirmButton, vm.ConfirmCommand);
            b.Command(this.settingsButton, vm.SettingsCommand);
            b.Command(this.inventoryButton, vm.InventoryCommand);
            b.Command(this.replaceButton, vm.ReplaceCommand);
            b.Text(this.lifecycleLabel, nameof(MainScreenViewModel.LifecycleText));
            b.Text(this.navDepthLabel, nameof(MainScreenViewModel.DepthText));
        }
    }

    #endregion

    #region Second screen — reached by Replace or Push, shows PopToRoot + lifecycle

    public sealed class SecondScreenViewModel : BaseScreenViewModel
    {
        private string lifecycleText = "State: Opening";
        private string stateText = "Opening...";
        private string depthText = "Depth: -";

        public SecondScreenViewModel()
        {
            // Push another SecondScreen — builds a deep stack
            this.PushCommand = new UICommand(() => this.Nav.PushAsync<SecondScreenViewModel>().Forget());
            this.ModalCommand = new UICommand(() =>
                this.Nav.PushAsync<ConfirmPopupViewModel, ConfirmModel>(
                    new ConfirmModel("From Second Screen", "Modal pushed from the second screen.")).Forget());
            this.PopCommand = new UICommand(() => this.Nav.PopAsync().Forget());
            // PopToRoot — pops everything down to the first screen
            this.PopToRootCommand = new UICommand(() => this.Nav.PopToRootAsync().Forget());
        }

        public UICommand PushCommand { get; }
        public UICommand ModalCommand { get; }
        public UICommand PopCommand { get; }
        public UICommand PopToRootCommand { get; }

        [CreateProperty]
        public string LifecycleText
        {
            get => this.lifecycleText;
            private set => this.Set(ref this.lifecycleText, value);
        }

        [CreateProperty]
        public string StateText
        {
            get => this.stateText;
            private set => this.Set(ref this.stateText, value);
        }

        [CreateProperty]
        public string DepthText
        {
            get => this.depthText;
            private set => this.Set(ref this.depthText, value);
        }

        // OnBackRequested override — custom per-screen back handling
        protected override bool OnBackRequested()
        {
            Debug.Log("[SecondScreen] OnBackRequested — popping via custom handler");
            this.Nav.PopAsync().Forget();
            return true; // consumed
        }

        protected override void OnActivate()
        {
            this.LifecycleText = "State: Active";
            this.StateText = "OnActivate fired — this screen is on top.";
            this.DepthText = $"Depth: {this.Nav.Depth}";
        }

        protected override void OnDeactivate()
        {
            this.LifecycleText = "State: Deactivated";
            this.StateText = "OnDeactivate — no longer on top.";
        }

        protected override void OnSuspend()
        {
            this.LifecycleText = "State: Suspended";
            this.StateText = "OnSuspend — hidden by a full-screen push.";
        }

        protected override void OnResume()
        {
            this.LifecycleText = "State: Active (resumed)";
            this.StateText = "OnResume — back on top after pop.";
            this.DepthText = $"Depth: {this.Nav.Depth}";
        }
    }

    public sealed class SecondScreenView : BaseBindableView<SecondScreenViewModel>
    {
        private readonly Button pushButton;
        private readonly Button modalButton;
        private readonly Button popButton;
        private readonly Button popToRootButton;
        private readonly Label lifecycleLabel;
        private readonly Label stateLabel;
        private readonly Label navDepthLabel;

        public SecondScreenView(VisualTreeAsset asset) : base(asset)
        {
            this.StretchToParent();
            this.pushButton = this.Root.Q<Button>("btn-push");
            this.modalButton = this.Root.Q<Button>("btn-modal");
            this.popButton = this.Root.Q<Button>("btn-pop");
            this.popToRootButton = this.Root.Q<Button>("btn-pop-to-root");
            this.lifecycleLabel = this.Root.Q<Label>("lifecycle-label");
            this.stateLabel = this.Root.Q<Label>("state-label");
            this.navDepthLabel = this.Root.Q<Label>("nav-depth");
        }

        protected override void OnBind(SecondScreenViewModel vm, ViewBindings b)
        {
            b.Command(this.pushButton, vm.PushCommand);
            b.Command(this.modalButton, vm.ModalCommand);
            b.Command(this.popButton, vm.PopCommand);
            b.Command(this.popToRootButton, vm.PopToRootCommand);
            b.Text(this.lifecycleLabel, nameof(SecondScreenViewModel.LifecycleText));
            b.Text(this.stateLabel, nameof(SecondScreenViewModel.StateText));
            b.Text(this.navDepthLabel, nameof(SecondScreenViewModel.DepthText));
        }
    }

    #endregion

    #region Info popup (modal, dims below)

    public sealed class InfoPopupViewModel : BasePopupViewModel
    {
        public InfoPopupViewModel()
        {
            this.CloseCommand = new UICommand(this.Close);
        }

        public UICommand CloseCommand { get; }
    }

    public sealed class InfoPopupView : BaseBindableView<InfoPopupViewModel>
    {
        private readonly Button closeButton;

        public InfoPopupView(VisualTreeAsset asset) : base(asset)
        {
            this.StretchToParent();
            this.closeButton = this.Root.Q<Button>("btn-close");
        }

        protected override void OnBind(InfoPopupViewModel vm, ViewBindings b)
        {
            b.Command(this.closeButton, vm.CloseCommand);
        }
    }

    #endregion

    #region Confirm popup — with model parameter

    public readonly struct ConfirmModel
    {
        public readonly string Title;
        public readonly string Body;
        public ConfirmModel(string title, string body) { this.Title = title; this.Body = body; }
    }

    // Model-parameterized popup — receives ConfirmModel via PushAsync<T, TModel>(model)
    public sealed class ConfirmPopupViewModel : BasePopupViewModel<ConfirmModel>
    {
        private string title = string.Empty;
        private string body = string.Empty;

        public ConfirmPopupViewModel()
        {
            this.CancelCommand = new UICommand(this.Close);
            this.OkCommand = new UICommand(() =>
            {
                Debug.Log($"[ConfirmPopup] Confirmed: {this.Title}");
                this.Close();
            });
        }

        public UICommand CancelCommand { get; }
        public UICommand OkCommand { get; }

        [CreateProperty]
        public string Title
        {
            get => this.title;
            private set => this.Set(ref this.title, value);
        }

        [CreateProperty]
        public string Body
        {
            get => this.body;
            private set => this.Set(ref this.body, value);
        }

        protected override UniTask OnInitializeAsync(ConfirmModel model, ScreenSubscriptions subs, CancellationToken ct)
        {
            this.Title = model.Title;
            this.Body = model.Body;
            return UniTask.CompletedTask;
        }
    }

    public sealed class ConfirmPopupView : BaseBindableView<ConfirmPopupViewModel>
    {
        private readonly Label titleLabel;
        private readonly Label bodyLabel;
        private readonly Button cancelButton;
        private readonly Button okButton;

        public ConfirmPopupView(VisualTreeAsset asset) : base(asset)
        {
            this.StretchToParent();
            this.titleLabel = this.Root.Q<Label>("popup-title");
            this.bodyLabel = this.Root.Q<Label>("popup-body");
            this.cancelButton = this.Root.Q<Button>("btn-cancel");
            this.okButton = this.Root.Q<Button>("btn-ok");
        }

        protected override void OnBind(ConfirmPopupViewModel vm, ViewBindings b)
        {
            b.Text(this.titleLabel, nameof(ConfirmPopupViewModel.Title));
            b.Text(this.bodyLabel, nameof(ConfirmPopupViewModel.Body));
            b.Command(this.cancelButton, vm.CancelCommand);
            b.Command(this.okButton, vm.OkCommand);
        }
    }

    #endregion

    #region Settings popup

    public sealed class SettingsPopupViewModel : BasePopupViewModel
    {
        // Initial values mirror SettingsPopup.uxml (music 80, sfx 100, fullscreen on).
        private float musicVolume = 80f;
        private float sfxVolume = 100f;
        private bool fullscreen = true;

        public SettingsPopupViewModel()
        {
            this.CloseCommand = new UICommand(this.Close);
        }

        public UICommand CloseCommand { get; }

        // The three settings are input-control values, so the view binds them TwoWay (b.Value).
        [CreateProperty]
        public float MusicVolume
        {
            get => this.musicVolume;
            set => this.Set(ref this.musicVolume, value, () => Debug.Log($"[Settings] Music: {this.musicVolume:F0}%"));
        }

        [CreateProperty]
        public float SfxVolume
        {
            get => this.sfxVolume;
            set => this.Set(ref this.sfxVolume, value, () => Debug.Log($"[Settings] SFX: {this.sfxVolume:F0}%"));
        }

        [CreateProperty]
        public bool Fullscreen
        {
            get => this.fullscreen;
            set => this.Set(ref this.fullscreen, value, () => Debug.Log($"[Settings] Fullscreen: {this.fullscreen}"));
        }
    }

    public sealed class SettingsPopupView : BaseBindableView<SettingsPopupViewModel>
    {
        private readonly Slider musicSlider;
        private readonly Slider sfxSlider;
        private readonly Toggle fullscreenToggle;
        private readonly Button closeButton;

        public SettingsPopupView(VisualTreeAsset asset) : base(asset)
        {
            this.StretchToParent();
            this.musicSlider = this.Root.Q<Slider>("slider-music");
            this.sfxSlider = this.Root.Q<Slider>("slider-sfx");
            this.fullscreenToggle = this.Root.Q<Toggle>("toggle-fullscreen");
            this.closeButton = this.Root.Q<Button>("btn-close");
        }

        protected override void OnBind(SettingsPopupViewModel vm, ViewBindings b)
        {
            b.Value(this.musicSlider, nameof(SettingsPopupViewModel.MusicVolume));
            b.Value(this.sfxSlider, nameof(SettingsPopupViewModel.SfxVolume));
            b.Value(this.fullscreenToggle, nameof(SettingsPopupViewModel.Fullscreen));
            b.Command(this.closeButton, vm.CloseCommand);
        }
    }

    #endregion

    #region Inventory popup — BindableList + BaseBindableItemView demo

    /// <summary>One inventory row. A ViewModel of its own, so the row view binds by path.</summary>
    public sealed class InventoryItem : BindableViewModel
    {
        public InventoryItem(string icon, string name, string desc, int qty)
        {
            this.Icon = icon;
            this.Name = name;
            this.Description = desc;
            this.QuantityText = $"x{qty}";
        }

        [CreateProperty] public string Icon { get; }
        [CreateProperty] public string Name { get; }
        [CreateProperty] public string Description { get; }
        [CreateProperty] public string QuantityText { get; }
    }

    public sealed class InventoryItemView : BaseBindableItemView<InventoryItem>
    {
        private readonly Label iconLabel;
        private readonly Label nameLabel;
        private readonly Label descLabel;
        private readonly Label qtyLabel;

        public InventoryItemView(VisualTreeAsset template) : base(template)
        {
            this.iconLabel = this.Root.Q<Label>("item-icon");
            this.nameLabel = this.Root.Q<Label>("item-name");
            this.descLabel = this.Root.Q<Label>("item-desc");
            this.qtyLabel = this.Root.Q<Label>("item-qty");
        }

        protected override void OnBind(ViewBindings b)
        {
            // Paths are relative to the row (InventoryItem), bound once per recycled slot.
            b.Text(this.iconLabel, nameof(InventoryItem.Icon));
            b.Text(this.nameLabel, nameof(InventoryItem.Name));
            b.Text(this.descLabel, nameof(InventoryItem.Description));
            b.Text(this.qtyLabel, nameof(InventoryItem.QuantityText));
        }
    }

    public sealed class InventoryPopupViewModel : BasePopupViewModel
    {
        public InventoryPopupViewModel()
        {
            this.Items = new BindableList<InventoryItem>();
            this.Items.ReplaceAll(new[]
            {
                new InventoryItem("\U0001F5E1", "Iron Sword", "A sturdy blade for beginners.", 1),
                new InventoryItem("\U0001F6E1", "Wooden Shield", "Blocks minor attacks.", 1),
                new InventoryItem("\U00002764", "Health Potion", "Restores 50 HP.", 5),
                new InventoryItem("\U0001F48E", "Mana Crystal", "Restores 30 MP.", 3),
                new InventoryItem("\U0001F3F9", "Elven Bow", "Long-range precision weapon.", 1),
                new InventoryItem("\U0001F525", "Fire Scroll", "Casts Fireball. Single use.", 2),
                new InventoryItem("\U00002728", "Star Fragment", "Rare crafting material.", 7),
                new InventoryItem("\U0001F48D", "Ring of Haste", "+15% movement speed.", 1),
                new InventoryItem("\U0001F9EA", "Antidote", "Cures poison status.", 4),
                new InventoryItem("\U0001F511", "Dungeon Key", "Opens sealed dungeon doors.", 1),
            });
            this.CloseCommand = new UICommand(this.Close);
        }

        public BindableList<InventoryItem> Items { get; }

        public UICommand CloseCommand { get; }
    }

    public sealed class InventoryPopupView : BaseBindableView<InventoryPopupViewModel>
    {
        private readonly ListView itemList;
        private readonly Button closeButton;

        public InventoryPopupView(VisualTreeAsset asset) : base(asset)
        {
            this.StretchToParent();
            this.itemList = this.Root.Q<ListView>("item-list");
            this.closeButton = this.Root.Q<Button>("btn-close");
            this.itemList.fixedItemHeight = 56f;
        }

        protected override void OnBind(InventoryPopupViewModel vm, ViewBindings b)
        {
            var itemTemplate = Resources.Load<VisualTreeAsset>("InventoryItem");
            b.List(this.itemList, vm.Items, () => new InventoryItemView(itemTemplate));
            b.Command(this.closeButton, vm.CloseCommand);
        }
    }

    #endregion

    #region Bootstraps

    public sealed class MainBootstrap : global::VContainer.Unity.IInitializable, IDisposable
    {
        private readonly IScreenNavigator navigator;
        private readonly RootUIDocument document;
        private BackNavigationSource backSource;

        public MainBootstrap(IScreenNavigator navigator, RootUIDocument document)
        {
            this.navigator = navigator;
            this.document = document;
        }

        public void Initialize() => this.StartAsync().Forget();

        private async UniTaskVoid StartAsync()
        {
            await UniTask.Yield();

            this.backSource = new BackNavigationSource(this.document.RootVisualElement);
            this.backSource.BackHandler = this.navigator.HandleBack;
            this.navigator.RootBackPolicy = RootBackPolicy.NotHandled;

            await this.navigator.PushAsync<MainScreenViewModel>();
        }

        public void Dispose() => this.backSource?.Dispose();
    }

    #endregion
}

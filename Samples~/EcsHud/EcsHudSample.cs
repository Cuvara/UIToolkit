namespace Cuvara.UIToolkit.Samples.EcsHud
{
    using System;
    using Cuvara.UIToolkit.Ecs;
    using Cuvara.UIToolkit.View;
    using Cuvara.UIToolkit.ViewModel;
    using Unity.Entities;
    using Unity.Properties;
    using UnityEngine;
    using UnityEngine.UIElements;

    // ---------------------------------------------------------------------------------
    // The layering this sample exists to demonstrate, top to bottom:
    //
    //     ECS world  ->  bridge (adapter)  ->  screen ViewModel  ->  View  ->  UXML
    //
    // Each arrow is one-way and each layer knows only the one below it. In particular the
    // bridge never sees a VisualElement and the ViewModel never sees one either — that is
    // the project's UI architecture contract, and it is also the only arrangement that
    // survives the fact that VisualElement cannot be touched off the main thread.
    //
    // This is the package's REFERENCE ECS -> UI SCREEN, in MVVM form: the screen ViewModel is
    // a BindableViewModel that IS the bridge's sink (it implements IViewModelSink directly,
    // so the bridge pushes straight into it), and the View is a BaseBindableView that
    // declares its bindings once. Nothing above the View knows UI Toolkit exists. See
    // Documentation~/MVVM.md.
    // ---------------------------------------------------------------------------------

    #region 1. Simulation — unmanaged, Burst-friendly, knows nothing about UI

    /// <summary>What the simulation writes. Unmanaged, as every IComponentData must be.</summary>
    public struct PlayerVitals : IComponentData
    {
        public int Health;
        public int MaxHealth;
    }

    #endregion

    #region 2. Boundary ViewModel — a plain value, the only thing that crosses from ECS

    /// <summary>
    /// No <c>VisualElement</c>, no <c>VisualTreeAsset</c>, no <c>UIDocument</c>, no
    /// <c>GameObject</c>. A readonly struct makes that visible at a glance.
    /// </summary>
    public readonly struct VitalsViewModel
    {
        public readonly string Caption;
        public readonly float  Fraction;

        public VitalsViewModel(string caption, float fraction)
        {
            this.Caption  = caption;
            this.Fraction = fraction;
        }
    }

    #endregion

    #region 3. Adapter — main thread, converts, pushes on change, touches no UI

    /// <summary>
    /// Turns <see cref="PlayerVitals"/> into a <see cref="VitalsViewModel"/>.
    /// </summary>
    /// <remarks>
    /// Everything interesting is inherited: the change filter, the enabled-only-when-a-sink
    /// -is-registered behaviour, and the push. A host bridge is usually just a
    /// <see cref="Convert"/> override, which is the point. The adapter neither knows nor
    /// cares how the View renders.
    /// </remarks>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class VitalsBridge : EcsViewModelBridge<PlayerVitals, VitalsViewModel>
    {
        protected override VitalsViewModel Convert(in PlayerVitals component)
        {
            var fraction = component.MaxHealth <= 0 ? 0f : Mathf.Clamp01((float)component.Health / component.MaxHealth);

            return new($"{component.Health}/{component.MaxHealth}", fraction);
        }
    }

    #endregion

    #region 4. Screen ViewModel — the bridge's sink AND what the View's bindings observe

    /// <summary>
    /// The screen's live state, as notifying properties the View binds to — and the sink the
    /// bridge pushes boundary ViewModels into.
    /// </summary>
    /// <remarks>
    /// <para>Plain C#: no <c>VisualElement</c>, no <c>UIDocument</c>, no panel — the UIElements
    /// types it touches through <see cref="BindableViewModel"/> are an interface and an
    /// event-args struct. It is testable with NUnit alone, exactly like the readonly-struct
    /// boundary ViewModel above it.</para>
    ///
    /// <para>It implements <see cref="IViewModelSink{TViewModel}"/>, which is the package's
    /// entire coupling to the sink contract — the bridge knows it as "a sink". <see cref="Push"/>
    /// writes two plain properties; every setter routes through <c>Set</c>, so an identical
    /// push (the bridge's catch-up pass, say) raises nothing and the binding system
    /// re-evaluates nothing. That notify-on-change discipline is MANDATORY in this package: a
    /// data source that does not notify is version-polled by the binding system on every UI
    /// update, which is the per-frame work the contract forbids. <c>[CreateProperty]</c> makes
    /// each property visible to the binding system; <c>nameof</c> on the View side makes a
    /// rename a compile error.</para>
    /// </remarks>
    public sealed class VitalsHudViewModel : BindableViewModel, IViewModelSink<VitalsViewModel>
    {
        private string caption = string.Empty;
        private float  fraction;

        /// <summary>The "50/100" text over the bar.</summary>
        [CreateProperty]
        public string Caption
        {
            get => this.caption;
            private set => this.Set(ref this.caption, value);
        }

        /// <summary>Health as 0..1. A plain float — converting it to a width is the View's job.</summary>
        [CreateProperty]
        public float Fraction
        {
            get => this.fraction;
            private set => this.Set(ref this.fraction, value);
        }

        /// <summary>Receives a boundary ViewModel from the bridge, on the main thread.</summary>
        public void Push(in VitalsViewModel boundary)
        {
            this.Caption  = boundary.Caption;
            this.Fraction = boundary.Fraction;
        }
    }

    #endregion

    #region 5. View — the ONLY layer that knows UI Toolkit exists

    /// <summary>
    /// Wires the UXML to the screen ViewModel with runtime data binding, once, in <see cref="OnBind"/>.
    /// </summary>
    /// <remarks>
    /// <para>The other half of this <c>partial</c> is the generated
    /// <c>Generated/VitalsView.uxml.g.cs</c>: one typed property per named element in
    /// <c>VitalsView.uxml</c>, resolved through <c>Require&lt;T&gt;</c> by
    /// <c>AssignQueries</c> — so a UXML rename fails loudly at construction, before any
    /// binding is even created.</para>
    ///
    /// <para>There is no <c>Render</c> method: after <c>Bind</c>, a property write on the
    /// ViewModel reaches the elements through the binding system, on notification, with no
    /// call into this class. Every binding here is one-way (ViewModel to View). This HUD is
    /// not hosted by the navigator, so the bootstrap calls <c>Bind</c>/<c>Unbind</c> itself.</para>
    ///
    /// <para>The fraction-to-width conversion lives here, as a converter on the binding:
    /// the ViewModel exposes a plain 0..1 float and <c>StyleLength</c> — a UI Toolkit
    /// type — never leaks above the View.</para>
    /// </remarks>
    public sealed partial class VitalsView : BaseBindableView<VitalsHudViewModel>
    {
        public VitalsView(VisualTreeAsset visualTreeAsset) : base(visualTreeAsset)
        {
            this.StretchToParent();
            this.AssignQueries(this.Root);
        }

        protected override void OnBind(VitalsHudViewModel viewModel, ViewBindings bindings)
        {
            bindings.Text(this.HealthCaption, nameof(VitalsHudViewModel.Caption));
            bindings.OneWay<float, StyleLength>(
                this.HealthFill,
                "style.width",
                nameof(VitalsHudViewModel.Fraction),
                fraction => new StyleLength(Length.Percent(fraction * 100f)));
        }
    }

    #endregion

    #region 6. Bootstrap — the one GameObject a pure-ECS scene still needs

    /// <summary>
    /// Wires the layers together and owns their lifetime.
    /// </summary>
    /// <remarks>
    /// <para><b>Why a MonoBehaviour is unavoidable.</b> <see cref="UIDocument"/> is a
    /// MonoBehaviour and there is no ECS equivalent, so even a scene whose simulation is
    /// entirely unmanaged needs one GameObject to host the panel. That is a fact about UI
    /// Toolkit, not a compromise in this sample.</para>
    ///
    /// <para>In a real project this wiring is a VContainer child scope rather than a
    /// <c>Start</c> method, and <c>scope.Dispose()</c> replaces <c>OnDestroy</c> — see
    /// <c>EcsSinkRegistration</c>'s remarks. It is written out longhand here so the
    /// dependency order is visible without knowing a container.</para>
    /// </remarks>
    [RequireComponent(typeof(UIDocument))]
    public sealed class EcsHudBootstrap : MonoBehaviour
    {
        [SerializeField] private UIDocument      uiDocument;
        [SerializeField] private VisualTreeAsset hudAsset;

        private VitalsView                                          view;
        private EcsSinkRegistration<PlayerVitals, VitalsViewModel>   registration;

        private void Start()
        {
            if (this.uiDocument == null) this.uiDocument = this.GetComponent<UIDocument>();

            this.view = new(this.hudAsset);
            this.uiDocument.rootVisualElement.Add(this.view.Root);
            this.view.Show();

            // Hosted outside the navigator, so this bootstrap binds the view itself.
            var viewModel = new VitalsHudViewModel();
            this.view.Bind(viewModel);

            var bridge = World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<VitalsBridge>();

            // Registering is what enables the bridge; before this it is disabled and costs
            // the world nothing. The ViewModel is the sink: the bridge pushes straight into it.
            this.registration = EcsSinkRegistration.Bind(bridge, viewModel);
        }

        private void OnDestroy()
        {
            // Unregister BEFORE dropping the view. A sink left registered keeps the
            // ViewModel alive, which — through the panel's dataSource — keeps the visual
            // tree alive: the standard UI leak, and a silent one.
            this.registration?.Dispose();
            this.view?.Unbind();
            this.view?.DestroySelf();
        }
    }

    #endregion
}

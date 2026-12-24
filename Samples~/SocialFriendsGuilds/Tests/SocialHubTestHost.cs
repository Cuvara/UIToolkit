namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests
{
    using System;
    using System.Collections;
    using System.Linq;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.UIElements;
    using global::VContainer;
    using global::VContainer.Unity;
    using Object = UnityEngine.Object;

    /// <summary>
    /// Boots the real Social Friends and Guilds sample (<see cref="SocialFriendsGuildsSampleBootstrap"/> and its
    /// scope) and exposes the UI it builds, so a test can replace the friends, guild or matchmaking source with a
    /// fake and drive the hub (<see cref="SocialHubViewModel"/> and <see cref="SocialHubView"/>) through its elements.
    /// </summary>
    /// <remarks>
    /// <para>Extra installers run through <see cref="LifetimeScope.Enqueue(Action{IContainerBuilder})"/>, so they
    /// register after the scope's own <c>Configure</c> and the last registration of a type wins. Override
    /// <c>IFriendsSource</c>, <c>IGuildSource</c> with <c>IGuildSampleControls</c>, or <c>IMatchmakingSource</c>
    /// with <c>IMatchmakingSampleControls</c>. Registering an entry-point fake that also implements one of those
    /// interfaces keeps it ticked.</para>
    ///
    /// <para>Usage from a <c>[UnitySetUp]</c>: <c>host = new SocialHubTestHost(installers); yield return
    /// host.WaitUntilReady();</c>. Call <see cref="Dispose"/> from <c>[UnityTearDown]</c>.</para>
    ///
    /// <para>The views bind to their ViewModels with UI Toolkit runtime data binding, and the package applies
    /// bindings inside the panel's update loop, not synchronously. A value that crosses a binding (a label text, an
    /// <c>enabledSelf</c> from <c>IsIdle</c>, a text field edit on its way to the ViewModel) therefore needs a few
    /// frames: <see cref="WaitUntilReady"/> settles once at the end, <see cref="TypeInto"/> and <see cref="Press"/>
    /// settle after the input, and a test calls <see cref="Settle"/> after anything a fake source raises on its own.
    /// Class toggles and command <c>enabledSelf</c> follow the ViewModel immediately.</para>
    /// </remarks>
    public sealed class SocialHubTestHost : IDisposable
    {
        /// <summary>Class the hub puts on the selected tab button.</summary>
        public const string ActiveTabClass = "cuvara-social-tab--active";

        private const float DefaultTimeout = 5f;

        /// <summary>Frames that let the panel apply pending data bindings in both directions.</summary>
        public const int SettleFrames = 3;

        private GameObject host;

        /// <summary>Boots the sample. The scope is built inside the bootstrap's <c>Awake</c>, so installers must be passed here.</summary>
        /// <param name="installers">Registrations applied after the scope's own; may be empty.</param>
        public SocialHubTestHost(params Action<IContainerBuilder>[] installers)
        {
            var scope = LifetimeScope.Enqueue(builder =>
            {
                foreach (var installer in installers) installer(builder);
            });

            using (scope)
            {
                this.host = new GameObject("SocialFriendsGuilds Tests Host");
                this.host.AddComponent<SocialFriendsGuildsSampleBootstrap>();
            }
        }

        /// <summary>Root element of the sample's UIDocument, or <c>null</c> until UI Toolkit has built it.</summary>
        public VisualElement Root
        {
            get
            {
                if (this.host == null) return null;

                var document = this.host.GetComponentInChildren<UIDocument>();

                return document != null ? document.rootVisualElement : null;
            }
        }

        /// <summary>The row of tab buttons, one per panel in the tab slot, in panel order.</summary>
        public VisualElement Tabs => this.Root?.Q<VisualElement>("hub-tabs");

        /// <summary>The container that holds the dock panels (matchmaking).</summary>
        public VisualElement Dock => this.Root?.Q<VisualElement>("hub-dock");

        /// <summary>True once the hub has bound: tab buttons exist, one is active, and the dock has its host.</summary>
        public bool IsReady
        {
            get
            {
                var tabs = this.Tabs;
                var dock = this.Dock;

                if (tabs == null || dock == null || dock.childCount == 0) return false;

                var buttons = tabs.Query<Button>().ToList();

                return buttons.Count > 0 && buttons.Any(b => b.ClassListContains(ActiveTabClass));
            }
        }

        /// <summary>
        /// Waits until <see cref="IsReady"/>, then settles the data bindings once; fails the test with a clear message
        /// after <paramref name="timeoutSeconds"/>.
        /// </summary>
        public IEnumerator WaitUntilReady(float timeoutSeconds = DefaultTimeout)
        {
            var deadline = Time.realtimeSinceStartup + timeoutSeconds;

            while (!this.IsReady && Time.realtimeSinceStartup < deadline) yield return null;

            Assert.IsTrue(this.IsReady, $"The social hub did not open within {timeoutSeconds:0.#} s of booting the sample.");

            yield return Settle();
        }

        /// <summary>Waits <see cref="SettleFrames"/> frames so the panel applies pending data bindings (ViewModel to view and back).</summary>
        public static IEnumerator Settle()
        {
            for (var i = 0; i < SettleFrames; ++i) yield return null;
        }

        /// <summary>Waits until <paramref name="condition"/> holds; fails with <paramref name="what"/> after <paramref name="timeoutSeconds"/>.</summary>
        public IEnumerator WaitFor(Func<bool> condition, string what, float timeoutSeconds = DefaultTimeout)
        {
            var deadline = Time.realtimeSinceStartup + timeoutSeconds;

            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;

            Assert.IsTrue(condition(), $"Timed out after {timeoutSeconds:0.#} s waiting for: {what}.");
        }

        /// <summary>The tab button with the given title, or <c>null</c>.</summary>
        public Button TabButton(string title) => this.Tabs?.Query<Button>().ToList().FirstOrDefault(b => b.text == title);

        /// <summary>The tab button titles in display order.</summary>
        public string[] TabTitles() => this.Tabs.Query<Button>().ToList().Select(b => b.text).ToArray();

        /// <summary>Selects the tab with the given title by activating its button.</summary>
        public void OpenTab(string title)
        {
            var button = this.TabButton(title);

            Assert.IsNotNull(button, $"No tab titled '{title}'. Tabs: {string.Join(", ", this.TabTitles())}.");
            Click(button);
        }

        /// <summary>Activates a button the way a keyboard or gamepad does; <see cref="Button.clicked"/> reacts to it and no layout is needed.</summary>
        public static void Click(Button button)
        {
            Assert.IsNotNull(button, "Cannot click a missing button.");

            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        /// <summary>Activates <paramref name="button"/> with <see cref="Click"/>, then settles the data bindings.</summary>
        public static IEnumerator Press(Button button)
        {
            Click(button);

            yield return Settle();
        }

        /// <summary>
        /// Sets a text field's value the way typing does and settles, so the two-way binding has written it to the
        /// ViewModel before the next click reads it.
        /// </summary>
        public static IEnumerator TypeInto(TextField field, string text)
        {
            Assert.IsNotNull(field, "Cannot type into a missing field.");
            field.value = text;

            yield return Settle();
        }

        /// <summary>The element with this name under the hub root; fails the test when absent.</summary>
        public T Q<T>(string name) where T : VisualElement
        {
            var element = this.Root?.Q<T>(name);

            Assert.IsNotNull(element, $"Element '{name}' ({typeof(T).Name}) not found in the sample UI.");

            return element;
        }

        /// <summary>Destroys the host: the UIDocument, the scope (which disposes the container) and, through the bootstrap's <c>OnDestroy</c>, the created PanelSettings. Wait one frame afterwards.</summary>
        public void Dispose()
        {
            if (this.host != null) Object.Destroy(this.host);

            this.host = null;
        }
    }
}

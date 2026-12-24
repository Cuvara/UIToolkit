namespace Cuvara.UIToolkit.Tests.TestSupport
{
    using System;
    using System.Collections;
    using Cuvara.UIToolkit.Core;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.Managers;
    using Cuvara.UIToolkit.TestSupport;
    using Cuvara.UIToolkit.View;
    using Cysharp.Threading.Tasks;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;
    using UnityEngine.UIElements;

    /// <summary>
    /// <see cref="FakeBindableView{TViewModel}"/> and <see cref="ViewBindingsAssertions"/> must
    /// prove their own contract, so a consumer trusts them in a test.
    /// </summary>
    public class FakeBindableViewTests
    {
        private sealed class SampleViewModel { }

        private sealed class ScreenVm : BaseScreenViewModel { }

        private VisualTreeAsset emptyAsset;

        [SetUp]
        public void SetUp() { this.emptyAsset = ScriptableObject.CreateInstance<VisualTreeAsset>(); }

        [TearDown]
        public void TearDown() { UnityEngine.Object.DestroyImmediate(this.emptyAsset); }

        private FakeBindableView<SampleViewModel> NewView() => new(this.emptyAsset);

        private sealed class OtherViewModel { }

        private sealed class CountingDisposable : IDisposable
        {
            public int Disposed;

            public void Dispose() { ++this.Disposed; }
        }

        #region FakeBindableView

        [Test]
        public void NewFake_IsUnboundAndRecordsNothing()
        {
            var view = this.NewView();

            Assert.That(view.IsBound, Is.False);
            Assert.That(view.BoundViewModel, Is.Null);
            Assert.That(view.Calls, Is.Empty);
            Assert.That(view.ViewModelType, Is.EqualTo(typeof(SampleViewModel)));
        }

        [Test]
        public void BindTo_RecordsTheViewModel()
        {
            var view      = this.NewView();
            var viewModel = new SampleViewModel();

            view.BindTo(viewModel);

            Assert.That(view.IsBound, Is.True);
            Assert.That(view.BoundViewModel, Is.SameAs(viewModel));
            Assert.That(view.BindCount, Is.EqualTo(1));
            Assert.That(view.Calls, Is.EqualTo(new[] { "BindTo" }));
        }

        [Test]
        public void Unbind_ClearsTheViewModelAndRecordsTheCall()
        {
            var view = this.NewView();
            view.BindTo(new SampleViewModel());

            view.Unbind();

            Assert.That(view.IsBound, Is.False);
            Assert.That(view.BoundViewModel, Is.Null);
            Assert.That(view.UnbindCount, Is.EqualTo(1));
            Assert.That(view.Calls, Is.EqualTo(new[] { "BindTo", "Unbind" }));
        }

        [Test]
        public void Unbind_IsIdempotentAndStillRecorded()
        {
            var view = this.NewView();

            view.Unbind();
            view.Unbind();

            Assert.That(view.IsBound, Is.False);
            Assert.That(view.UnbindCount, Is.EqualTo(2));
        }

        [Test]
        public void Rebinding_UnbindsThePreviousViewModelFirst()
        {
            var view   = this.NewView();
            var first  = new SampleViewModel();
            var second = new SampleViewModel();

            view.BindTo(first);
            view.BindTo(second);

            Assert.That(view.BoundViewModel, Is.SameAs(second));
            Assert.That(view.Calls, Is.EqualTo(new[] { "BindTo", "Unbind", "BindTo" }));
            Assert.That(view.BindCount, Is.EqualTo(2));
            Assert.That(view.UnbindCount, Is.EqualTo(1));
        }

        [Test]
        public void BindTo_RejectsNullAndAWrongViewModelType()
        {
            var view = this.NewView();

            Assert.Throws<ArgumentNullException>(() => view.BindTo(null));
            Assert.Throws<InvalidCastException>(() => view.BindTo(new OtherViewModel()));
            Assert.That(view.Calls, Is.Empty);
            Assert.That(view.IsBound, Is.False);
        }

        [Test]
        public void Fake_WorksThroughTheIBindableViewInterface()
        {
            var            fake      = this.NewView();
            IBindableView  view      = fake;
            var            viewModel = new SampleViewModel();

            view.BindTo(viewModel);
            view.Unbind();

            Assert.That(view.ViewModelType.IsInstanceOfType(viewModel), Is.True);
            Assert.That(fake.Calls, Is.EqualTo(new[] { "BindTo", "Unbind" }));
        }

        [UnityTest]
        public IEnumerator Navigator_HostsTheFake_BindsOnPush_AndUnbindsOnPop() => UniTask.ToCoroutine(async () =>
        {
            var loader = new FakeVisualTreeAssetLoader();
            loader.Add("fake", this.emptyAsset);

            var registry = new ScreenRegistry();
            registry.Register(typeof(ScreenVm), typeof(FakeBindableView<ScreenVm>), "fake");

            var scopes = new FakeScopeFactory();
            scopes.Bind<ScreenVm>(() => new ScreenVm());

            using var nav = new ScreenNavigator(
                registry,
                scopes,
                new UIToolkitViewFactory(loader),
                // The fake is a BaseUIToolkitView, so its surface is a VisualElement and the
                // navigator must parent it into VisualElement layers; no panel is needed.
                new ViewLayers(new VisualElementViewLayer(new VisualElement()),
                               new VisualElementViewLayer(new VisualElement()),
                               new VisualElementViewLayer(new VisualElement())));

            var viewModel = await nav.PushAsync<ScreenVm>();
            var view      = (FakeBindableView<ScreenVm>)((IUIToolkitScreenPresenter)viewModel).View;

            Assert.That(view.Calls, Is.EqualTo(new[] { "BindTo" }));
            Assert.That(view.BoundViewModel, Is.SameAs(viewModel));
            Assert.That(view.IsBound, Is.True);

            await nav.PopAsync();

            Assert.That(view.Calls, Is.EqualTo(new[] { "BindTo", "Unbind" }));
            Assert.That(view.IsBound, Is.False);
            Assert.That(view.BoundViewModel, Is.Null);
        });

        #endregion

        #region ViewBindingsAssertions

        [Test]
        public void AssertReleased_PassesAfterDispose()
        {
            var bindings   = new ViewBindings();
            var disposable = new CountingDisposable();
            bindings.Add(disposable);

            bindings.Dispose();

            Assert.DoesNotThrow(() => ViewBindingsAssertions.AssertReleased(bindings));
            Assert.That(disposable.Disposed, Is.EqualTo(1));
        }

        [Test]
        public void AssertReleased_ThrowsWhileBindingsAreLive()
        {
            var bindings = new ViewBindings();
            bindings.Add(new CountingDisposable());

            var error = Assert.Throws<InvalidOperationException>(() => ViewBindingsAssertions.AssertReleased(bindings));

            StringAssert.Contains("not been disposed", error.Message);
        }

        [Test]
        public void AssertReleased_ThrowsForNull()
        {
            Assert.Throws<ArgumentNullException>(() => ViewBindingsAssertions.AssertReleased(null));
        }

        #endregion
    }
}

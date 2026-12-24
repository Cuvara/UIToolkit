namespace Cuvara.UIToolkit.Tests
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Reflection;
    using System.Threading;
    using Cuvara.UIToolkit.ViewModel;
    using Cysharp.Threading.Tasks;
    using NUnit.Framework;
    using Unity.Properties;
    using UnityEngine.TestTools;

    /// <summary>
    /// A ViewModel whose notifying properties come from <c>[ObservableProperty]</c>. There is no
    /// hand-written setter in this class: every <c>Gold</c>, <c>Silver</c> and <c>Title</c>
    /// member below exists only because the shipped source generator ran.
    /// </summary>
    public sealed partial class GeneratedPlayerViewModel : BindableViewModel
    {
        /// <summary>Everything observable, in order: raised property names, then <c>hook:</c> entries.</summary>
        public readonly List<string> Log = new List<string>();

        [ObservableProperty(nameof(GoldCaption), nameof(IsRich))]
        private int gold;

        [ObservableProperty]
        private string _title;

        [ObservableProperty]
        private float m_silver;

        public GeneratedPlayerViewModel()
        {
            this.propertyChanged += (_, args) => this.Log.Add(args.propertyName.ToString());
        }

        /// <summary>Computed from <see cref="Gold"/>; raised through the AlsoNotify list.</summary>
        [CreateProperty]
        public string GoldCaption => this.gold + " gold";

        /// <summary>Computed from <see cref="Gold"/>; raised through the AlsoNotify list.</summary>
        [CreateProperty]
        public bool IsRich => this.gold >= 100;

        /// <summary>How many times the generated <c>OnGoldChanged</c> hook ran.</summary>
        public int GoldHookRuns { get; private set; }

        /// <summary>The value the hook received on its last run.</summary>
        public int GoldHookValue { get; private set; }

        // Implements the partial method the generator declares. Left out, the call would compile away.
        partial void OnGoldChanged(int value)
        {
            this.GoldHookRuns++;
            this.GoldHookValue = value;
            this.Log.Add("hook:" + value);
        }
    }

    /// <summary>
    /// A ViewModel whose commands come from <c>[UICommand]</c>, one per supported signature.
    /// The methods only record what they were called with.
    /// </summary>
    public sealed partial class GeneratedCommandsViewModel : BindableViewModel
    {
        /// <summary>One entry per call, naming the method and its arguments.</summary>
        public readonly List<string> Calls = new List<string>();

        /// <summary>Completes the run of <see cref="SaveAsync"/>.</summary>
        public readonly UniTaskCompletionSource SaveGate = new UniTaskCompletionSource();

        /// <summary>Completes the run of <see cref="LoadAsync"/>.</summary>
        public readonly UniTaskCompletionSource LoadGate = new UniTaskCompletionSource();

        /// <summary>The token <see cref="SaveAsync"/> received on its last call.</summary>
        public CancellationToken SaveToken;

        /// <summary>The token <see cref="LoadAsync"/> received on its last call.</summary>
        public CancellationToken LoadToken;

        private bool canRun = true;

        /// <summary>Found by the generator because the property is named <c>Lifetime</c> and is a token.</summary>
        public CancellationToken Lifetime { get; set; }

        /// <summary>Read by the <c>CanExecute</c> argument of <see cref="Run"/>.</summary>
        public bool CanRun => this.canRun;

        /// <summary>Changes <see cref="CanRun"/> and tells the command to look again.</summary>
        public void SetCanRun(bool value)
        {
            this.canRun = value;
            this.RunCommand.RaiseCanExecuteChanged();
        }

        [UICommand]
        private void Ping() => this.Calls.Add("Ping");

        [UICommand(CanExecute = nameof(CanRun))]
        private void Run() => this.Calls.Add("Run");

        [UICommand]
        private void Select(int index) => this.Calls.Add("Select:" + index);

        [UICommand]
        private UniTask RefreshAsync()
        {
            this.Calls.Add("Refresh");
            return UniTask.CompletedTask;
        }

        [UICommand]
        private async UniTask SaveAsync(CancellationToken cancellationToken)
        {
            this.Calls.Add("Save");
            this.SaveToken = cancellationToken;
            await this.SaveGate.Task;
        }

        [UICommand]
        private async UniTask LoadAsync(string id, CancellationToken cancellationToken)
        {
            this.Calls.Add("Load:" + id);
            this.LoadToken = cancellationToken;
            await this.LoadGate.Task;
        }
    }

    /// <summary>
    /// Proves the shipped Roslyn source generator ran inside Unity's compile of a consumer
    /// assembly. The fixtures above would not compile without the generated members, so a
    /// build of this file already proves the analyzer is loaded; the tests prove what it
    /// generated behaves as the contract says.
    /// </summary>
    /// <remarks>
    /// Plain C# like <see cref="BindableViewModelTests"/> and <see cref="UICommandTests"/>:
    /// no panel, no element, no binding system. See <c>Documentation~/MVVM.md</c>.
    /// </remarks>
    public class GeneratedViewModelTests
    {
        // ------------------------------------------------------------------ [ObservableProperty]

        [Test]
        public void ChangingAGeneratedProperty_RaisesOnceWithItsName()
        {
            var viewModel = new GeneratedPlayerViewModel { Title = "Knight" };
            viewModel.Log.Clear();

            viewModel.Title = "Mage";

            Assert.That(viewModel.Title, Is.EqualTo("Mage"));
            Assert.That(viewModel.Log, Is.EqualTo(new[] { "Title" }));
        }

        [Test]
        public void TheFieldNamingForms_AllGenerateTheStrippedUpperCaseName()
        {
            var viewModel = new GeneratedPlayerViewModel();

            viewModel.Silver = 1.5f;

            Assert.That(viewModel.Log, Is.EqualTo(new[] { "Silver" }), "m_silver -> Silver");
            Assert.That(viewModel.Silver, Is.EqualTo(1.5f));
        }

        [Test]
        public void WritingAnEqualValue_RaisesNothingAndRunsNoHook()
        {
            var viewModel = new GeneratedPlayerViewModel { Gold = 5 };
            viewModel.Log.Clear();
            var hookRuns = viewModel.GoldHookRuns;

            viewModel.Gold = 5;

            Assert.That(viewModel.Log, Is.Empty, "an equal write must never reach the binding system");
            Assert.That(viewModel.GoldHookRuns, Is.EqualTo(hookRuns), "the hook runs on a change only");
        }

        [Test]
        public void WritingAnEqualReferenceValue_RaisesNothing()
        {
            var viewModel = new GeneratedPlayerViewModel { Title = "Knight" };
            viewModel.Log.Clear();

            viewModel.Title = new string("Knight".ToCharArray());

            Assert.That(viewModel.Log, Is.Empty, "a string is compared by content");
        }

        [Test]
        public void AlsoNotify_RaisesTheComputedNamesAfterTheProperty_InOrder()
        {
            var viewModel = new GeneratedPlayerViewModel();

            viewModel.Gold = 150;

            Assert.That(
                viewModel.Log.GetRange(0, 3),
                Is.EqualTo(new[] { "Gold", "GoldCaption", "IsRich" }),
                "the property first, then each AlsoNotify name in the order it was written");
            Assert.That(viewModel.GoldCaption, Is.EqualTo("150 gold"));
            Assert.That(viewModel.IsRich, Is.True);
        }

        [Test]
        public void AlsoNotify_IsNotRaisedWhenTheValueDidNotChange()
        {
            var viewModel = new GeneratedPlayerViewModel { Gold = 7 };
            viewModel.Log.Clear();

            viewModel.Gold = 7;

            Assert.That(viewModel.Log, Does.Not.Contain("GoldCaption"));
            Assert.That(viewModel.Log, Does.Not.Contain("IsRich"));
        }

        [Test]
        public void AFieldWithoutAlsoNotify_RaisesOnlyItself()
        {
            var viewModel = new GeneratedPlayerViewModel();

            viewModel.Title = "Rogue";

            Assert.That(viewModel.Log, Is.EqualTo(new[] { "Title" }));
        }

        [Test]
        public void TheChangedHook_RunsOnceWithTheNewValue_AfterTheNotifications()
        {
            var viewModel = new GeneratedPlayerViewModel();

            viewModel.Gold = 42;

            Assert.That(viewModel.GoldHookRuns, Is.EqualTo(1));
            Assert.That(viewModel.GoldHookValue, Is.EqualTo(42));
            Assert.That(
                viewModel.Log,
                Is.EqualTo(new[] { "Gold", "GoldCaption", "IsRich", "hook:42" }),
                "the hook runs after the property and its AlsoNotify names, so a binding already shows the new value");
        }

        [Test]
        public void EveryGeneratedProperty_CarriesCreateProperty()
        {
            foreach (var name in new[] { "Gold", "Title", "Silver" })
            {
                var property = typeof(GeneratedPlayerViewModel).GetProperty(name);

                Assert.That(property, Is.Not.Null, "the generator must have created " + name);
                Assert.That(
                    property.GetCustomAttribute<CreatePropertyAttribute>(), Is.Not.Null,
                    name + " must be a [CreateProperty] member, or the binding system never sees it");
                Assert.That(property.GetMethod.IsPublic, Is.True);
                Assert.That(property.SetMethod.IsPublic, Is.True);
            }
        }

        [Test]
        public void TheGeneratedPropertyTypes_MatchTheFields()
        {
            Assert.That(typeof(GeneratedPlayerViewModel).GetProperty("Gold").PropertyType, Is.EqualTo(typeof(int)));
            Assert.That(typeof(GeneratedPlayerViewModel).GetProperty("Title").PropertyType, Is.EqualTo(typeof(string)));
            Assert.That(typeof(GeneratedPlayerViewModel).GetProperty("Silver").PropertyType, Is.EqualTo(typeof(float)));
        }

        // ------------------------------------------------------------------ [UICommand]

        [Test]
        public void EveryCommandProperty_ReturnsTheSameInstanceOnEveryGet()
        {
            var viewModel = new GeneratedCommandsViewModel();

            Assert.That(viewModel.PingCommand, Is.SameAs(viewModel.PingCommand));
            Assert.That(viewModel.RunCommand, Is.SameAs(viewModel.RunCommand));
            Assert.That(viewModel.SelectCommand, Is.SameAs(viewModel.SelectCommand));
            Assert.That(viewModel.RefreshCommand, Is.SameAs(viewModel.RefreshCommand));
            Assert.That(viewModel.SaveCommand, Is.SameAs(viewModel.SaveCommand));
            Assert.That(viewModel.LoadCommand, Is.SameAs(viewModel.LoadCommand));
        }

        [Test]
        public void EveryCommandProperty_HasTheTypeOfItsSignature()
        {
            var viewModel = new GeneratedCommandsViewModel();

            Assert.That(viewModel.PingCommand, Is.TypeOf<UICommand>(), "void M()");
            Assert.That(viewModel.RunCommand, Is.TypeOf<UICommand>(), "void M() with CanExecute");
            Assert.That(viewModel.SelectCommand, Is.TypeOf<UICommand<int>>(), "void M(T)");
            Assert.That(viewModel.RefreshCommand, Is.TypeOf<AsyncUICommand>(), "UniTask M()");
            Assert.That(viewModel.SaveCommand, Is.TypeOf<AsyncUICommand>(), "UniTask M(CancellationToken)");
            Assert.That(viewModel.LoadCommand, Is.TypeOf<AsyncUICommand<string>>(), "UniTask M(T, CancellationToken)");
        }

        [Test]
        public void EveryCommandProperty_IsGetOnlyAndCarriesCreateProperty()
        {
            foreach (var name in new[] { "PingCommand", "RunCommand", "SelectCommand", "RefreshCommand", "SaveCommand", "LoadCommand" })
            {
                var property = typeof(GeneratedCommandsViewModel).GetProperty(name);

                Assert.That(property, Is.Not.Null, "the generator must have created " + name);
                Assert.That(property.GetCustomAttribute<CreatePropertyAttribute>(), Is.Not.Null, name);
                Assert.That(property.SetMethod, Is.Null, name + " must be get-only");
            }
        }

        [Test]
        public void ACommandName_DropsTheAsyncSuffix()
        {
            // RefreshAsync -> RefreshCommand, SaveAsync -> SaveCommand, LoadAsync -> LoadCommand.
            Assert.That(typeof(GeneratedCommandsViewModel).GetProperty("RefreshCommand"), Is.Not.Null);
            Assert.That(typeof(GeneratedCommandsViewModel).GetProperty("RefreshAsyncCommand"), Is.Null);
        }

        [Test]
        public void ExecutingAVoidCommand_CallsTheMethod()
        {
            var viewModel = new GeneratedCommandsViewModel();

            viewModel.PingCommand.Execute();

            Assert.That(viewModel.Calls, Is.EqualTo(new[] { "Ping" }));
        }

        [Test]
        public void ExecutingAParameterCommand_CallsTheMethodWithTheArgument()
        {
            var viewModel = new GeneratedCommandsViewModel();

            viewModel.SelectCommand.Execute(7);

            Assert.That(viewModel.Calls, Is.EqualTo(new[] { "Select:7" }));
        }

        [Test]
        public void ACommandWithoutCanExecute_CanAlwaysExecute()
        {
            var viewModel = new GeneratedCommandsViewModel();

            Assert.That(viewModel.PingCommand.CanExecute, Is.True);
            Assert.That(viewModel.SelectCommand.CanExecute, Is.True);
            Assert.That(viewModel.RefreshCommand.CanExecute, Is.True);
        }

        [Test]
        public void CanExecute_ReflectsTheNamedMember()
        {
            var viewModel = new GeneratedCommandsViewModel();

            Assert.That(viewModel.RunCommand.CanExecute, Is.True, "CanRun starts true");

            viewModel.SetCanRun(false);

            Assert.That(viewModel.RunCommand.CanExecute, Is.False);

            viewModel.RunCommand.Execute();
            Assert.That(viewModel.Calls, Is.Empty, "a command that cannot execute must not call the method");

            viewModel.SetCanRun(true);

            Assert.That(viewModel.RunCommand.CanExecute, Is.True);
            viewModel.RunCommand.Execute();
            Assert.That(viewModel.Calls, Is.EqualTo(new[] { "Run" }));
        }

        [Test]
        public void RaiseCanExecuteChanged_NotifiesOnlyWhenTheNamedMemberChanged()
        {
            var viewModel = new GeneratedCommandsViewModel();
            var command = viewModel.RunCommand;
            var raised = new List<string>();
            command.propertyChanged += (_, args) => raised.Add(args.propertyName.ToString());

            command.RaiseCanExecuteChanged();
            Assert.That(raised, Is.Empty, "CanRun did not change");

            viewModel.SetCanRun(false);
            Assert.That(raised, Is.EqualTo(new[] { nameof(UICommand.CanExecute) }));
        }

        [UnityTest]
        public IEnumerator ExecutingAnAsyncCommand_CallsTheMethod() => UniTask.ToCoroutine(async () =>
        {
            var viewModel = new GeneratedCommandsViewModel();

            await viewModel.RefreshCommand.ExecuteAsync(CancellationToken.None);

            Assert.That(viewModel.Calls, Is.EqualTo(new[] { "Refresh" }));
        });

        [UnityTest]
        public IEnumerator AnAsyncCommand_IsNotExecutableWhileRunning() => UniTask.ToCoroutine(async () =>
        {
            var viewModel = new GeneratedCommandsViewModel();
            var command = viewModel.SaveCommand;

            var first = command.ExecuteAsync(CancellationToken.None);

            Assert.That(command.IsRunning, Is.True);
            Assert.That(command.CanExecute, Is.False, "a running command must grey out its button");

            command.Execute();   // the double-click
            Assert.That(viewModel.Calls, Is.EqualTo(new[] { "Save" }), "a second click while running must not call the method again");

            viewModel.SaveGate.TrySetResult();
            await first;

            Assert.That(command.IsRunning, Is.False);
            Assert.That(command.CanExecute, Is.True);
        });

        [UnityTest]
        public IEnumerator AnAsyncParameterCommand_IsNotExecutableWhileRunning() => UniTask.ToCoroutine(async () =>
        {
            var viewModel = new GeneratedCommandsViewModel();
            var command = viewModel.LoadCommand;

            var first = command.ExecuteAsync("a", CancellationToken.None);

            Assert.That(command.IsRunning, Is.True);
            Assert.That(command.CanExecute, Is.False);

            command.Execute("b");
            Assert.That(viewModel.Calls, Is.EqualTo(new[] { "Load:a" }), "the second run must be refused, not queued");

            viewModel.LoadGate.TrySetResult();
            await first;

            Assert.That(command.IsRunning, Is.False);
            Assert.That(command.CanExecute, Is.True);
        });

        [UnityTest]
        public IEnumerator AnAsyncCommand_PassesTheTokenToTheMethod() => UniTask.ToCoroutine(async () =>
        {
            using var source = new CancellationTokenSource();
            var viewModel = new GeneratedCommandsViewModel();

            var running = viewModel.SaveCommand.ExecuteAsync(source.Token);
            viewModel.SaveGate.TrySetResult();
            await running;

            Assert.That(viewModel.SaveToken, Is.EqualTo(source.Token));
        });

        [UnityTest]
        public IEnumerator AnAsyncParameterCommand_PassesTheArgumentAndTheToken() => UniTask.ToCoroutine(async () =>
        {
            using var source = new CancellationTokenSource();
            var viewModel = new GeneratedCommandsViewModel();

            var running = viewModel.LoadCommand.ExecuteAsync("sword", source.Token);
            viewModel.LoadGate.TrySetResult();
            await running;

            Assert.That(viewModel.Calls, Is.EqualTo(new[] { "Load:sword" }));
            Assert.That(viewModel.LoadToken, Is.EqualTo(source.Token));
        });

        [UnityTest]
        public IEnumerator FireAndForgetExecute_PassesTheViewModelsLifetimeToTheMethod() => UniTask.ToCoroutine(async () =>
        {
            using var lifetime = new CancellationTokenSource();
            var viewModel = new GeneratedCommandsViewModel { Lifetime = lifetime.Token };

            viewModel.SaveCommand.Execute();
            viewModel.SaveGate.TrySetResult();
            await UniTask.Yield();

            Assert.That(viewModel.SaveToken, Is.EqualTo(lifetime.Token),
                "the generator passes () => this.Lifetime to an async command when the class has a Lifetime token");
        });
    }
}

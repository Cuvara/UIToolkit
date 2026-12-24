namespace Cuvara.UIToolkit.Tests
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Threading;
    using Cuvara.UIToolkit.ViewModel;
    using Cysharp.Threading.Tasks;
    using NUnit.Framework;
    using UnityEngine.TestTools;
    using UnityEngine.UIElements;

    /// <summary>
    /// The command half of MVVM, as plain C#: no panel, no element. What a bound button relies
    /// on is that <c>CanExecute</c> notifies on real change and only then, and that a disabled
    /// command does nothing when executed anyway.
    /// </summary>
    public class UICommandTests
    {
        private static List<string> Record(INotifyBindablePropertyChanged source)
        {
            var raised = new List<string>();
            source.propertyChanged += (_, args) => raised.Add(args.propertyName.ToString());
            return raised;
        }

        [Test]
        public void ACommandWithoutAPredicate_CanAlwaysExecute()
        {
            var runs = 0;
            var command = new UICommand(() => ++runs);

            command.Execute();

            Assert.That(command.CanExecute, Is.True);
            Assert.That(runs, Is.EqualTo(1));
        }

        [Test]
        public void ADisabledCommand_DoesNothingWhenExecuted()
        {
            var runs = 0;
            var command = new UICommand(() => ++runs, () => false);

            command.Execute();

            Assert.That(command.CanExecute, Is.False);
            Assert.That(runs, Is.Zero);
        }

        [Test]
        public void RaiseCanExecuteChanged_NotifiesOnlyWhenTheAnswerChanged()
        {
            var allowed = false;
            var command = new UICommand(() => { }, () => allowed);
            var raised = Record(command);

            command.RaiseCanExecuteChanged();
            Assert.That(raised, Is.Empty, "the predicate's answer did not change");

            allowed = true;
            command.RaiseCanExecuteChanged();
            Assert.That(raised, Is.EqualTo(new[] { nameof(UICommand.CanExecute) }));
            Assert.That(command.CanExecute, Is.True);
        }

        [Test]
        public void ThePredicateIsCached_UntilRaiseCanExecuteChanged()
        {
            var allowed = true;
            var command = new UICommand(() => { }, () => allowed);

            allowed = false;

            Assert.That(command.CanExecute, Is.True, "CanExecute must not change without a notification a binding could see");
        }

        [Test]
        public void AParameterCommand_PassesItsParameter()
        {
            string received = null;
            var command = new UICommand<string>(id => received = id);

            command.Execute("sword");

            Assert.That(received, Is.EqualTo("sword"));
        }

        [Test]
        public void NullArguments_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new UICommand(null));
            Assert.Throws<ArgumentNullException>(() => new UICommand<int>(null));
            Assert.Throws<ArgumentNullException>(() => new AsyncUICommand(null));
            Assert.Throws<ArgumentNullException>(() => new AsyncUICommand<int>(null));
        }

        [UnityTest]
        public IEnumerator AnAsyncCommand_DisablesItselfWhileRunning() => UniTask.ToCoroutine(async () =>
        {
            var gate = new UniTaskCompletionSource();
            var runs = 0;
            var command = new AsyncUICommand(async _ =>
            {
                ++runs;
                await gate.Task;
            });
            var raised = Record(command);

            var first = command.ExecuteAsync(CancellationToken.None);

            Assert.That(command.IsRunning, Is.True);
            Assert.That(command.CanExecute, Is.False, "a running command must grey out its button");
            Assert.That(raised, Does.Contain(nameof(AsyncUICommand.CanExecute)));

            command.Execute();   // the double-click
            Assert.That(runs, Is.EqualTo(1), "a second click while running must not start a second run");

            gate.TrySetResult();
            await first;

            Assert.That(command.IsRunning, Is.False);
            Assert.That(command.CanExecute, Is.True);
        });

        [UnityTest]
        public IEnumerator AnAsyncCommand_SwallowsCancellation() => UniTask.ToCoroutine(async () =>
        {
            using var lifetime = new CancellationTokenSource();
            var command = new AsyncUICommand(
                async token => await UniTask.Never(token),
                lifetime: () => lifetime.Token);

            var running = command.ExecuteAsync(lifetime.Token);
            lifetime.Cancel();
            await running;

            Assert.That(command.IsRunning, Is.False, "a cancelled run must still release the command");
            Assert.That(command.CanExecute, Is.True);
        });

        [UnityTest]
        public IEnumerator AParameterAsyncCommand_PassesItsParameter() => UniTask.ToCoroutine(async () =>
        {
            var received = 0;
            var command = new AsyncUICommand<int>((value, _) =>
            {
                received = value;
                return UniTask.CompletedTask;
            });

            await command.ExecuteAsync(7, CancellationToken.None);

            Assert.That(received, Is.EqualTo(7));
            Assert.That(command.CanExecute, Is.True);
        });
    }
}

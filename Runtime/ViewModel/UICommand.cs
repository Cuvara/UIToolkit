namespace Cuvara.UIToolkit.ViewModel
{
    using System;
    using Unity.Properties;
    using UnityEngine.UIElements;

    /// <summary>
    /// What a View needs from a command: run it, and know whether it can run right now.
    /// </summary>
    /// <remarks>
    /// <para>A command is how an action leaves the View in MVVM. A button does not raise a C#
    /// event the ViewModel subscribes to; the View hands the button to
    /// <c>ViewBindings.Command</c>, which runs <see cref="Execute"/> on click and keeps the
    /// button's <c>enabledSelf</c> in step with <see cref="CanExecute"/>.</para>
    ///
    /// <para>It notifies through <see cref="INotifyBindablePropertyChanged"/> like any other
    /// ViewModel, so <see cref="CanExecute"/> can also be bound with a plain
    /// <c>DataBinding</c> wherever that is more convenient.</para>
    /// </remarks>
    public interface IUICommand : INotifyBindablePropertyChanged
    {
        /// <summary>Whether <see cref="Execute"/> would do anything right now.</summary>
        bool CanExecute { get; }

        /// <summary>Runs the command. Does nothing while <see cref="CanExecute"/> is false.</summary>
        void Execute();

        /// <summary>Re-evaluates <see cref="CanExecute"/> and notifies bound controls.</summary>
        void RaiseCanExecuteChanged();
    }

    /// <summary>A command that takes a parameter, typically the row it was clicked on.</summary>
    /// <typeparam name="T">The parameter type.</typeparam>
    public interface IUICommand<in T> : INotifyBindablePropertyChanged
    {
        /// <summary>Whether <see cref="Execute"/> would do anything right now.</summary>
        bool CanExecute { get; }

        /// <summary>Runs the command with <paramref name="parameter"/>. Does nothing while <see cref="CanExecute"/> is false.</summary>
        void Execute(T parameter);

        /// <summary>Re-evaluates <see cref="CanExecute"/> and notifies bound controls.</summary>
        void RaiseCanExecuteChanged();
    }

    /// <summary>A synchronous command: an action and an optional "can it run" predicate.</summary>
    /// <remarks>
    /// <para><see cref="CanExecute"/> is cached and only re-read from the predicate when
    /// <see cref="RaiseCanExecuteChanged"/> runs. That keeps the property honest for the
    /// binding system: it notifies on real change and only then, which is the package's
    /// mandatory-notify rule (<c>Documentation~/MVVM.md</c>). Call
    /// <see cref="RaiseCanExecuteChanged"/> from the setter of whatever the predicate reads.</para>
    ///
    /// <para>Plain C#: testable with NUnit alone.</para>
    /// </remarks>
    public sealed class UICommand : BindableViewModel, IUICommand
    {
        private readonly Action execute;
        private readonly Func<bool> canExecute;
        private bool canExecuteValue;

        /// <param name="execute">What the command does.</param>
        /// <param name="canExecute">Whether it can run. Null means always.</param>
        public UICommand(Action execute, Func<bool> canExecute = null)
        {
            this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
            this.canExecute = canExecute;
            this.canExecuteValue = canExecute == null || canExecute();
        }

        /// <inheritdoc/>
        [CreateProperty]
        public bool CanExecute => this.canExecuteValue;

        /// <inheritdoc/>
        public void Execute()
        {
            if (!this.canExecuteValue) return;

            this.execute();
        }

        /// <inheritdoc/>
        public void RaiseCanExecuteChanged()
        {
            var value = this.canExecute == null || this.canExecute();
            this.Set(ref this.canExecuteValue, value, nameof(this.CanExecute));
        }
    }

    /// <summary>The parameter-taking form of <see cref="UICommand"/>.</summary>
    /// <typeparam name="T">The parameter type.</typeparam>
    public sealed class UICommand<T> : BindableViewModel, IUICommand<T>
    {
        private readonly Action<T> execute;
        private readonly Func<bool> canExecute;
        private bool canExecuteValue;

        /// <param name="execute">What the command does with its parameter.</param>
        /// <param name="canExecute">Whether it can run. Null means always.</param>
        public UICommand(Action<T> execute, Func<bool> canExecute = null)
        {
            this.execute = execute ?? throw new ArgumentNullException(nameof(execute));
            this.canExecute = canExecute;
            this.canExecuteValue = canExecute == null || canExecute();
        }

        /// <inheritdoc/>
        [CreateProperty]
        public bool CanExecute => this.canExecuteValue;

        /// <inheritdoc/>
        public void Execute(T parameter)
        {
            if (!this.canExecuteValue) return;

            this.execute(parameter);
        }

        /// <inheritdoc/>
        public void RaiseCanExecuteChanged()
        {
            var value = this.canExecute == null || this.canExecute();
            this.Set(ref this.canExecuteValue, value, nameof(this.CanExecute));
        }
    }
}

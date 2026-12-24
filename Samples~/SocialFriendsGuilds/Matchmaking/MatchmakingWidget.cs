namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System.Collections.Generic;
    using Cuvara.UIToolkit.View;
    using UnityEngine.UIElements;

    /// <summary>
    /// The matchmaking dock bar view: mode, Queue, the search timer, Cancel and the outcome row. It binds to
    /// <see cref="MatchmakingViewModel"/>; the sample-only outcome row can be deleted from the UXML together with
    /// its binding line.
    /// </summary>
    public sealed class MatchmakingView : BaseBindableView<MatchmakingViewModel>
    {
        /// <summary>The key of the widget's UXML under <c>Resources</c>.</summary>
        public const string Key = "SocialFriendsGuilds/Matchmaking/MatchmakingWidget";

        private const string HiddenClass = "cuvara-social-mm--hidden";
        private const string BusyClass = "cuvara-social-mm-status--busy";
        private const string OkClass = "cuvara-social-mm-status--ok";
        private const string WarnClass = "cuvara-social-mm-status--warn";
        private const string ErrorClass = "cuvara-social-mm-status--error";

        private readonly DropdownField modeField;
        private readonly DropdownField scenarioField;
        private readonly Label statusLabel;
        private readonly Label timerLabel;
        private readonly Label timeoutLabel;
        private readonly Button primaryButton;
        private readonly Button cancelButton;

        public MatchmakingView(VisualTreeAsset asset) : base(asset)
        {
            this.modeField = this.Root.Q<DropdownField>("mm-mode");
            this.scenarioField = this.Root.Q<DropdownField>("mm-scenario");
            this.statusLabel = this.Root.Q<Label>("mm-status");
            this.timerLabel = this.Root.Q<Label>("mm-timer");
            this.timeoutLabel = this.Root.Q<Label>("mm-timeout");
            this.primaryButton = this.Root.Q<Button>("mm-primary");
            this.cancelButton = this.Root.Q<Button>("mm-cancel");
        }

        protected override void OnBind(MatchmakingViewModel vm, ViewBindings b)
        {
            // The choices go in before the two-way value binding, so the field can show its initial value.
            this.modeField.choices = new List<string>(vm.ModeChoices);
            this.scenarioField.choices = new List<string>(vm.ScenarioChoices);
            b.Value(this.modeField, nameof(MatchmakingViewModel.SelectedMode));
            b.Value(this.scenarioField, nameof(MatchmakingViewModel.SelectedScenario));
            b.Enabled(this.modeField, nameof(MatchmakingViewModel.ControlsEnabled));
            b.Enabled(this.scenarioField, nameof(MatchmakingViewModel.ControlsEnabled));

            b.Text(this.statusLabel, nameof(MatchmakingViewModel.StatusText));
            this.StatusClass(b, vm, BusyClass, MatchmakingStatusStyle.Busy);
            this.StatusClass(b, vm, OkClass, MatchmakingStatusStyle.Ok);
            this.StatusClass(b, vm, WarnClass, MatchmakingStatusStyle.Warn);
            this.StatusClass(b, vm, ErrorClass, MatchmakingStatusStyle.Error);

            b.Text(this.timerLabel, nameof(MatchmakingViewModel.TimerText));
            b.Text(this.timeoutLabel, nameof(MatchmakingViewModel.TimeoutText));
            b.ClassToggle(this.timerLabel, HiddenClass, vm, nameof(MatchmakingViewModel.HasTicket), () => !vm.HasTicket);
            b.ClassToggle(this.timeoutLabel, HiddenClass, vm, nameof(MatchmakingViewModel.HasTicket), () => !vm.HasTicket);

            b.Text(this.primaryButton, nameof(MatchmakingViewModel.PrimaryText));
            b.ClassToggle(this.primaryButton, HiddenClass, vm, nameof(MatchmakingViewModel.PrimaryHidden), () => vm.PrimaryHidden);
            b.Command(this.primaryButton, vm.Primary);

            b.ClassToggle(this.cancelButton, HiddenClass, vm, nameof(MatchmakingViewModel.CancelHidden), () => vm.CancelHidden);
            b.Command(this.cancelButton, vm.Cancel);
        }

        private void StatusClass(ViewBindings b, MatchmakingViewModel vm, string className, MatchmakingStatusStyle style)
        {
            b.ClassToggle(this.statusLabel, className, vm, nameof(MatchmakingViewModel.StatusStyle), () => vm.StatusStyle == style);
        }
    }
}

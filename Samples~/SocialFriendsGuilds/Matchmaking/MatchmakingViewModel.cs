namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Threading;
    using Cuvara.UIToolkit.Flow;
    using Cuvara.UIToolkit.ViewModel;
    using Cysharp.Threading.Tasks;
    using Unity.Properties;

    /// <summary>How the status line is coloured.</summary>
    public enum MatchmakingStatusStyle
    {
        None,
        Busy,
        Ok,
        Warn,
        Error,
    }

    /// <summary>
    /// The matchmaking queue as state and commands: mode, Queue, the search timer, Cancel, and the matched and
    /// timed-out outcomes.
    /// </summary>
    /// <remarks>
    /// <para>It knows the queue only as <see cref="IMatchmakingSource"/>. The sample-only outcome choice is fed by
    /// <see cref="IMatchmakingSampleControls"/> and can be deleted from the UXML without touching the rest.</para>
    ///
    /// <para>Every property below is derived from the last <see cref="MatchmakingState"/> by
    /// <see cref="Render"/>, so the view only binds to them.</para>
    /// </remarks>
    public sealed class MatchmakingViewModel : BindableViewModel
    {
        private readonly IMatchmakingSource source;
        private readonly IMatchmakingSampleControls sample;
        private readonly ISocialToasts toasts;
        private readonly List<string> modeLabels = new();
        private readonly List<string> scenarioLabels;

        private MatchmakingStatus lastStatus = MatchmakingStatus.Idle;
        private bool active;
        private bool cancelling;
        private bool isStarted;

        // Cancel was pressed while the queue request was still in flight: there is no ticket to cancel yet,
        // so the cancel is sent as soon as the ticket arrives.
        private bool cancelWhenTicketArrives;

        private string selectedMode;
        private string selectedScenario;
        private string statusText = "Not in queue";
        private MatchmakingStatusStyle statusStyle = MatchmakingStatusStyle.None;
        private string timerText = "00:00";
        private string timeoutText = "times out at 00:00";
        private bool hasTicket;
        private string primaryText = "Queue";
        private bool primaryHidden;
        private bool cancelHidden = true;
        private bool controlsEnabled = true;

        public MatchmakingViewModel(IMatchmakingSource source, IMatchmakingSampleControls sample, ISocialToasts toasts)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.sample = sample ?? throw new ArgumentNullException(nameof(sample));
            this.toasts = toasts ?? throw new ArgumentNullException(nameof(toasts));

            foreach (var mode in MatchmakingMode.All) this.modeLabels.Add(mode.Label);
            this.scenarioLabels = new List<string>(sample.ScenarioLabels);
            this.selectedMode = this.modeLabels[0];
            this.selectedScenario = this.ScenarioLabelAt(sample.ScenarioIndex);

            this.Primary = new UICommand(this.OnPrimary, () => !this.active);
            this.Cancel = new UICommand(this.OnCancel, () => this.active && !this.cancelling);
        }

        public string Title => "Matchmaking";

        /// <summary>The dropdown choices, one label per mode.</summary>
        public IReadOnlyList<string> ModeChoices => this.modeLabels;

        /// <summary>The dropdown choices of the sample-only outcome.</summary>
        public IReadOnlyList<string> ScenarioChoices => this.scenarioLabels;

        /// <summary>The chosen mode label. Two-way: the view writes the player's choice.</summary>
        [CreateProperty]
        public string SelectedMode
        {
            get => this.selectedMode;
            set => this.Set(ref this.selectedMode, value);
        }

        /// <summary>The chosen fake-server outcome label. Two-way; writing it tells the sample controls.</summary>
        [CreateProperty]
        public string SelectedScenario
        {
            get => this.selectedScenario;
            set
            {
                if (!this.Set(ref this.selectedScenario, value)) return;

                var index = this.scenarioLabels.IndexOf(value);
                if (index >= 0) this.sample.ScenarioIndex = index;
            }
        }

        [CreateProperty]
        public string StatusText => this.statusText;

        [CreateProperty]
        public MatchmakingStatusStyle StatusStyle => this.statusStyle;

        [CreateProperty]
        public string TimerText => this.timerText;

        [CreateProperty]
        public string TimeoutText => this.timeoutText;

        /// <summary>True while a ticket exists: the timer and the timeout are shown only then.</summary>
        [CreateProperty]
        public bool HasTicket => this.hasTicket;

        [CreateProperty]
        public string PrimaryText => this.primaryText;

        /// <summary>The primary button is hidden while a ticket is held, because Cancel takes its place.</summary>
        [CreateProperty]
        public bool PrimaryHidden => this.primaryHidden;

        [CreateProperty]
        public bool CancelHidden => this.cancelHidden;

        /// <summary>The mode and outcome dropdowns are disabled while a request or ticket is active.</summary>
        [CreateProperty]
        public bool ControlsEnabled => this.controlsEnabled;

        /// <summary>Queue, Queue again or OK, depending on the status. Disabled while a request is in flight.</summary>
        public UICommand Primary { get; }

        public UICommand Cancel { get; }

        /// <summary>Subscribes to the source and renders what it holds now. The subscription ends with <paramref name="subscriptions"/>.</summary>
        public void Start(ScreenSubscriptions subscriptions, CancellationToken cancellationToken)
        {
            this.cancelWhenTicketArrives = false;
            this.lastStatus = this.source.State.Status;

            this.source.StateChanged += this.OnStateChanged;
            subscriptions.AddAction(() => this.source.StateChanged -= this.OnStateChanged);

            this.isStarted = true;
            this.Render(this.source.State);
        }

        private string ScenarioLabelAt(int index) =>
            index >= 0 && index < this.scenarioLabels.Count ? this.scenarioLabels[index] : string.Empty;

        private void OnStateChanged(MatchmakingState state)
        {
            var status = state.Status;

            // Feedback fires once, on entering the status, not on every one-second tick.
            if (status != this.lastStatus)
            {
                if (status == MatchmakingStatus.Error) this.toasts.Show("Cannot queue: " + state.Error);
                else if (status == MatchmakingStatus.TimedOut) this.toasts.Show("Matchmaking timed out. No match was found.");
            }

            this.lastStatus = status;
            this.Render(state);
        }

        private void OnPrimary()
        {
            var state = this.source.State;

            switch (state.Status)
            {
                case MatchmakingStatus.Matched:
                    this.source.Dismiss();
                    break;
                case MatchmakingStatus.Idle:
                case MatchmakingStatus.TimedOut:
                case MatchmakingStatus.Error:
                    this.QueueAsync(this.ChosenMode(state)).Forget();
                    break;
            }
        }

        private void OnCancel()
        {
            var state = this.source.State;

            if (state.Status == MatchmakingStatus.Queuing)
            {
                this.cancelWhenTicketArrives = true;
                this.Render(state);
            }
            else if (state.Status == MatchmakingStatus.Searching)
            {
                this.CancelTicketAsync(state.TicketId).Forget();
            }
        }

        private MatchmakingMode ChosenMode(MatchmakingState state)
        {
            var index = this.modeLabels.IndexOf(this.selectedMode);
            if (index >= 0 && index < MatchmakingMode.All.Count) return MatchmakingMode.All[index];

            return state.Mode ?? MatchmakingMode.All[0];
        }

        private async UniTaskVoid QueueAsync(MatchmakingMode mode)
        {
            this.cancelWhenTicketArrives = false;

            var result = await this.source.Queue(mode);

            if (!result.Ok)
            {
                // A refusal reaches the viewer as the Error state's toast. A rejected call that left the
                // state alone (for example "already in a queue") has no state change, so toast it here.
                this.cancelWhenTicketArrives = false;
                if (this.source.State.Status != MatchmakingStatus.Error) this.toasts.Show("Cannot queue: " + result.Error);
                return;
            }

            if (!this.cancelWhenTicketArrives) return;

            this.cancelWhenTicketArrives = false;
            await this.CancelTicketInternalAsync(result.TicketId);
        }

        private async UniTaskVoid CancelTicketAsync(string ticketId) => await this.CancelTicketInternalAsync(ticketId);

        private async UniTask CancelTicketInternalAsync(string ticketId)
        {
            var result = await this.source.Cancel(ticketId);
            if (!result.Ok) this.toasts.Show("Cannot cancel: " + result.Error);
        }

        private void Render(MatchmakingState state)
        {
            if (!this.isStarted) return;

            var status = state.Status;
            this.active = status == MatchmakingStatus.Queuing || status == MatchmakingStatus.Searching || status == MatchmakingStatus.Cancelling;
            this.cancelling = status == MatchmakingStatus.Cancelling
                || (this.cancelWhenTicketArrives && (status == MatchmakingStatus.Queuing || status == MatchmakingStatus.Searching));

            this.Set(ref this.controlsEnabled, !this.active, nameof(this.ControlsEnabled));

            switch (status)
            {
                case MatchmakingStatus.Queuing:
                    this.SetStatus(this.cancelling ? "Cancelling..." : "Contacting matchmaker...", MatchmakingStatusStyle.Busy);
                    break;
                case MatchmakingStatus.Searching:
                    this.SetStatus(this.cancelling ? "Cancelling..." : "Searching for a match...", MatchmakingStatusStyle.Busy);
                    break;
                case MatchmakingStatus.Cancelling:
                    this.SetStatus("Cancelling...", MatchmakingStatusStyle.Busy);
                    break;
                case MatchmakingStatus.Matched:
                    this.SetStatus("Match found. Match id: " + state.MatchId, MatchmakingStatusStyle.Ok);
                    break;
                case MatchmakingStatus.TimedOut:
                    this.SetStatus("Timed out after " + FormatClock(state.TimeoutSeconds) + ". No match found.", MatchmakingStatusStyle.Warn);
                    break;
                case MatchmakingStatus.Error:
                    this.SetStatus(state.Error, MatchmakingStatusStyle.Error);
                    break;
                default:
                    this.SetStatus("Not in queue", MatchmakingStatusStyle.None);
                    break;
            }

            // The timer runs only while a ticket exists.
            this.Set(ref this.hasTicket, status == MatchmakingStatus.Searching || status == MatchmakingStatus.Cancelling, nameof(this.HasTicket));
            this.Set(ref this.timerText, FormatClock(state.ElapsedSeconds), nameof(this.TimerText));
            this.Set(ref this.timeoutText, "times out at " + FormatClock(state.TimeoutSeconds), nameof(this.TimeoutText));

            // Primary: Queue, Queue again or OK; hidden while a ticket is held because Cancel takes its place.
            this.Set(ref this.primaryHidden, status == MatchmakingStatus.Searching, nameof(this.PrimaryHidden));
            this.Set(ref this.primaryText, status switch
            {
                MatchmakingStatus.Matched => "OK",
                MatchmakingStatus.TimedOut => "Queue again",
                _ => "Queue",
            }, nameof(this.PrimaryText));

            // Cancel: visible while a ticket is held or requested; disabled once a cancel is on its way.
            this.Set(ref this.cancelHidden, !this.active, nameof(this.CancelHidden));

            this.Primary.RaiseCanExecuteChanged();
            this.Cancel.RaiseCanExecuteChanged();
        }

        private void SetStatus(string text, MatchmakingStatusStyle style)
        {
            this.Set(ref this.statusText, text, nameof(this.StatusText));
            this.Set(ref this.statusStyle, style, nameof(this.StatusStyle));
        }

        private static string FormatClock(double seconds)
        {
            var total = seconds < 0 ? 0 : (int)seconds;
            return (total / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (total % 60).ToString("00", CultureInfo.InvariantCulture);
        }
    }
}

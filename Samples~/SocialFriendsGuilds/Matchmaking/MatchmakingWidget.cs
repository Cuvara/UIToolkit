namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System.Collections.Generic;
    using System.Globalization;
    using Cysharp.Threading.Tasks;
    using UnityEngine.UIElements;

    /// <summary>
    /// The matchmaking queue as a compact dock bar: mode, Queue, the search timer, Cancel, and the matched and
    /// timed-out outcomes.
    /// </summary>
    /// <remarks>
    /// <para>It knows the queue only as <see cref="IMatchmakingSource"/>. The sample-only outcome row is fed by
    /// <see cref="IMatchmakingSampleControls"/> and can be deleted from the UXML without touching the rest.</para>
    ///
    /// <para>The widget is a singleton that outlives its UI: <see cref="Dispose"/> detaches the elements and the
    /// subscription, and the next <see cref="Attach"/> renders whatever the source holds by then.</para>
    /// </remarks>
    public sealed class MatchmakingWidget : ISocialPanel
    {
        /// <summary>The key of the widget's UXML under <c>Resources</c>.</summary>
        public const string Key = "SocialFriendsGuilds/Matchmaking/MatchmakingWidget";

        private const string HiddenClass = "cuvara-social-mm--hidden";
        private const string BusyClass = "cuvara-social-mm-status--busy";
        private const string OkClass = "cuvara-social-mm-status--ok";
        private const string WarnClass = "cuvara-social-mm-status--warn";
        private const string ErrorClass = "cuvara-social-mm-status--error";

        private readonly IMatchmakingSource source;
        private readonly IMatchmakingSampleControls sample;
        private readonly ISocialToasts toasts;

        private DropdownField modeField;
        private DropdownField scenarioField;
        private Label statusLabel;
        private Label timerLabel;
        private Label timeoutLabel;
        private Button primaryButton;
        private Button cancelButton;
        private MatchmakingStatus lastStatus = MatchmakingStatus.Idle;

        // Cancel was pressed while the queue request was still in flight: there is no ticket to cancel yet,
        // so the cancel is sent as soon as the ticket arrives.
        private bool cancelWhenTicketArrives;

        public MatchmakingWidget(IMatchmakingSource source, IMatchmakingSampleControls sample, ISocialToasts toasts)
        {
            this.source = source;
            this.sample = sample;
            this.toasts = toasts;
        }

        public string Title => "Matchmaking";

        public int Order => 0;

        public SocialPanelSlot Slot => SocialPanelSlot.Dock;

        public string UxmlKey => Key;

        public void Attach(VisualElement root)
        {
            this.Detach();

            this.modeField = root.Q<DropdownField>("mm-mode");
            this.scenarioField = root.Q<DropdownField>("mm-scenario");
            this.statusLabel = root.Q<Label>("mm-status");
            this.timerLabel = root.Q<Label>("mm-timer");
            this.timeoutLabel = root.Q<Label>("mm-timeout");
            this.primaryButton = root.Q<Button>("mm-primary");
            this.cancelButton = root.Q<Button>("mm-cancel");

            var modes = new List<string>();
            foreach (var mode in MatchmakingMode.All) modes.Add(mode.Label);
            this.modeField.choices = modes;
            this.modeField.index = 0;

            this.scenarioField.choices = new List<string>(this.sample.ScenarioLabels);
            this.scenarioField.index = this.sample.ScenarioIndex;
            this.scenarioField.RegisterValueChangedCallback(this.OnScenarioChanged);

            this.primaryButton.clicked += this.OnPrimaryClicked;
            this.cancelButton.clicked += this.OnCancelClicked;
            this.source.StateChanged += this.OnStateChanged;

            this.lastStatus = this.source.State.Status;
            this.Render(this.source.State);
        }

        public void Dispose() => this.Detach();

        private void Detach()
        {
            this.source.StateChanged -= this.OnStateChanged;

            if (this.primaryButton != null) this.primaryButton.clicked -= this.OnPrimaryClicked;
            if (this.cancelButton != null) this.cancelButton.clicked -= this.OnCancelClicked;
            this.scenarioField?.UnregisterValueChangedCallback(this.OnScenarioChanged);

            this.modeField = null;
            this.scenarioField = null;
            this.statusLabel = null;
            this.timerLabel = null;
            this.timeoutLabel = null;
            this.primaryButton = null;
            this.cancelButton = null;
        }

        private void OnScenarioChanged(ChangeEvent<string> evt) => this.sample.ScenarioIndex = this.scenarioField.index;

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

        private void OnPrimaryClicked()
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
                    this.QueueAsync(this.SelectedMode(state)).Forget();
                    break;
            }
        }

        private void OnCancelClicked()
        {
            var state = this.source.State;

            if (state.Status == MatchmakingStatus.Queuing)
            {
                this.cancelWhenTicketArrives = true;
                this.Render(state);
            }
            else if (state.Status == MatchmakingStatus.Searching)
            {
                this.CancelAsync(state.TicketId).Forget();
            }
        }

        private MatchmakingMode SelectedMode(MatchmakingState state)
        {
            var index = this.modeField != null ? this.modeField.index : -1;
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
            await this.CancelTicketAsync(result.TicketId);
        }

        private async UniTaskVoid CancelAsync(string ticketId) => await this.CancelTicketAsync(ticketId);

        private async UniTask CancelTicketAsync(string ticketId)
        {
            var result = await this.source.Cancel(ticketId);
            if (!result.Ok) this.toasts.Show("Cannot cancel: " + result.Error);
        }

        private void Render(MatchmakingState state)
        {
            if (this.statusLabel == null) return;

            var status = state.Status;
            var active = status == MatchmakingStatus.Queuing || status == MatchmakingStatus.Searching || status == MatchmakingStatus.Cancelling;
            var cancelling = status == MatchmakingStatus.Cancelling
                || (this.cancelWhenTicketArrives && (status == MatchmakingStatus.Queuing || status == MatchmakingStatus.Searching));

            this.modeField.SetEnabled(!active);
            this.scenarioField.SetEnabled(!active);

            switch (status)
            {
                case MatchmakingStatus.Queuing:
                    this.SetStatus(cancelling ? "Cancelling..." : "Contacting matchmaker...", BusyClass);
                    break;
                case MatchmakingStatus.Searching:
                    this.SetStatus(cancelling ? "Cancelling..." : "Searching for a match...", BusyClass);
                    break;
                case MatchmakingStatus.Cancelling:
                    this.SetStatus("Cancelling...", BusyClass);
                    break;
                case MatchmakingStatus.Matched:
                    this.SetStatus("Match found. Match id: " + state.MatchId, OkClass);
                    break;
                case MatchmakingStatus.TimedOut:
                    this.SetStatus("Timed out after " + FormatClock(state.TimeoutSeconds) + ". No match found.", WarnClass);
                    break;
                case MatchmakingStatus.Error:
                    this.SetStatus(state.Error, ErrorClass);
                    break;
                default:
                    this.SetStatus("Not in queue", null);
                    break;
            }

            // The timer runs only while a ticket exists.
            var hasTicket = status == MatchmakingStatus.Searching || status == MatchmakingStatus.Cancelling;
            this.timerLabel.text = FormatClock(state.ElapsedSeconds);
            this.timeoutLabel.text = "times out at " + FormatClock(state.TimeoutSeconds);
            this.timerLabel.EnableInClassList(HiddenClass, !hasTicket);
            this.timeoutLabel.EnableInClassList(HiddenClass, !hasTicket);

            // Primary: Queue, Queue again or OK. Disabled while a request is in flight so it cannot be pressed twice,
            // hidden while a ticket is held because Cancel takes its place.
            this.primaryButton.EnableInClassList(HiddenClass, status == MatchmakingStatus.Searching);
            this.primaryButton.SetEnabled(!active);
            this.primaryButton.text = status switch
            {
                MatchmakingStatus.Matched => "OK",
                MatchmakingStatus.TimedOut => "Queue again",
                _ => "Queue",
            };

            // Cancel: visible while a ticket is held or requested; disabled once a cancel is on its way.
            this.cancelButton.EnableInClassList(HiddenClass, !active);
            this.cancelButton.SetEnabled(active && !cancelling);
        }

        private void SetStatus(string text, string styleClass)
        {
            this.statusLabel.text = text;
            this.statusLabel.EnableInClassList(BusyClass, styleClass == BusyClass);
            this.statusLabel.EnableInClassList(OkClass, styleClass == OkClass);
            this.statusLabel.EnableInClassList(WarnClass, styleClass == WarnClass);
            this.statusLabel.EnableInClassList(ErrorClass, styleClass == ErrorClass);
        }

        private static string FormatClock(double seconds)
        {
            var total = seconds < 0 ? 0 : (int)seconds;
            return (total / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (total % 60).ToString("00", CultureInfo.InvariantCulture);
        }
    }
}

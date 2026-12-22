namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Cysharp.Threading.Tasks;
    using global::VContainer.Unity;
    using UnityEngine;

    /// <summary>
    /// An in-memory <see cref="IMatchmakingSource"/>: a ticket that matches, times out or is refused on a timer.
    /// No network, no backend.
    /// </summary>
    /// <remarks>
    /// <para>It is an <see cref="ITickable"/> so VContainer's player loop drives the clock. Replace the registration
    /// with a source over your own matchmaker and the widget does not change.</para>
    ///
    /// <para>It models the server rules of a ticket: a solo player or the party leader queues, a non-leader party
    /// member is refused, the client may cancel a held ticket, and the server drops a ticket after
    /// <see cref="DefaultTimeoutSeconds"/> and pushes a timeout. The viewer picks the outcome of the next ticket
    /// through <see cref="IMatchmakingSampleControls"/>.</para>
    /// </remarks>
    public sealed class FakeMatchmakingSource : IMatchmakingSource, IMatchmakingSampleControls, ITickable
    {
        /// <summary>The refusal a non-leader party member gets.</summary>
        public const string NotLeaderError = "only the party leader can queue";

        private const int ScenarioMatch = 0;
        private const int ScenarioTimeOut = 1;
        private const int ScenarioNeverMatch = 2;
        private const int ScenarioPartyMember = 3;

        private MatchmakingState state = MatchmakingState.Idle;
        private int scenarioIndex;
        private int sequence;
        private double ticketStart;
        private double matchAt = double.PositiveInfinity;
        private int lastWholeSecond = -1;

        /// <summary>Seconds a queue request takes to reach the fake server.</summary>
        public double QueueLatencySeconds { get; set; } = 0.6;

        /// <summary>Seconds a cancel request takes.</summary>
        public double CancelLatencySeconds { get; set; } = 0.4;

        /// <summary>Search time after which the "match" scenario finds a match.</summary>
        public double MatchAfterSeconds { get; set; } = 8.0;

        /// <summary>Server timeout of the "time out" scenario.</summary>
        public double TimeOutAfterSeconds { get; set; } = 12.0;

        /// <summary>Server timeout of every other scenario.</summary>
        public double DefaultTimeoutSeconds { get; set; } = 30.0;

        public event Action<MatchmakingState> StateChanged;

        public MatchmakingState State => this.state;

        public IReadOnlyList<string> ScenarioLabels => new[]
        {
            $"Match after {Format(this.MatchAfterSeconds)} s",
            $"Time out after {Format(this.TimeOutAfterSeconds)} s",
            $"Never match (timeout {Format(this.DefaultTimeoutSeconds)} s)",
            "Party member (refused)",
        };

        public int ScenarioIndex
        {
            get => this.scenarioIndex;
            set => this.scenarioIndex = Mathf.Clamp(value, 0, ScenarioPartyMember);
        }

        private static double Now => Time.realtimeSinceStartupAsDouble;

        public async UniTask<MatchmakingResult> Queue(MatchmakingMode mode)
        {
            if (mode == null) return MatchmakingResult.Fail("choose a mode first");

            var status = this.state.Status;
            if (status == MatchmakingStatus.Queuing || status == MatchmakingStatus.Searching || status == MatchmakingStatus.Cancelling)
                return MatchmakingResult.Fail("already in a queue");

            var scenario = this.scenarioIndex;
            this.Set(new MatchmakingState(MatchmakingStatus.Queuing, mode));

            await UniTask.Delay(TimeSpan.FromSeconds(this.QueueLatencySeconds), ignoreTimeScale: true);

            if (scenario == ScenarioPartyMember)
            {
                this.Set(new MatchmakingState(MatchmakingStatus.Error, mode, error: NotLeaderError));
                return MatchmakingResult.Fail(NotLeaderError);
            }

            this.sequence++;
            var ticketId = "ticket-" + this.sequence.ToString("0000", CultureInfo.InvariantCulture);
            var timeout = scenario == ScenarioTimeOut ? this.TimeOutAfterSeconds : this.DefaultTimeoutSeconds;

            this.ticketStart = Now;
            this.matchAt = scenario == ScenarioMatch ? this.MatchAfterSeconds : double.PositiveInfinity;
            this.lastWholeSecond = 0;

            this.Set(new MatchmakingState(MatchmakingStatus.Searching, mode, ticketId, 0, timeout));
            return MatchmakingResult.Success(ticketId);
        }

        public async UniTask<MatchmakingResult> Cancel(string ticketId)
        {
            var held = this.state;

            if (held.Status == MatchmakingStatus.Cancelling) return MatchmakingResult.Fail("cancel already in progress");

            // The ticket matched or timed out while the cancel was on its way: the server keeps its answer.
            if (held.Status != MatchmakingStatus.Searching || held.TicketId != ticketId)
                return MatchmakingResult.Fail("ticket is no longer queued");

            this.Set(new MatchmakingState(MatchmakingStatus.Cancelling, held.Mode, held.TicketId, Now - this.ticketStart, held.TimeoutSeconds));

            await UniTask.Delay(TimeSpan.FromSeconds(this.CancelLatencySeconds), ignoreTimeScale: true);

            this.Set(MatchmakingState.Idle);
            return MatchmakingResult.Success(ticketId);
        }

        public void Dismiss()
        {
            var status = this.state.Status;
            if (status == MatchmakingStatus.Matched || status == MatchmakingStatus.TimedOut || status == MatchmakingStatus.Error)
                this.Set(MatchmakingState.Idle);
        }

        public void Tick()
        {
            if (this.state.Status != MatchmakingStatus.Searching) return;

            var held = this.state;
            var elapsed = Now - this.ticketStart;

            if (elapsed >= this.matchAt)
            {
                var matchId = "match-" + this.sequence.ToString("0000", CultureInfo.InvariantCulture);
                this.Set(new MatchmakingState(MatchmakingStatus.Matched, held.Mode, held.TicketId, elapsed, held.TimeoutSeconds, matchId));
                return;
            }

            if (elapsed >= held.TimeoutSeconds)
            {
                this.Set(new MatchmakingState(MatchmakingStatus.TimedOut, held.Mode, held.TicketId, held.TimeoutSeconds, held.TimeoutSeconds));
                return;
            }

            var whole = (int)elapsed;
            if (whole == this.lastWholeSecond) return;

            this.lastWholeSecond = whole;
            this.Set(new MatchmakingState(MatchmakingStatus.Searching, held.Mode, held.TicketId, elapsed, held.TimeoutSeconds));
        }

        private static string Format(double seconds) => seconds.ToString("0.#", CultureInfo.InvariantCulture);

        private void Set(MatchmakingState next)
        {
            this.state = next;
            this.StateChanged?.Invoke(next);
        }
    }
}

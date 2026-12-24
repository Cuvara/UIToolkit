namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests
{
    using System;
    using System.Collections.Generic;
    using Cysharp.Threading.Tasks;

    /// <summary>
    /// An <see cref="IMatchmakingSource"/> over a matchmaking service: the piece a game writes to put its own
    /// matchmaker behind the sample's widget. Here the service is the fake, so a test replaces the sample's
    /// <c>FakeMatchmakingSource</c> without touching the widget.
    /// </summary>
    /// <remarks>
    /// <para>The sample's status model is richer than the service's three states, so the adapter keeps its own
    /// <see cref="MatchmakingState"/> and maps the service onto it:</para>
    /// <list type="bullet">
    /// <item><description>Queue: Queuing, then Searching with the ticket, or Error when the service throws.</description></item>
    /// <item><description>Cancel (the player's own): Cancelling, then Idle.</description></item>
    /// <item><description>MatchFound: Matched with the match id.</description></item>
    /// <item><description>TicketTimedOut: TimedOut. The sample's TimedOut state carries no reason, so the
    /// service reason (expired, party_changed) is not shown.</description></item>
    /// <item><description>MatchCancelled: the sample has no cancelled status and Idle carries no text, so the
    /// adapter uses Error with the reason in its message. The widget then shows the reason, offers Queue again,
    /// and its toast reads "Cannot queue: ..." (a limit of the sample).</description></item>
    /// </list>
    /// <para>A real service has no search clock or timeout, so <see cref="TimeoutSeconds"/> is a display value
    /// and the elapsed time stays 0: the adapter is not ticked. The service completes inline, so each await below
    /// continues synchronously.</para>
    /// <para>It also implements <see cref="IMatchmakingSampleControls"/> as a no-op: the sample-only outcome row has
    /// one label and ignores changes, because the test drives the outcome through the service.</para>
    /// </remarks>
    public sealed class FakeMatchmakingServiceSource : IMatchmakingSource, IMatchmakingSampleControls, IDisposable
    {
        /// <summary>The single label of the sample-only outcome row.</summary>
        public const string ScenarioLabel = "Driven by the test";

        private static readonly IReadOnlyList<string> Labels = new[] { ScenarioLabel };

        private readonly FakeMatchmakingService service;
        private MatchmakingState state = MatchmakingState.Idle;

        public FakeMatchmakingServiceSource(FakeMatchmakingService service)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));

            this.service.MatchFound += this.OnMatchFound;
            this.service.TicketTimedOut += this.OnTicketTimedOut;
            this.service.MatchCancelled += this.OnMatchCancelled;
        }

        /// <summary>The timeout the widget displays for a held ticket.</summary>
        public double TimeoutSeconds { get; set; } = 30.0;

        public event Action<MatchmakingState> StateChanged;

        public MatchmakingState State => this.state;

        public IReadOnlyList<string> ScenarioLabels => Labels;

        public int ScenarioIndex
        {
            get => 0;
            set { }
        }

        public void Dispose()
        {
            this.service.MatchFound -= this.OnMatchFound;
            this.service.TicketTimedOut -= this.OnTicketTimedOut;
            this.service.MatchCancelled -= this.OnMatchCancelled;
        }

        public async UniTask<MatchmakingResult> Queue(MatchmakingMode mode)
        {
            if (mode == null) return MatchmakingResult.Fail("choose a mode first");

            var status = this.state.Status;
            if (status == MatchmakingStatus.Queuing || status == MatchmakingStatus.Searching || status == MatchmakingStatus.Cancelling)
                return MatchmakingResult.Fail("already in a queue");

            this.Set(new MatchmakingState(MatchmakingStatus.Queuing, mode));

            FakeMatchmakingTicket ticket;

            try
            {
                ticket = await this.service.QueueAsync(mode.Id);
            }
            catch (FakeMatchmakingException error)
            {
                this.Set(new MatchmakingState(MatchmakingStatus.Error, mode, error: error.Message));
                return MatchmakingResult.Fail(error.Message);
            }

            this.Set(new MatchmakingState(MatchmakingStatus.Searching, mode, ticket.TicketId, 0, this.TimeoutSeconds));
            return MatchmakingResult.Success(ticket.TicketId);
        }

        public async UniTask<MatchmakingResult> Cancel(string ticketId)
        {
            var held = this.state;

            if (held.Status == MatchmakingStatus.Cancelling) return MatchmakingResult.Fail("cancel already in progress");

            if (held.Status != MatchmakingStatus.Searching || held.TicketId != ticketId)
                return MatchmakingResult.Fail("ticket is no longer queued");

            this.Set(new MatchmakingState(MatchmakingStatus.Cancelling, held.Mode, held.TicketId, 0, held.TimeoutSeconds));

            try
            {
                await this.service.CancelAsync();
            }
            catch (FakeMatchmakingException error)
            {
                // The service kept the ticket: the player is still searching.
                this.Set(held);
                return MatchmakingResult.Fail(error.Message);
            }

            this.Set(MatchmakingState.Idle);
            return MatchmakingResult.Success(ticketId);
        }

        public void Dismiss()
        {
            var status = this.state.Status;
            if (status == MatchmakingStatus.Matched || status == MatchmakingStatus.TimedOut || status == MatchmakingStatus.Error)
                this.Set(MatchmakingState.Idle);
        }

        private void OnMatchFound(FakeMatchFound match)
        {
            var held = this.state;

            this.Set(new MatchmakingState(MatchmakingStatus.Matched, held.Mode, held.TicketId, 0, held.TimeoutSeconds, match.MatchId));
        }

        private void OnTicketTimedOut(FakeMatchTimeout timeout)
        {
            var held = this.state;

            this.Set(new MatchmakingState(MatchmakingStatus.TimedOut, held.Mode, held.TicketId, this.TimeoutSeconds, this.TimeoutSeconds));
        }

        private void OnMatchCancelled(FakeMatchCancelled cancelled)
        {
            var held = this.state;

            this.Set(new MatchmakingState(MatchmakingStatus.Error, held.Mode, error: "Match cancelled by the server: " + cancelled.Reason));
        }

        private void Set(MatchmakingState next)
        {
            this.state = next;
            this.StateChanged?.Invoke(next);
        }
    }
}

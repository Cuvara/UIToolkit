namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds
{
    using System;
    using System.Collections.Generic;
    using Cysharp.Threading.Tasks;

    // -------------------------------------------------------------------------------------
    // The matchmaking contract the widget is written against. Everything the sample fakes lives
    // behind IMatchmakingSource; nothing in MatchmakingWidget changes when a real backend
    // (a Nakama matchmaker ticket, a gateway queue) replaces the fake.
    // -------------------------------------------------------------------------------------

    /// <summary>One queue the player can join. <see cref="Id"/> is what a backend would receive.</summary>
    public sealed class MatchmakingMode
    {
        public MatchmakingMode(string id, string label)
        {
            this.Id = id;
            this.Label = label;
        }

        public string Id { get; }

        public string Label { get; }

        /// <summary>The modes the sample offers, in dropdown order.</summary>
        public static IReadOnlyList<MatchmakingMode> All { get; } = new[]
        {
            new MatchmakingMode("dungeon_2_4", "Dungeon 2-4"),
            new MatchmakingMode("arena_2v2", "Arena 2v2"),
        };
    }

    /// <summary>Where a player is in the queue lifecycle.</summary>
    public enum MatchmakingStatus
    {
        /// <summary>No ticket.</summary>
        Idle,

        /// <summary>A queue request is in flight. No ticket yet.</summary>
        Queuing,

        /// <summary>A ticket is held and the server is looking for a match.</summary>
        Searching,

        /// <summary>The server found a match. <see cref="MatchmakingState.MatchId"/> is set.</summary>
        Matched,

        /// <summary>The server timed the ticket out (the matchmaker_timeout notification).</summary>
        TimedOut,

        /// <summary>A cancel request is in flight.</summary>
        Cancelling,

        /// <summary>A queue request was refused. <see cref="MatchmakingState.Error"/> is set.</summary>
        Error,
    }

    /// <summary>An immutable snapshot of the queue. Fields that do not apply to a status are null or zero.</summary>
    public readonly struct MatchmakingState
    {
        public MatchmakingState(
            MatchmakingStatus status,
            MatchmakingMode mode = null,
            string ticketId = null,
            double elapsedSeconds = 0,
            double timeoutSeconds = 0,
            string matchId = null,
            string error = null)
        {
            this.Status = status;
            this.Mode = mode;
            this.TicketId = ticketId;
            this.ElapsedSeconds = elapsedSeconds;
            this.TimeoutSeconds = timeoutSeconds;
            this.MatchId = matchId;
            this.Error = error;
        }

        public MatchmakingStatus Status { get; }

        /// <summary>The mode of the current or last request.</summary>
        public MatchmakingMode Mode { get; }

        public string TicketId { get; }

        /// <summary>Seconds since the ticket arrived. Only meaningful while searching, cancelling or timed out.</summary>
        public double ElapsedSeconds { get; }

        /// <summary>Seconds after which the server drops the ticket.</summary>
        public double TimeoutSeconds { get; }

        public string MatchId { get; }

        public string Error { get; }

        public static MatchmakingState Idle => new MatchmakingState(MatchmakingStatus.Idle);
    }

    /// <summary>The outcome of a queue or cancel request.</summary>
    public readonly struct MatchmakingResult
    {
        private MatchmakingResult(bool ok, string ticketId, string error)
        {
            this.Ok = ok;
            this.TicketId = ticketId;
            this.Error = error;
        }

        public bool Ok { get; }

        /// <summary>The ticket the request created or cancelled. Null on failure.</summary>
        public string TicketId { get; }

        /// <summary>A short message fit for a toast. Null on success.</summary>
        public string Error { get; }

        public static MatchmakingResult Success(string ticketId) => new MatchmakingResult(true, ticketId, null);

        public static MatchmakingResult Fail(string error) => new MatchmakingResult(false, null, error);
    }

    /// <summary>The queue as the widget sees it.</summary>
    public interface IMatchmakingSource
    {
        /// <summary>The current snapshot.</summary>
        MatchmakingState State { get; }

        /// <summary>Raised on every status change, and once per whole second of search time while searching.</summary>
        event Action<MatchmakingState> StateChanged;

        /// <summary>
        /// Requests a ticket. A solo player or the party leader gets one; a non-leader party member is refused with
        /// "only the party leader can queue". Fails when a ticket is already held or being requested.
        /// </summary>
        UniTask<MatchmakingResult> Queue(MatchmakingMode mode);

        /// <summary>Cancels a held ticket. Fails when the ticket is no longer queued (it matched or timed out first).</summary>
        UniTask<MatchmakingResult> Cancel(string ticketId);

        /// <summary>Leaves Matched, TimedOut or Error and returns to Idle. Does nothing in any other status.</summary>
        void Dismiss();
    }

    /// <summary>Sample-only: lets the viewer choose what the fake server does with the next ticket.</summary>
    public interface IMatchmakingSampleControls
    {
        /// <summary>One label per outcome the fake can produce.</summary>
        IReadOnlyList<string> ScenarioLabels { get; }

        /// <summary>The outcome the next <see cref="IMatchmakingSource.Queue"/> uses.</summary>
        int ScenarioIndex { get; set; }
    }
}

namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using Cysharp.Threading.Tasks;

    // -------------------------------------------------------------------------------------
    // A fake matchmaking service shaped like the client matchmaking API of the Netcode package
    // (IMatchmakingService, MatchmakingState, MatchmakingTicket, MatchFound, MatchCancelled,
    // MatchmakerTimeout, SocialException, SocialErrorCode). UIToolkit is standalone, so none of
    // those types is referenced: the SHAPE is copied, the types are not. A game that uses Netcode
    // swaps FakeMatchmakingService for its IMatchmakingService and keeps the adapter.
    //
    // Everything completes synchronously, so a test needs no await and no frame to see a result.
    // -------------------------------------------------------------------------------------

    /// <summary>The local player's matchmaker state, as Netcode's <c>MatchmakingState</c>.</summary>
    public enum FakeMatchmakingState
    {
        /// <summary>No ticket is open.</summary>
        Idle = 0,

        /// <summary>A ticket is in the pool.</summary>
        Queued = 1,

        /// <summary>A match was found.</summary>
        Matched = 2,
    }

    /// <summary>An open ticket, as Netcode's <c>MatchmakingTicket</c>.</summary>
    public sealed class FakeMatchmakingTicket
    {
        public FakeMatchmakingTicket(string ticketId, string contentId, DateTime queuedAtUtc)
        {
            this.TicketId = ticketId;
            this.ContentId = contentId;
            this.QueuedAtUtc = queuedAtUtc;
        }

        public string TicketId { get; }

        public string ContentId { get; }

        public DateTime QueuedAtUtc { get; }
    }

    /// <summary>A match the matchmaker made, as Netcode's <c>MatchFound</c>.</summary>
    public sealed class FakeMatchFound
    {
        public FakeMatchFound(string matchId, string contentId, DateTime expiresAtUtc)
        {
            this.MatchId = matchId;
            this.ContentId = contentId;
            this.ExpiresAtUtc = expiresAtUtc;
        }

        public string MatchId { get; }

        public string ContentId { get; }

        public DateTime ExpiresAtUtc { get; }
    }

    /// <summary>The server cancelled a match or ticket, as Netcode's <c>MatchCancelled</c>.</summary>
    public sealed class FakeMatchCancelled
    {
        public FakeMatchCancelled(string reason)
        {
            this.Reason = reason ?? string.Empty;
        }

        public string Reason { get; }
    }

    /// <summary>The <c>reason</c> values of the match_cancelled notification, as Netcode's <c>MatchCancelReasons</c>.</summary>
    public static class FakeMatchCancelReasons
    {
        public const string PartyChanged = "party_changed";
        public const string TicketGone = "ticket_gone";
        public const string Conflict = "conflict";
    }

    /// <summary>The server timed a ticket out, as Netcode's <c>MatchmakerTimeout</c>.</summary>
    public sealed class FakeMatchTimeout
    {
        public FakeMatchTimeout(FakeMatchmakingTicket ticket, string reason)
        {
            this.Ticket = ticket;
            this.Reason = reason ?? string.Empty;
        }

        /// <summary>The ticket that was removed. May be null when the client no longer held it.</summary>
        public FakeMatchmakingTicket Ticket { get; }

        public string Reason { get; }
    }

    /// <summary>The <c>reason</c> values of the matchmaker_timeout notification, as Netcode's <c>MatchTimeoutReasons</c>.</summary>
    public static class FakeMatchTimeoutReasons
    {
        public const string Expired = "expired";
        public const string PartyChanged = "party_changed";
    }

    /// <summary>Why a matchmaking call failed, as Netcode's <c>SocialErrorCode</c>.</summary>
    public enum FakeMatchmakingErrorCode
    {
        Unknown,
        NotConnected,
        RateLimited,
        InvalidArgument,
        Refused,
        Muted,
        Banned,
        NotFound,
        Timeout,
    }

    /// <summary>Thrown by the async members of the service on failure, as Netcode's <c>SocialException</c>.</summary>
    public sealed class FakeMatchmakingException : Exception
    {
        public FakeMatchmakingException(FakeMatchmakingErrorCode code, string message) : base(message)
        {
            this.Code = code;
        }

        public FakeMatchmakingErrorCode Code { get; }
    }

    /// <summary>The members of Netcode's <c>IMatchmakingService</c> this sample uses.</summary>
    public interface IFakeMatchmakingService
    {
        FakeMatchmakingState State { get; }

        /// <summary>The open ticket while <see cref="State"/> is <see cref="FakeMatchmakingState.Queued"/>; otherwise null.</summary>
        FakeMatchmakingTicket CurrentTicket { get; }

        event Action<FakeMatchFound> MatchFound;

        event Action<FakeMatchTimeout> TicketTimedOut;

        event Action<FakeMatchCancelled> MatchCancelled;

        event Action<FakeMatchmakingState> StateChanged;

        UniTask<FakeMatchmakingTicket> QueueAsync(string contentId, CancellationToken cancellationToken = default);

        UniTask CancelAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// An in-memory service a test drives: it raises the server notifications (match found, match cancelled,
    /// ticket timed out) and makes the next queue request fail.
    /// </summary>
    /// <remarks>
    /// The event order follows Netcode: <see cref="StateChanged"/> is raised first, then the specific event, and
    /// <see cref="CurrentTicket"/> is already null when a cancel or timeout handler runs. The player's own
    /// <see cref="CancelAsync"/> raises <see cref="StateChanged"/> only, never <see cref="MatchCancelled"/>.
    /// </remarks>
    public sealed class FakeMatchmakingService : IFakeMatchmakingService
    {
        private readonly List<string> queuedContentIds = new();
        private readonly Queue<(FakeMatchmakingErrorCode Code, string Message)> queueFailures = new();
        private FakeMatchmakingState state = FakeMatchmakingState.Idle;
        private FakeMatchmakingTicket ticket;
        private int nextTicket;

        public FakeMatchmakingState State => this.state;

        public FakeMatchmakingTicket CurrentTicket => this.ticket;

        /// <summary>How many times <see cref="QueueAsync"/> was called, accepted or not.</summary>
        public int QueueCalls { get; private set; }

        /// <summary>How many times <see cref="CancelAsync"/> was called, with or without an open ticket.</summary>
        public int CancelCalls { get; private set; }

        /// <summary>The content ids of the accepted queue calls, oldest first.</summary>
        public IReadOnlyList<string> QueuedContentIds => this.queuedContentIds;

        public event Action<FakeMatchFound> MatchFound;

        public event Action<FakeMatchTimeout> TicketTimedOut;

        public event Action<FakeMatchCancelled> MatchCancelled;

        public event Action<FakeMatchmakingState> StateChanged;

        /// <summary>The next queue call throws <paramref name="code"/> with <paramref name="message"/>, once. Calls queue.</summary>
        public void FailNextQueue(FakeMatchmakingErrorCode code, string message) => this.queueFailures.Enqueue((code, message));

        /// <summary>The server found a match for the open ticket. The ticket is consumed and the state is Matched.</summary>
        public FakeMatchFound RaiseMatchFound(string matchId = "match-1")
        {
            var contentId = this.ticket != null ? this.ticket.ContentId : string.Empty;
            var match = new FakeMatchFound(matchId, contentId, DateTime.UtcNow.AddSeconds(30));

            this.ticket = null;
            this.SetState(FakeMatchmakingState.Matched);
            this.MatchFound?.Invoke(match);

            return match;
        }

        /// <summary>The server cancelled the ticket or the match. The state is Idle and no ticket is open.</summary>
        public FakeMatchCancelled RaiseMatchCancelled(string reason = FakeMatchCancelReasons.TicketGone)
        {
            var cancelled = new FakeMatchCancelled(reason);

            this.ticket = null;
            this.SetState(FakeMatchmakingState.Idle);
            this.MatchCancelled?.Invoke(cancelled);

            return cancelled;
        }

        /// <summary>The server timed the open ticket out. The state is Idle and no ticket is open.</summary>
        public FakeMatchTimeout RaiseTimeout(string reason = FakeMatchTimeoutReasons.Expired)
        {
            var timeout = new FakeMatchTimeout(this.ticket, reason);

            this.ticket = null;
            this.SetState(FakeMatchmakingState.Idle);
            this.TicketTimedOut?.Invoke(timeout);

            return timeout;
        }

        public UniTask<FakeMatchmakingTicket> QueueAsync(string contentId, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested) return UniTask.FromCanceled<FakeMatchmakingTicket>(cancellationToken);

            ++this.QueueCalls;

            if (this.queueFailures.Count > 0)
            {
                var (code, message) = this.queueFailures.Dequeue();

                return UniTask.FromException<FakeMatchmakingTicket>(new FakeMatchmakingException(code, message));
            }

            if (this.state != FakeMatchmakingState.Idle)
            {
                return UniTask.FromException<FakeMatchmakingTicket>(
                    new FakeMatchmakingException(FakeMatchmakingErrorCode.Refused, "Already in a queue."));
            }

            ++this.nextTicket;
            this.queuedContentIds.Add(contentId);
            this.ticket = new FakeMatchmakingTicket("ticket-" + this.nextTicket, contentId, DateTime.UtcNow);
            this.SetState(FakeMatchmakingState.Queued);

            return UniTask.FromResult(this.ticket);
        }

        public UniTask CancelAsync(CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested) return UniTask.FromCanceled(cancellationToken);

            ++this.CancelCalls;

            // Netcode: "Does nothing when no ticket is open."
            if (this.state != FakeMatchmakingState.Queued) return UniTask.CompletedTask;

            this.ticket = null;
            this.SetState(FakeMatchmakingState.Idle);

            return UniTask.CompletedTask;
        }

        private void SetState(FakeMatchmakingState next)
        {
            this.state = next;
            this.StateChanged?.Invoke(next);
        }
    }
}

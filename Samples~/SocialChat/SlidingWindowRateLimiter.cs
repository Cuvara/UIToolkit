namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Allows <c>limit</c> events in any window of <c>windowSeconds</c>, and says how long to wait when full.
    /// </summary>
    /// <remarks>
    /// Time is passed in, never read, so the limiter is plain C# with no Unity dependency.
    /// </remarks>
    public sealed class SlidingWindowRateLimiter
    {
        private readonly int           limit;
        private readonly double        windowSeconds;
        private readonly Queue<double> stamps = new();

        public SlidingWindowRateLimiter(int limit, double windowSeconds)
        {
            if (limit < 1) throw new ArgumentOutOfRangeException(nameof(limit));
            if (windowSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(windowSeconds));

            this.limit         = limit;
            this.windowSeconds = windowSeconds;
        }

        /// <summary>Records one event at <paramref name="now"/> if the window has room.</summary>
        /// <param name="now">A monotonic clock reading in seconds.</param>
        /// <param name="retryAfterSeconds">Zero on success; otherwise the wait until the oldest event leaves the window.</param>
        /// <returns>True when the event is allowed.</returns>
        public bool TryAcquire(double now, out double retryAfterSeconds)
        {
            while (this.stamps.Count > 0 && now - this.stamps.Peek() >= this.windowSeconds) this.stamps.Dequeue();

            if (this.stamps.Count < this.limit)
            {
                this.stamps.Enqueue(now);
                retryAfterSeconds = 0;
                return true;
            }

            retryAfterSeconds = Math.Max(0, this.stamps.Peek() + this.windowSeconds - now);
            return false;
        }
    }
}

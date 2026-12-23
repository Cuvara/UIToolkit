namespace Cuvara.UIToolkit.Samples.SocialChat.Tests
{
    using System;
    using NUnit.Framework;

    /// <summary>The sample's two plain-C# parts, tested without a scene: the rate limiter and the word filter.</summary>
    public sealed class SocialChatLogicTests
    {
        [Test]
        public void Limiter_allows_the_limit_then_reports_the_wait()
        {
            var limiter = new SlidingWindowRateLimiter(3, 10.0);

            Assert.IsTrue(limiter.TryAcquire(0.0, out var wait0));
            Assert.IsTrue(limiter.TryAcquire(1.0, out _));
            Assert.IsTrue(limiter.TryAcquire(2.0, out _));
            Assert.AreEqual(0.0, wait0);

            Assert.IsFalse(limiter.TryAcquire(3.0, out var wait));
            Assert.AreEqual(7.0, wait, 1e-9, "The oldest event leaves the window at t=10.");
        }

        [Test]
        public void Limiter_frees_a_slot_when_the_oldest_event_leaves_the_window()
        {
            var limiter = new SlidingWindowRateLimiter(2, 10.0);

            limiter.TryAcquire(0.0, out _);
            limiter.TryAcquire(4.0, out _);

            Assert.IsFalse(limiter.TryAcquire(9.9, out _));
            Assert.IsTrue(limiter.TryAcquire(10.0, out _), "An event exactly one window old no longer counts.");
            Assert.IsFalse(limiter.TryAcquire(10.5, out var wait));
            Assert.AreEqual(3.5, wait, 1e-9, "Now the oldest event is the one at t=4.");
        }

        [Test]
        public void Limiter_refused_attempt_does_not_use_a_slot()
        {
            var limiter = new SlidingWindowRateLimiter(1, 5.0);

            Assert.IsTrue(limiter.TryAcquire(0.0, out _));
            Assert.IsFalse(limiter.TryAcquire(1.0, out _));
            Assert.IsFalse(limiter.TryAcquire(4.0, out _));
            Assert.IsTrue(limiter.TryAcquire(5.0, out _), "Refused attempts left no stamp, so the first event's expiry frees the slot.");
        }

        [Test]
        public void Limiter_rejects_a_non_positive_limit_or_window()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SlidingWindowRateLimiter(0, 1.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SlidingWindowRateLimiter(1, 0.0));
        }

        [Test]
        public void Filter_masks_banned_words_ignoring_case_and_keeping_the_length()
        {
            var filter = new ChatWordFilter(new[] { "darn", "heck" });

            var masked = filter.Mask("Well DaRn, what the Heck", out var changed);

            Assert.IsTrue(changed);
            Assert.AreEqual("Well ****, what the ****", masked);
            Assert.AreEqual("Well DaRn, what the Heck".Length, masked.Length);
        }

        [Test]
        public void Filter_leaves_clean_text_and_null_alone()
        {
            var filter = new ChatWordFilter(new[] { "darn" });

            Assert.AreEqual("all good", filter.Mask("all good", out var changed));
            Assert.IsFalse(changed);

            Assert.AreEqual(string.Empty, filter.Mask(null, out changed));
            Assert.IsFalse(changed);
        }
    }
}

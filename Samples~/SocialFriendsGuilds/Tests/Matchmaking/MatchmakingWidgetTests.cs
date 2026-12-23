namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests
{
    using System.Collections;
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine.TestTools;
    using UnityEngine.UIElements;
    using global::VContainer;

    /// <summary>Records what the widget shows as a toast, in place of the sample's overlay toast stack.</summary>
    public sealed class MatchmakingToastLog : ISocialToasts
    {
        private readonly List<string> shown = new();

        public IReadOnlyList<string> Shown => this.shown;

        public void Show(string text) => this.shown.Add(text);
    }

    /// <summary>
    /// Drives the real matchmaking dock widget of the hub through its buttons, over a fake matchmaking service
    /// shaped like Netcode's IMatchmakingService. The fake completes synchronously, so each click is followed by
    /// its result with no wait.
    /// </summary>
    public sealed class MatchmakingWidgetTests
    {
        private const string HiddenClass = "cuvara-social-mm--hidden";
        private const string BusyClass = "cuvara-social-mm-status--busy";
        private const string OkClass = "cuvara-social-mm-status--ok";
        private const string WarnClass = "cuvara-social-mm-status--warn";
        private const string ErrorClass = "cuvara-social-mm-status--error";

        private const string DungeonContentId = "dungeon_2_4";
        private const string ArenaContentId = "arena_2v2";

        private SocialHubTestHost hub;
        private FakeMatchmakingService service;
        private FakeMatchmakingServiceSource source;
        private MatchmakingToastLog toasts;

        private Label Status => this.hub.Q<Label>("mm-status");

        private Label Timer => this.hub.Q<Label>("mm-timer");

        private Label TimeoutLabel => this.hub.Q<Label>("mm-timeout");

        private Button Primary => this.hub.Q<Button>("mm-primary");

        private Button Cancel => this.hub.Q<Button>("mm-cancel");

        private DropdownField Mode => this.hub.Q<DropdownField>("mm-mode");

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            this.service = new FakeMatchmakingService();
            this.source = new FakeMatchmakingServiceSource(this.service);
            this.toasts = new MatchmakingToastLog();

            this.hub = new SocialHubTestHost(builder =>
            {
                // The adapter replaces the sample's own fake queue; the log replaces the overlay toast stack.
                builder.RegisterInstance(this.source).As<IMatchmakingSource>().As<IMatchmakingSampleControls>();
                builder.RegisterInstance<ISocialToasts>(this.toasts);
            });

            yield return this.hub.WaitUntilReady();

            // The dock widget attaches in the same synchronous step that adds its UXML, so the buttons exist once it is there.
            yield return this.hub.WaitFor(() => this.hub.Root.Q<Button>("mm-primary") != null, "the matchmaking widget to attach");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            this.hub?.Dispose();
            this.hub = null;
            this.source?.Dispose();
            this.source = null;

            yield return null;
        }

        [Test]
        public void Widget_starts_idle_with_queue_enabled_and_cancel_hidden()
        {
            Assert.AreEqual("Not in queue", this.Status.text);
            Assert.AreEqual("Queue", this.Primary.text);
            Assert.IsTrue(this.Primary.enabledSelf, "Queue is available.");
            Assert.IsFalse(this.Primary.ClassListContains(HiddenClass), "Queue is shown.");
            Assert.IsTrue(this.Cancel.ClassListContains(HiddenClass), "Cancel is hidden without a ticket.");
            Assert.IsTrue(this.Timer.ClassListContains(HiddenClass), "The timer is hidden without a ticket.");
            Assert.AreEqual(FakeMatchmakingState.Idle, this.service.State);
            Assert.AreEqual(0, this.service.QueueCalls, "Booting the hub does not queue.");
        }

        [Test]
        public void Start_queues_a_ticket_for_the_default_mode_and_shows_searching()
        {
            SocialHubTestHost.Click(this.Primary);

            Assert.AreEqual(1, this.service.QueueCalls, "One queue request reached the service.");
            CollectionAssert.AreEqual(new[] { DungeonContentId }, this.service.QueuedContentIds, "The first mode is the default content id.");
            Assert.AreEqual(FakeMatchmakingState.Queued, this.service.State);
            Assert.IsNotNull(this.service.CurrentTicket, "The service holds the ticket.");

            Assert.AreEqual("Searching for a match...", this.Status.text);
            Assert.IsTrue(this.Status.ClassListContains(BusyClass), "Searching reads as busy.");
            Assert.IsTrue(this.Primary.ClassListContains(HiddenClass), "Queue gives way to Cancel while a ticket is held.");
            Assert.IsFalse(this.Cancel.ClassListContains(HiddenClass), "Cancel is shown.");
            Assert.IsTrue(this.Cancel.enabledSelf, "Cancel is available.");
            Assert.IsFalse(this.Mode.enabledSelf, "The mode cannot change while queued.");
            Assert.IsFalse(this.Timer.ClassListContains(HiddenClass), "The timer is shown while a ticket is held.");
            Assert.AreEqual("00:00", this.Timer.text);
            Assert.AreEqual("times out at 00:30", this.TimeoutLabel.text);
            CollectionAssert.IsEmpty(this.toasts.Shown, "A successful queue shows no toast.");
        }

        [Test]
        public void Start_sends_the_mode_picked_in_the_dropdown()
        {
            this.Mode.index = 1;

            SocialHubTestHost.Click(this.Primary);

            CollectionAssert.AreEqual(new[] { ArenaContentId }, this.service.QueuedContentIds);
            Assert.AreEqual(ArenaContentId, this.service.CurrentTicket.ContentId);
        }

        [Test]
        public void Cancel_returns_to_idle_and_the_service_sees_the_cancel()
        {
            SocialHubTestHost.Click(this.Primary);
            Assert.AreEqual(FakeMatchmakingState.Queued, this.service.State, "Precondition: a ticket is held.");

            SocialHubTestHost.Click(this.Cancel);

            Assert.AreEqual(1, this.service.CancelCalls, "One cancel request reached the service.");
            Assert.AreEqual(FakeMatchmakingState.Idle, this.service.State);
            Assert.IsNull(this.service.CurrentTicket, "The ticket is gone.");

            Assert.AreEqual("Not in queue", this.Status.text);
            Assert.IsTrue(this.Cancel.ClassListContains(HiddenClass), "Cancel is hidden again.");
            Assert.IsFalse(this.Primary.ClassListContains(HiddenClass), "Queue is back.");
            Assert.IsTrue(this.Primary.enabledSelf);
            Assert.AreEqual("Queue", this.Primary.text);
            Assert.IsTrue(this.Mode.enabledSelf, "The mode can change again.");
            CollectionAssert.IsEmpty(this.toasts.Shown, "The player's own cancel shows no toast.");
        }

        [Test]
        public void Match_found_shows_the_found_state_and_ok_returns_to_idle()
        {
            SocialHubTestHost.Click(this.Primary);

            this.service.RaiseMatchFound("match-7");

            Assert.AreEqual("Match found. Match id: match-7", this.Status.text);
            Assert.IsTrue(this.Status.ClassListContains(OkClass), "A match reads as success.");
            Assert.AreEqual("OK", this.Primary.text);
            Assert.IsFalse(this.Primary.ClassListContains(HiddenClass), "OK is shown.");
            Assert.IsTrue(this.Primary.enabledSelf);
            Assert.IsTrue(this.Cancel.ClassListContains(HiddenClass), "Nothing is left to cancel.");

            SocialHubTestHost.Click(this.Primary);

            Assert.AreEqual("Not in queue", this.Status.text, "OK dismisses the match.");
            Assert.AreEqual("Queue", this.Primary.text);
        }

        [Test]
        public void Server_cancel_returns_to_a_queueable_state_and_shows_its_reason()
        {
            SocialHubTestHost.Click(this.Primary);

            this.service.RaiseMatchCancelled(FakeMatchCancelReasons.TicketGone);

            Assert.AreEqual(FakeMatchmakingState.Idle, this.service.State, "The service is idle after the cancel.");
            StringAssert.Contains(FakeMatchCancelReasons.TicketGone, this.Status.text, "The reason is shown.");
            Assert.IsTrue(this.Status.ClassListContains(ErrorClass), "A server cancel reads as an error.");
            Assert.IsTrue(this.Cancel.ClassListContains(HiddenClass), "No ticket, no Cancel.");
            Assert.IsFalse(this.Primary.ClassListContains(HiddenClass));
            Assert.IsTrue(this.Primary.enabledSelf, "The player can queue again.");
            Assert.AreEqual("Queue", this.Primary.text);
            Assert.AreEqual(1, this.toasts.Shown.Count, "One toast announces the cancel.");
            StringAssert.Contains(FakeMatchCancelReasons.TicketGone, this.toasts.Shown[0]);

            SocialHubTestHost.Click(this.Primary);

            Assert.AreEqual(2, this.service.QueueCalls, "Queue again reaches the service.");
            Assert.AreEqual("Searching for a match...", this.Status.text);
        }

        [Test]
        public void Ticket_timeout_returns_to_a_queueable_state_with_a_timed_out_message()
        {
            SocialHubTestHost.Click(this.Primary);

            this.service.RaiseTimeout(FakeMatchTimeoutReasons.Expired);

            Assert.AreEqual(FakeMatchmakingState.Idle, this.service.State, "The service is idle after the timeout.");
            Assert.IsNull(this.service.CurrentTicket);
            StringAssert.StartsWith("Timed out after 00:30", this.Status.text);
            Assert.IsTrue(this.Status.ClassListContains(WarnClass), "A timeout reads as a warning.");
            Assert.IsTrue(this.Cancel.ClassListContains(HiddenClass), "No ticket, no Cancel.");
            Assert.AreEqual("Queue again", this.Primary.text);
            Assert.IsTrue(this.Primary.enabledSelf);
            CollectionAssert.AreEqual(new[] { "Matchmaking timed out. No match was found." }, this.toasts.Shown);

            SocialHubTestHost.Click(this.Primary);

            Assert.AreEqual(2, this.service.QueueCalls, "Queue again reaches the service.");
            Assert.AreEqual("Searching for a match...", this.Status.text);
        }

        [Test]
        public void Refused_queue_shows_the_error_and_stays_idle()
        {
            const string Message = "only the party leader can queue";
            this.service.FailNextQueue(FakeMatchmakingErrorCode.Refused, Message);

            SocialHubTestHost.Click(this.Primary);

            Assert.AreEqual(1, this.service.QueueCalls, "The request reached the service.");
            Assert.AreEqual(FakeMatchmakingState.Idle, this.service.State, "The service holds no ticket.");
            Assert.IsNull(this.service.CurrentTicket);

            Assert.AreEqual(Message, this.Status.text);
            Assert.IsTrue(this.Status.ClassListContains(ErrorClass), "A refusal reads as an error.");
            Assert.IsTrue(this.Cancel.ClassListContains(HiddenClass), "No ticket, no Cancel.");
            Assert.IsFalse(this.Primary.ClassListContains(HiddenClass));
            Assert.IsTrue(this.Primary.enabledSelf, "The player can try again.");
            Assert.AreEqual("Queue", this.Primary.text);
            CollectionAssert.AreEqual(new[] { "Cannot queue: " + Message }, this.toasts.Shown, "Exactly one toast.");

            SocialHubTestHost.Click(this.Primary);

            Assert.AreEqual(FakeMatchmakingState.Queued, this.service.State, "The refusal was a one-off.");
            Assert.AreEqual("Searching for a match...", this.Status.text);
        }
    }
}

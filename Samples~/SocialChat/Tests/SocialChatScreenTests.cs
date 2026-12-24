namespace Cuvara.UIToolkit.Samples.SocialChat.Tests
{
    using System.Collections;
    using System.Collections.Generic;
    using NUnit.Framework;
    using UnityEngine;
    using UnityEngine.TestTools;
    using UnityEngine.UIElements;
    using global::VContainer;
    using global::VContainer.Unity;

    /// <summary>
    /// Boots the real Social Chat sample screen (<see cref="SocialChatSampleBootstrap"/> and its scope) with a
    /// <see cref="FakeSocialChatSource"/> bound in place of <see cref="FakeChatSource"/>, and drives it through
    /// the UI: tabs, sending, a send failure, the rate limit and the 200-unit counter.
    /// </summary>
    /// <remarks>
    /// <para>The fake is registered through <see cref="LifetimeScope.Enqueue(System.Action{IContainerBuilder})"/>,
    /// which installs after the scope's own <c>Configure</c>, so its <see cref="IChatSource"/> is the last
    /// registration and wins. No sample file changes.</para>
    ///
    /// <para>A tab is clicked with a <see cref="ClickEvent"/> (the presenter listens for it on a plain element)
    /// and a button with a <see cref="NavigationSubmitEvent"/> (what a gamepad or keyboard activation sends,
    /// and what a <see cref="Button"/>'s <c>clicked</c> reacts to), neither of which needs layout.</para>
    /// </remarks>
    public sealed class SocialChatScreenTests
    {
        private const string ActiveTabClass   = "cuvara-chat-tab--active";
        private const string BadgeHiddenClass = "cuvara-chat-tab__badge--hidden";
        private const string FeedbackHidden   = "cuvara-chat-feedback--hidden";
        private const string FeedbackWarn     = "cuvara-chat-feedback--warn";
        private const string FeedbackError    = "cuvara-chat-feedback--error";
        private const string CounterOverClass = "cuvara-chat-counter--over";

        private FakeSocialChatService service;
        private FakeSocialChatSource  source;
        private GameObject            host;
        private VisualElement         root;

        #region Fixture

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            this.service = new FakeSocialChatService();
            this.source  = new FakeSocialChatSource(this.service);

            // History that exists before the screen does: two zone lines, one each for party and guild,
            // and a whisper from two different peers. Every test reads these back, so a line that leaks
            // into the wrong tab shows up as an unexpected text.
            this.service.Push(FakeSocialChatService.Zone, "Tobin", "zone one");
            this.service.Push(FakeSocialChatService.Zone, "Kestrel", "zone two");
            this.service.Push(FakeSocialChatService.Party, "Rue", "party one");
            this.service.Push(FakeSocialChatService.Guild, "Ash", "guild one");
            this.service.Push(FakeSocialChatService.Whisper("Mira"), "Mira", "whisper from Mira");
            this.service.Push(FakeSocialChatService.Whisper("Tobin"), "Tobin", "whisper from Tobin");

            // The extra installer runs after SocialChatSampleScope.Configure, so this IChatSource replaces
            // the FakeChatSource registration. The scope is created inside the bootstrap's Awake, inside this block.
            using (LifetimeScope.Enqueue(builder => builder.RegisterInstance<IChatSource>(this.source)))
            {
                this.host = new GameObject("SocialChat Tests Host");
                this.host.AddComponent<SocialChatSampleBootstrap>();
            }

            var deadline = Time.realtimeSinceStartup + 5f;

            while (!this.IsScreenReady() && Time.realtimeSinceStartup < deadline) yield return null;

            Assert.IsTrue(this.IsScreenReady(), "The chat screen did not open within 5 s of booting the sample.");
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            this.source?.Dispose();

            // Destroying the host removes the UIDocument, the RootUIDocument, the scope (which disposes the
            // container) and, through the bootstrap's OnDestroy, the created PanelSettings.
            if (this.host != null) Object.Destroy(this.host);

            yield return null;

            this.host    = null;
            this.root    = null;
            this.source  = null;
            this.service = null;
        }

        private bool IsScreenReady()
        {
            if (this.host == null) return false;

            var document = this.host.GetComponentInChildren<UIDocument>();
            this.root = document != null ? document.rootVisualElement : null;

            var tab = this.root?.Q<VisualElement>("tab-zone");

            // The presenter marks the Zone tab active last, at the end of its bind.
            return tab != null && tab.ClassListContains(ActiveTabClass);
        }

        #endregion

        #region Tabs

        [Test]
        public void Zone_tab_shows_only_zone_messages()
        {
            this.OpenTab(ChatChannel.Zone);

            CollectionAssert.AreEqual(new[] { "zone one", "zone two" }, this.Texts());

            // A line pushed live on the visible channel is appended.
            this.service.Push(FakeSocialChatService.Zone, "Vale", "zone live");
            this.service.Push(FakeSocialChatService.Party, "Rue", "party live, not for this tab");

            CollectionAssert.AreEqual(new[] { "zone one", "zone two", "zone live" }, this.Texts());
        }

        [Test]
        public void Party_tab_shows_only_party_messages()
        {
            this.OpenTab(ChatChannel.Party);

            CollectionAssert.AreEqual(new[] { "party one" }, this.Texts());

            this.service.Push(FakeSocialChatService.Party, "Brindle", "party live");
            this.service.Push(FakeSocialChatService.Guild, "Ash", "guild live, not for this tab");

            CollectionAssert.AreEqual(new[] { "party one", "party live" }, this.Texts());
            Assert.IsTrue(this.Tab(ChatChannel.Party).ClassListContains(ActiveTabClass));
            Assert.IsFalse(this.Tab(ChatChannel.Zone).ClassListContains(ActiveTabClass));
        }

        [Test]
        public void Guild_tab_shows_only_guild_messages()
        {
            this.OpenTab(ChatChannel.Guild);

            CollectionAssert.AreEqual(new[] { "guild one" }, this.Texts());

            this.service.Push(FakeSocialChatService.Guild, "Ash", "guild live");
            this.service.Push(FakeSocialChatService.Zone, "Tobin", "zone live, not for this tab");

            CollectionAssert.AreEqual(new[] { "guild one", "guild live" }, this.Texts());
        }

        [Test]
        public void Whisper_tab_shows_only_the_conversation_with_the_peer_on_screen()
        {
            this.OpenTab(ChatChannel.Whisper);

            var peer = this.Q<TextField>("peer-field");
            Assert.AreEqual("Mira", peer.value, "The Whisper tab starts on the source's default peer.");
            CollectionAssert.AreEqual(new[] { "whisper from Mira" }, this.Texts());

            // A whisper from the peer on screen is appended; one from someone else is not.
            this.service.Push(FakeSocialChatService.Whisper("Mira"), "Mira", "Mira again");
            this.service.Push(FakeSocialChatService.Whisper("Rue"), "Rue", "whisper from Rue");

            CollectionAssert.AreEqual(new[] { "whisper from Mira", "Mira again" }, this.Texts());

            // Typing another peer name switches the conversation.
            peer.value = "Tobin";

            CollectionAssert.AreEqual(new[] { "whisper from Tobin" }, this.Texts());
        }

        [Test]
        public void Message_on_a_hidden_tab_raises_its_badge_and_opening_the_tab_clears_it()
        {
            var partyBadge = this.Q<Label>("tab-party-badge");
            Assert.IsTrue(partyBadge.ClassListContains(BadgeHiddenClass), "No badge before anything arrives.");

            this.service.Push(FakeSocialChatService.Party, "Rue", "party badge one");
            this.service.Push(FakeSocialChatService.Party, "Rue", "party badge two");

            Assert.IsFalse(partyBadge.ClassListContains(BadgeHiddenClass));
            Assert.AreEqual("2", partyBadge.text);

            // The visible Zone list did not change.
            CollectionAssert.AreEqual(new[] { "zone one", "zone two" }, this.Texts());

            this.OpenTab(ChatChannel.Party);

            Assert.IsTrue(partyBadge.ClassListContains(BadgeHiddenClass));
            CollectionAssert.AreEqual(new[] { "party one", "party badge one", "party badge two" }, this.Texts());
        }

        #endregion

        #region Sending

        [Test]
        public void Send_delivers_to_the_active_channel_and_clears_the_input()
        {
            this.OpenTab(ChatChannel.Guild);

            this.Type("hello guild");
            this.PressSend();

            Assert.AreEqual(1, this.service.Accepted.Count);
            Assert.AreEqual(FakeSocialChatService.Guild, this.service.Accepted[0].Channel);
            Assert.AreEqual("hello guild", this.service.Accepted[0].Text);

            var items = this.Items();
            Assert.AreEqual("hello guild", items[items.Count - 1].Text);
            Assert.IsTrue(items[items.Count - 1].IsLocal);

            Assert.AreEqual(string.Empty, this.Q<TextField>("chat-input").value);
            Assert.AreEqual("0/200", this.Q<Label>("char-counter").text);
            Assert.IsTrue(this.Q<Label>("feedback").ClassListContains(FeedbackHidden));
        }

        [Test]
        public void Whisper_send_goes_to_the_peer_channel()
        {
            this.OpenTab(ChatChannel.Whisper);

            this.Type("psst");
            this.PressSend();

            Assert.AreEqual(1, this.service.Accepted.Count);
            Assert.AreEqual(FakeSocialChatService.Whisper("Mira"), this.service.Accepted[0].Channel);

            CollectionAssert.AreEqual(new[] { "whisper from Mira", "psst" }, this.Texts());
        }

        [Test]
        public void Banned_word_is_masked_and_the_sender_is_told()
        {
            this.OpenTab(ChatChannel.Zone);

            this.Type("Well DaRn it");
            this.PressSend();

            Assert.AreEqual("Well **** it", this.service.Accepted[0].Text, "The service receives the masked text only.");

            var items = this.Items();
            Assert.AreEqual("Well **** it", items[items.Count - 1].Text);
            Assert.IsTrue(items[items.Count - 1].WasFiltered);

            var feedback = this.Q<Label>("feedback");
            Assert.IsFalse(feedback.ClassListContains(FeedbackHidden));
            Assert.IsTrue(feedback.ClassListContains(FeedbackWarn));
            StringAssert.Contains("filtered", feedback.text);
        }

        #endregion

        #region Send failure

        [Test]
        public void Send_failure_on_a_whisper_shows_feedback_and_appends_nothing()
        {
            this.OpenTab(ChatChannel.Whisper);

            this.Q<TextField>("peer-field").value = "Ghost";
            this.Type("anyone there");
            this.service.FailNextSend(FakeSocialErrorCode.NotFound);

            this.PressSend();

            Assert.AreEqual(1, this.service.SendAttempts, "The service was asked once.");
            Assert.AreEqual(0, this.service.Accepted.Count);
            Assert.IsEmpty(this.Items(), "A failed send is not shown as a message.");
            Assert.AreEqual("anyone there", this.Q<TextField>("chat-input").value, "The typed text stays so the player can retry.");
            this.AssertFeedbackShown();
        }

        [Test]
        public void Send_failure_on_zone_shows_feedback_appends_nothing_and_the_next_send_works()
        {
            this.OpenTab(ChatChannel.Zone);

            var before = this.Texts();

            this.Type("am I muted");
            this.service.FailNextSend(FakeSocialErrorCode.Muted);

            this.PressSend();

            Assert.AreEqual(1, this.service.SendAttempts);
            Assert.AreEqual(0, this.service.Accepted.Count);
            CollectionAssert.AreEqual(before, this.Texts(), "The zone list is unchanged.");
            Assert.AreEqual("am I muted", this.Q<TextField>("chat-input").value);
            this.AssertFeedbackShown();

            // The failure was one-shot: pressing Send again delivers, appends and clears the feedback.
            this.PressSend();

            Assert.AreEqual(1, this.service.Accepted.Count);
            Assert.AreEqual("am I muted", this.Texts()[before.Count]);
            Assert.IsTrue(this.Q<Label>("feedback").ClassListContains(FeedbackHidden));
            Assert.AreEqual(string.Empty, this.Q<TextField>("chat-input").value);
        }

        private void AssertFeedbackShown()
        {
            var feedback = this.Q<Label>("feedback");

            Assert.IsFalse(feedback.ClassListContains(FeedbackHidden), "The failure is surfaced in the feedback line.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(feedback.text), "The feedback line has text.");
        }

        #endregion

        #region Rate limit

        [UnityTest]
        public IEnumerator Rate_limit_blocks_the_send_shows_the_wait_and_lifts_after_it()
        {
            this.OpenTab(ChatChannel.Zone);
            this.service.LimitSends(2, 0.8);

            this.Type("first");
            this.PressSend();
            this.Type("second");
            this.PressSend();

            Assert.AreEqual(2, this.service.Accepted.Count);

            var before = this.Texts();
            var input  = this.Q<TextField>("chat-input");
            var send   = this.Q<Button>("btn-send");
            var fb     = this.Q<Label>("feedback");

            this.Type("third");
            this.PressSend();

            Assert.AreEqual(3, this.service.SendAttempts, "The third send reached the service.");
            Assert.AreEqual(2, this.service.Accepted.Count, "The service refused it.");
            CollectionAssert.AreEqual(before, this.Texts(), "A rate-limited send is not shown as a message.");
            Assert.IsFalse(input.enabledSelf, "The input is disabled while the limit holds.");
            Assert.IsFalse(send.enabledSelf, "The Send button is disabled while the limit holds.");
            Assert.AreEqual("third", input.value, "The typed text is kept.");
            Assert.IsFalse(fb.ClassListContains(FeedbackHidden));
            Assert.IsTrue(fb.ClassListContains(FeedbackError));
            StringAssert.StartsWith("Rate limited: wait", fb.text);

            // A press while disabled-by-cooldown must not reach the service again.
            this.PressSend();
            Assert.AreEqual(3, this.service.SendAttempts);

            var deadline = Time.realtimeSinceStartup + 4f;

            while (!input.enabledSelf && Time.realtimeSinceStartup < deadline) yield return null;

            Assert.IsTrue(input.enabledSelf, "The cooldown ended within 4 s.");
            Assert.IsTrue(send.enabledSelf);
            Assert.IsTrue(fb.ClassListContains(FeedbackHidden), "The wait message is cleared when the limit lifts.");

            this.PressSend();

            Assert.AreEqual(3, this.service.Accepted.Count, "After the wait the kept text goes out.");
            Assert.AreEqual("third", this.Texts()[before.Count]);
        }

        #endregion

        #region Counter

        [Test]
        public void Counter_follows_the_typed_length()
        {
            var counter = this.Q<Label>("char-counter");

            Assert.AreEqual("0/200", counter.text);

            this.Type("hello");
            Assert.AreEqual("5/200", counter.text);
            Assert.IsFalse(counter.ClassListContains(CounterOverClass));

            this.Type(string.Empty);
            Assert.AreEqual("0/200", counter.text);
        }

        [Test]
        public void Exactly_200_units_is_within_the_limit_and_sends()
        {
            var counter = this.Q<Label>("char-counter");

            this.Type(new string('a', ChatLimits.MaxMessageLength));

            Assert.AreEqual("200/200", counter.text);
            Assert.IsFalse(counter.ClassListContains(CounterOverClass));

            this.PressSend();

            Assert.AreEqual(1, this.service.Accepted.Count);
            Assert.AreEqual(ChatLimits.MaxMessageLength, this.service.Accepted[0].Text.Length);
        }

        [Test]
        public void More_than_200_units_marks_the_counter_and_blocks_the_send()
        {
            var counter = this.Q<Label>("char-counter");
            var before  = this.Texts();

            this.Type(new string('b', ChatLimits.MaxMessageLength + 1));

            Assert.AreEqual("201/200", counter.text);
            Assert.IsTrue(counter.ClassListContains(CounterOverClass));

            this.PressSend();

            Assert.AreEqual(0, this.service.SendAttempts, "An over-long message is refused before the service is asked.");
            CollectionAssert.AreEqual(before, this.Texts());

            var fb = this.Q<Label>("feedback");
            Assert.IsFalse(fb.ClassListContains(FeedbackHidden));
            Assert.IsTrue(fb.ClassListContains(FeedbackError));
            StringAssert.StartsWith("Message too long: 201/200", fb.text);

            // Trimming back to the limit clears the mark and lets it through.
            this.Type(new string('b', ChatLimits.MaxMessageLength));

            Assert.AreEqual("200/200", counter.text);
            Assert.IsFalse(counter.ClassListContains(CounterOverClass));

            this.PressSend();

            Assert.AreEqual(1, this.service.Accepted.Count);
        }

        #endregion

        #region Helpers

        private T Q<T>(string name) where T : VisualElement
        {
            var element = this.root.Q<T>(name);

            Assert.IsNotNull(element, $"Element '{name}' is not in the chat screen.");

            return element;
        }

        private VisualElement Tab(ChatChannel channel)
        {
            switch (channel)
            {
                case ChatChannel.Zone:  return this.Q<VisualElement>("tab-zone");
                case ChatChannel.Party: return this.Q<VisualElement>("tab-party");
                case ChatChannel.Guild: return this.Q<VisualElement>("tab-guild");
                default:                return this.Q<VisualElement>("tab-whisper");
            }
        }

        private void OpenTab(ChatChannel channel)
        {
            var tab = this.Tab(channel);

            using var click = ClickEvent.GetPooled();
            click.target = tab;
            tab.SendEvent(click);

            Assert.IsTrue(tab.ClassListContains(ActiveTabClass), $"The {channel} tab did not become active.");
        }

        private void Type(string text)
        {
            this.Q<TextField>("chat-input").value = text;
        }

        private void PressSend()
        {
            var button = this.Q<Button>("btn-send");

            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        /// <summary>The models the list shows, read from its items source: no layout needed.</summary>
        private List<ChatMessage> Items()
        {
            var result = new List<ChatMessage>();

            foreach (var item in this.Q<ListView>("message-list").itemsSource) result.Add((ChatMessage)item);

            return result;
        }

        private List<string> Texts()
        {
            var texts = new List<string>();

            foreach (var message in this.Items()) texts.Add(message.Text);

            return texts;
        }

        #endregion
    }
}

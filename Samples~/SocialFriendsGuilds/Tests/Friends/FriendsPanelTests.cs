namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
    using NUnit.Framework;
    using UnityEngine.TestTools;
    using UnityEngine.UIElements;
    using global::VContainer;

    /// <summary>
    /// Boots the real Social Friends and Guilds hub with a <see cref="FakeFriendsServiceSource"/> bound in place
    /// of <see cref="FakeFriendsSource"/>, and drives the Friends tab (<see cref="FriendsPanelView"/> over
    /// <see cref="FriendsPanelViewModel"/>) through its elements: add, accept, remove, presence, and a refused add.
    /// </summary>
    /// <remarks>
    /// <para>The adapter and a recording <see cref="ISocialToasts"/> are registered through the host's
    /// installers, which run after the scope's own <c>Configure</c>, so they are the last registrations and win.
    /// No sample file changes. The Friends tab is the first tab and starts active.</para>
    ///
    /// <para>The fake service completes inline, so the ViewModel has its result when a click returns, and the rows
    /// (rebuilt on a notification) are on screen with it. Values that cross a data binding lag by a frame or more:
    /// the add field's text reaches <see cref="FriendsPanelViewModel.NewFriend"/> only after a settle, and a cleared
    /// field or a re-enabled <c>friends-content</c> shows only after one too. The tests type through
    /// <see cref="SocialHubTestHost.TypeInto"/> and wait on those values with <see cref="SocialHubTestHost.WaitFor"/>.</para>
    /// </remarks>
    public sealed class FriendsPanelTests
    {
        private const string NameClass       = "cuvara-social-friends-name";
        private const string PresenceClass   = "cuvara-social-friends-presence";
        private const string DotClass        = "cuvara-social-friends-dot";
        private const string DotOnlineClass  = "cuvara-social-friends-dot--online";
        private const string EmptyHiddenClass = "cuvara-social-friends-empty--hidden";
        private const string SectionHiddenClass = "cuvara-social-friends-section--hidden";

        private const string Incoming = "friends-incoming";
        private const string Friends  = "friends-friends";
        private const string Sent     = "friends-sent";
        private const string Blocked  = "friends-blocked";

        private FakeFriendsService      service;
        private FakeFriendsServiceSource source;
        private RecordingToasts         toasts;
        private SocialHubTestHost       hub;

        #region Fixture

        [SetUp]
        public void SetUp()
        {
            this.service = new FakeFriendsService();
            this.source  = new FakeFriendsServiceSource(this.service);
            this.toasts  = new RecordingToasts();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            this.hub?.Dispose();
            this.hub = null;

            // The host is destroyed at the end of the frame; unhook the adapter after the panel is gone.
            yield return null;

            this.source?.Dispose();
            this.source = null;
        }

        /// <summary>Boots the hub after <paramref name="seed"/> filled the service, then waits for the first list to show.</summary>
        private IEnumerator Boot(Action<FakeFriendsService> seed = null)
        {
            seed?.Invoke(this.service);

            this.hub = new SocialHubTestHost(
                builder => builder.RegisterInstance<IFriendsSource>(this.source),
                builder => builder.RegisterInstance<ISocialToasts>(this.toasts));

            yield return this.hub.WaitUntilReady();

            var expected = this.service.EdgeCount;

            yield return this.hub.WaitFor(() => this.RowCount() == expected, $"the friends list to show its {expected} seeded edge(s)");
        }

        #endregion

        #region Cases

        [UnityTest]
        public IEnumerator Add_by_user_id_lists_the_user_as_a_sent_invite()
        {
            yield return this.Boot(s =>
            {
                s.Know("u-vale", "Vale");
                s.Seed("u-mira", "Mira", FakeFriendState.Friend, online: true);
            });

            Assert.AreEqual(0, this.Rows(Sent).Length, "No invite is sent before the player adds anyone.");

            yield return this.Add("u-vale");

            yield return this.hub.WaitFor(() => this.RowOf(Sent, "Vale") != null, "Vale to appear under Sent invites");
            yield return this.hub.WaitFor(() => this.hub.Q<TextField>("friends-add-field").value == "", "the add field to clear");

            Assert.AreEqual(FakeFriendState.InviteSent, this.service.StateOf("u-vale"), "The service holds an InviteSent edge.");
            Assert.AreEqual(1, this.service.AddCalls);
            Assert.AreEqual("", this.hub.Q<TextField>("friends-add-field").value, "A successful add clears the field.");
            Assert.AreEqual("Sent invites (1)", this.hub.Q<Label>("friends-sent-title").text);
            Assert.IsNotNull(this.RowOf(Friends, "Mira"), "The existing friend is still listed.");
            Assert.IsNotNull(this.ButtonOf(this.RowOf(Sent, "Vale"), "Cancel"), "A sent invite can be cancelled.");
            Assert.IsEmpty(this.toasts.Messages, "A successful add shows no toast.");
        }

        [UnityTest]
        public IEnumerator Accepting_an_incoming_invite_turns_the_row_into_a_friend()
        {
            yield return this.Boot();

            Assert.AreEqual(0, this.RowCount(), "The list starts empty.");
            Assert.IsFalse(this.hub.Q<Label>("friends-empty").ClassListContains(EmptyHiddenClass), "The empty hint shows on an empty list.");

            // The other user invites: the service raises FriendChanged and the panel refreshes on its own.
            this.service.RaiseInvite("u-kestrel", "Kestrel");

            yield return this.hub.WaitFor(() => this.RowOf(Incoming, "Kestrel") != null, "Kestrel's invite to appear under Incoming invites");

            Assert.IsTrue(this.hub.Q<Label>("friends-empty").ClassListContains(EmptyHiddenClass), "The empty hint hides once a row exists.");
            Assert.AreEqual("Incoming invites (1)", this.hub.Q<Label>("friends-incoming-title").text);

            this.Press(this.RowOf(Incoming, "Kestrel"), "Accept");

            yield return this.hub.WaitFor(() => this.RowOf(Friends, "Kestrel") != null, "Kestrel to appear under Friends");

            Assert.IsNull(this.RowOf(Incoming, "Kestrel"), "The invite row is gone.");
            Assert.AreEqual(FakeFriendState.Friend, this.service.StateOf("u-kestrel"), "The service holds a Friend edge.");
            Assert.AreEqual(1, this.service.AcceptCalls);
            Assert.IsTrue(this.hub.Q<VisualElement>(Incoming).ClassListContains(SectionHiddenClass), "The empty Incoming section hides.");
            Assert.IsNotNull(this.RowOf(Friends, "Kestrel").Q<Label>(className: PresenceClass), "A friend row shows presence.");
        }

        [UnityTest]
        public IEnumerator Removing_a_friend_removes_the_row()
        {
            yield return this.Boot(s =>
            {
                s.Seed("u-mira", "Mira", FakeFriendState.Friend, online: true);
                s.Seed("u-tobin", "Tobin", FakeFriendState.Friend);
            });

            Assert.AreEqual(2, this.Rows(Friends).Length);

            this.Press(this.RowOf(Friends, "Mira"), "Remove");

            yield return this.hub.WaitFor(() => this.RowOf(Friends, "Mira") == null, "Mira's row to disappear");

            Assert.AreEqual(1, this.Rows(Friends).Length, "Only the other friend is left.");
            Assert.IsNotNull(this.RowOf(Friends, "Tobin"));
            Assert.IsNull(this.service.StateOf("u-mira"), "The service dropped the edge.");
            Assert.AreEqual(1, this.service.RemoveCalls);
            Assert.AreEqual("Friends (1)", this.hub.Q<Label>("friends-friends-title").text);
        }

        [UnityTest]
        public IEnumerator Presence_change_from_the_service_updates_the_online_state_of_the_row()
        {
            yield return this.Boot(s => s.Seed("u-tobin", "Tobin", FakeFriendState.Friend, online: false));

            var row = this.RowOf(Friends, "Tobin");

            Assert.AreEqual("Offline", row.Q<Label>(className: PresenceClass).text);
            Assert.IsFalse(row.Q<VisualElement>(className: DotClass).ClassListContains(DotOnlineClass), "The dot starts offline.");

            this.service.SetPresence("u-tobin", true);

            yield return this.hub.WaitFor(() => this.RowOf(Friends, "Tobin")?.Q<Label>(className: PresenceClass).text == "Online", "Tobin to show Online");

            Assert.IsTrue(this.RowOf(Friends, "Tobin").Q<VisualElement>(className: DotClass).ClassListContains(DotOnlineClass), "The dot turns online.");
            Assert.AreEqual(1, this.Rows(Friends).Length, "A presence change does not duplicate the row.");

            this.service.SetPresence("u-tobin", false);

            yield return this.hub.WaitFor(() => this.RowOf(Friends, "Tobin")?.Q<Label>(className: PresenceClass).text == "Offline", "Tobin to show Offline again");

            Assert.IsFalse(this.RowOf(Friends, "Tobin").Q<VisualElement>(className: DotClass).ClassListContains(DotOnlineClass), "The dot turns offline again.");
        }

        [UnityTest]
        public IEnumerator Refused_add_shows_the_error_and_leaves_the_list_unchanged()
        {
            yield return this.Boot(s =>
            {
                s.Know("u-nox", "Nox");
                s.Seed("u-mira", "Mira", FakeFriendState.Friend, online: true);
            });

            this.service.FailNext(FakeFriendsErrorCode.Refused, "Nox cannot be invited.");

            yield return this.Add("u-nox");

            yield return this.hub.WaitFor(() => this.toasts.Messages.Count > 0, "the refusal toast");
            yield return this.hub.WaitFor(() => this.hub.Q<VisualElement>("friends-content").enabledSelf, "the content to be enabled again");

            CollectionAssert.AreEqual(new[] { "Nox cannot be invited." }, this.toasts.Messages, "The toast carries the service's message.");
            Assert.AreEqual(1, this.service.AddCalls);
            Assert.AreEqual(1, this.RowCount(), "No row was added.");
            Assert.AreEqual(0, this.Rows(Sent).Length);
            Assert.IsNull(this.service.StateOf("u-nox"), "The service has no edge to the refused user.");
            Assert.AreEqual("u-nox", this.hub.Q<TextField>("friends-add-field").value, "A refused add keeps the typed text.");
            Assert.IsTrue(this.hub.Q<VisualElement>("friends-content").enabledSelf, "The panel is enabled again after the refusal.");
        }

        [UnityTest]
        public IEnumerator Add_of_an_unknown_user_shows_the_not_found_message()
        {
            yield return this.Boot();

            yield return this.Add("u-nobody");

            yield return this.hub.WaitFor(() => this.toasts.Messages.Count > 0, "the not-found toast");

            StringAssert.Contains("u-nobody", this.toasts.Messages[0], "The message names the unknown user.");
            Assert.AreEqual(0, this.RowCount(), "No row was added.");
            Assert.IsNull(this.service.StateOf("u-nobody"));
        }

        [UnityTest]
        public IEnumerator Add_with_an_empty_field_toasts_without_calling_the_service()
        {
            yield return this.Boot();

            yield return SocialHubTestHost.TypeInto(this.hub.Q<TextField>("friends-add-field"), "   ");
            yield return SocialHubTestHost.Press(this.hub.Q<Button>("friends-invite-btn"));

            yield return this.hub.WaitFor(() => this.toasts.Messages.Count > 0, "the empty-field toast");

            Assert.AreEqual(0, this.service.AddCalls, "The panel rejects an empty id before it reaches the service.");
        }

        [UnityTest]
        public IEnumerator Both_sides_inviting_each_other_makes_a_friend()
        {
            yield return this.Boot();

            this.service.RaiseInvite("u-rue", "Rue");

            yield return this.hub.WaitFor(() => this.RowOf(Incoming, "Rue") != null, "Rue's invite to appear");

            // Typing the id of someone who already invited you meets the two invites in the middle.
            yield return this.Add("u-rue");

            yield return this.hub.WaitFor(() => this.RowOf(Friends, "Rue") != null, "Rue to become a friend");

            Assert.IsNull(this.RowOf(Incoming, "Rue"));
            Assert.IsNull(this.RowOf(Sent, "Rue"));
            Assert.AreEqual(FakeFriendState.Friend, this.service.StateOf("u-rue"));
        }

        [UnityTest]
        public IEnumerator Remote_removal_drops_the_row_without_a_click()
        {
            yield return this.Boot(s => s.Seed("u-ash", "Ash", FakeFriendState.Friend));

            Assert.IsNotNull(this.RowOf(Friends, "Ash"));

            this.service.RaiseRemoved("u-ash");

            yield return this.hub.WaitFor(() => this.RowOf(Friends, "Ash") == null, "Ash's row to disappear");

            Assert.AreEqual(0, this.RowCount());
        }

        #endregion

        #region Helpers

        /// <summary>
        /// Types <paramref name="userId"/> into the add field, lets the two-way binding hand it to the ViewModel,
        /// and presses Invite.
        /// </summary>
        private IEnumerator Add(string userId)
        {
            yield return SocialHubTestHost.TypeInto(this.hub.Q<TextField>("friends-add-field"), userId);

            SocialHubTestHost.Click(this.hub.Q<Button>("friends-invite-btn"));
        }

        private VisualElement[] Rows(string section) => this.hub.Q<VisualElement>(section + "-rows").Children().ToArray();

        private int RowCount() => new[] { Incoming, Friends, Sent, Blocked }.Sum(section => this.Rows(section).Length);

        private VisualElement RowOf(string section, string name) =>
            this.Rows(section).FirstOrDefault(row => row.Q<Label>(className: NameClass)?.text == name);

        private Button ButtonOf(VisualElement row, string text) => row?.Query<Button>().ToList().FirstOrDefault(button => button.text == text);

        private void Press(VisualElement row, string text)
        {
            Assert.IsNotNull(row, $"No row to press '{text}' on.");

            var button = this.ButtonOf(row, text);

            Assert.IsNotNull(button, $"The row has no '{text}' button.");
            SocialHubTestHost.Click(button);
        }

        /// <summary>An <see cref="ISocialToasts"/> that keeps what the ViewModel showed, in order.</summary>
        private sealed class RecordingToasts : ISocialToasts
        {
            public List<string> Messages { get; } = new();

            public void Show(string text) => this.Messages.Add(text);
        }

        #endregion
    }
}

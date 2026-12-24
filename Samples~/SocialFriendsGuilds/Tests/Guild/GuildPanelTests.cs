namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests.Guild
{
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
    using NUnit.Framework;
    using UnityEngine.TestTools;
    using UnityEngine.UIElements;
    using global::VContainer;

    /// <summary>
    /// Drives the Guild tab of the real hub (<see cref="GuildPanelView"/> over <see cref="GuildPanelViewModel"/>) over a
    /// fake guild service: the member list, the actions the local role may take on each row, a kick and a promote, and
    /// a server refusal. What a role may do comes from <see cref="GuildPermissions"/>, the same matrix the member
    /// ViewModels read; the tests do not restate it.
    /// </summary>
    /// <remarks>
    /// The member rows and the class toggles follow the ViewModel at once. The guild name and the member count are
    /// bound text, so a test settles (<see cref="SocialHubTestHost.Settle"/>) before it reads them.
    /// </remarks>
    public sealed class GuildPanelTests
    {
        private const string HiddenClass = "cuvara-social-guild-hidden";

        private SocialHubTestHost      hub;
        private FakeGuildService       service;
        private FakeGuildServiceSource source;
        private RecordingToasts        toasts;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            this.hub?.Dispose();
            this.hub = null;

            this.source?.Dispose();
            this.source = null;

            yield return null;
        }

        [UnityTest]
        public IEnumerator Member_list_shows_every_member_with_its_role()
        {
            yield return this.Boot(FakeGuildRole.Leader);

            var rows = this.Rows();

            CollectionAssert.AreEquivalent(
                this.service.Members.Select(m => ExpectedName(m) + "|" + RoleText(m.Role)).ToArray(),
                rows.Select(r => r.Name + "|" + r.Badge).ToArray(),
                "Every member has one row with its name and role badge.");

            Assert.AreEqual(FakeGuildService.GuildName, this.hub.Q<Label>("guild-name").text);
            Assert.AreEqual(this.service.Members.Count + "/" + FakeGuildService.MaxMembers + " members", this.hub.Q<Label>("guild-count").text);

            var you = rows.Single(r => r.Name == FakeGuildService.LocalUsername + " (you)");

            Assert.IsTrue(you.Element.ClassListContains("cuvara-social-guild-row--you"), "The local member's row is marked.");
        }

        [UnityTest]
        public IEnumerator Leader_actions_follow_the_permission_matrix()
        {
            yield return this.Boot(FakeGuildRole.Leader);

            var kickable = this.AssertActionsMatchMatrix(FakeGuildRole.Leader);

            Assert.Greater(kickable, 0, "A leader may kick someone, so the check above is not vacuous.");
            Assert.IsNotNull(ActionButton(this.Row("Dax"), "btn-kick"), "Dax, a member, has a kick button.");
        }

        [UnityTest]
        public IEnumerator Leader_kick_removes_the_member_from_the_list()
        {
            yield return this.Boot(FakeGuildRole.Leader);

            var before = this.Rows().Count;

            SocialHubTestHost.Click(ActionButton(this.Row("Dax"), "btn-kick"));

            yield return this.hub.WaitFor(() => this.Rows().Count == before - 1, "the kicked member's row to disappear");

            CollectionAssert.AreEqual(new[] { "u-dax" }, this.service.KickCalls, "The service got the kick for Dax.");
            Assert.IsFalse(this.Rows().Any(r => r.Name == "Dax"), "Dax is no longer listed.");
            Assert.IsFalse(this.service.Members.Any(m => m.UserId == "u-dax"), "Dax is no longer a member in the service.");

            yield return SocialHubTestHost.Settle();

            Assert.AreEqual((before - 1) + "/" + FakeGuildService.MaxMembers + " members", this.hub.Q<Label>("guild-count").text);
            CollectionAssert.AreEqual(new[] { "Dax was kicked." }, this.toasts.Messages);
        }

        [UnityTest]
        public IEnumerator Leader_promote_turns_a_member_into_an_officer()
        {
            yield return this.Boot(FakeGuildRole.Leader);

            SocialHubTestHost.Click(ActionButton(this.Row("Dax"), "btn-promote"));

            yield return this.hub.WaitFor(() => this.Rows().Any(r => r.Name == "Dax" && r.Badge == "Officer"), "Dax's badge to read Officer");

            CollectionAssert.AreEqual(new[] { "u-dax" }, this.service.PromoteCalls);
            CollectionAssert.AreEqual(new[] { "Dax is now an officer." }, this.toasts.Messages);

            // The row is rebuilt for the new role: an officer is a Demote target now, so the matrix still holds.
            this.AssertActionsMatchMatrix(FakeGuildRole.Leader);
            Assert.IsNotNull(ActionButton(this.Row("Dax"), "btn-demote"), "Dax, now an officer, can be demoted.");
        }

        [UnityTest]
        public IEnumerator Member_has_no_gated_actions_and_no_invite_row()
        {
            yield return this.Boot(FakeGuildRole.Member);

            this.AssertActionsMatchMatrix(FakeGuildRole.Member);

            Assert.IsEmpty(this.hub.Root.Query<Button>("btn-kick").ToList(), "A member sees no kick button.");
            Assert.IsEmpty(this.hub.Root.Query<Button>("btn-promote").ToList(), "A member sees no promote button.");
            Assert.IsEmpty(this.hub.Root.Query<Button>("btn-demote").ToList(), "A member sees no demote button.");
            Assert.IsTrue(this.hub.Q<VisualElement>("invite-row").ClassListContains(HiddenClass), "A member cannot invite, so the invite row is hidden.");
            Assert.IsTrue(this.hub.Q<Button>("btn-leave").enabledSelf, "Anyone may leave as far as roles go.");
        }

        [UnityTest]
        public IEnumerator Officer_cannot_act_on_the_leader_or_another_officer()
        {
            yield return this.Boot(FakeGuildRole.Officer);

            this.AssertActionsMatchMatrix(FakeGuildRole.Officer);

            foreach (var name in new[] { "Ayla", "Brom", "Cleo" })
            {
                var row = this.Row(name);

                Assert.IsNull(ActionButton(row, "btn-kick"), name + ": an officer cannot kick a leader or an officer.");
                Assert.IsNull(ActionButton(row, "btn-promote"), name + ": an officer cannot promote.");
                Assert.IsNull(ActionButton(row, "btn-demote"), name + ": an officer cannot demote.");
            }

            Assert.IsNotNull(ActionButton(this.Row("Dax"), "btn-kick"), "An officer may kick a plain member.");
            Assert.IsFalse(this.hub.Q<VisualElement>("invite-row").ClassListContains(HiddenClass), "An officer may invite.");
        }

        [UnityTest]
        public IEnumerator Refused_kick_shows_the_error_and_keeps_the_list()
        {
            yield return this.Boot(FakeGuildRole.Leader);

            var before = this.Rows().Select(r => r.Name + "|" + r.Badge).ToArray();

            this.service.FailNext(FakeGuildErrorCode.Refused);
            SocialHubTestHost.Click(ActionButton(this.Row("Dax"), "btn-kick"));

            yield return this.hub.WaitFor(() => this.toasts.Messages.Count > 0, "the refusal to be shown");

            CollectionAssert.AreEqual(new[] { GuildErrors.PermissionDenied }, this.toasts.Messages, "The error is shown and no success text.");
            CollectionAssert.AreEqual(new[] { "u-dax" }, this.service.KickCalls, "The request reached the service.");
            CollectionAssert.AreEqual(before, this.Rows().Select(r => r.Name + "|" + r.Badge).ToArray(), "The list is unchanged.");
            Assert.AreEqual(before.Length, this.service.Members.Count, "The service kept every member.");

            // The failed call does not leave the panel busy: the next kick goes through.
            SocialHubTestHost.Click(ActionButton(this.Row("Dax"), "btn-kick"));

            yield return this.hub.WaitFor(() => this.Rows().All(r => r.Name != "Dax"), "the retried kick to remove Dax");
        }

        private IEnumerator Boot(FakeGuildRole localRole)
        {
            this.service = new FakeGuildService();
            this.service.Seed(localRole);
            this.source = new FakeGuildServiceSource(this.service);
            this.toasts = new RecordingToasts();

            this.hub = new SocialHubTestHost(
                builder => builder.RegisterInstance(this.source).As<IGuildSource>().As<IGuildSampleControls>(),
                builder => builder.RegisterInstance<ISocialToasts>(this.toasts));

            yield return this.hub.WaitUntilReady();

            this.hub.OpenTab("Guild");

            yield return this.hub.WaitFor(() => this.Rows().Count == this.service.Members.Count, "the guild panel to list every member");

            // The name and the count are bound text: let the bindings land before a test reads them.
            yield return SocialHubTestHost.Settle();
        }

        /// <summary>
        /// Checks every row against <see cref="GuildPermissions.Permitted"/> for the local role: an action button exists
        /// exactly when the matrix permits it, and the local row has none. Returns how many rows have a kick button.
        /// </summary>
        private int AssertActionsMatchMatrix(FakeGuildRole localRole)
        {
            var local   = ToRole(localRole);
            var kickable = 0;
            var rows    = this.Rows();

            Assert.AreEqual(this.service.Members.Count, rows.Count, "One row per member.");

            foreach (var member in this.service.Members)
            {
                var row    = rows.Single(r => r.Name == ExpectedName(member)).Element;
                var target = ToRole(member.Role);
                var isYou  = member.UserId == FakeGuildService.LocalUserId;

                var kick    = !isYou && GuildPermissions.Permitted(GuildAction.Kick, local, target);
                var promote = !isYou && GuildPermissions.Permitted(GuildAction.Promote, local, target);
                var demote  = !isYou && GuildPermissions.Permitted(GuildAction.Demote, local, target);

                Assert.AreEqual(kick, ActionButton(row, "btn-kick") != null, member.Username + ": kick button");
                Assert.AreEqual(promote, ActionButton(row, "btn-promote") != null, member.Username + ": promote button");
                Assert.AreEqual(demote, ActionButton(row, "btn-demote") != null, member.Username + ": demote button");

                if (kick) ++kickable;
            }

            var canInvite = GuildPermissions.Permitted(GuildAction.Invite, local, GuildRole.Member);

            Assert.AreEqual(!canInvite, this.hub.Q<VisualElement>("invite-row").ClassListContains(HiddenClass), "invite row visibility");
            Assert.AreEqual(GuildPermissions.Permitted(GuildAction.Leave, local, local), this.hub.Q<Button>("btn-leave").enabledSelf, "leave button");

            return kickable;
        }

        private VisualElement Row(string name) => this.Rows().First(r => r.Name == name).Element;

        // The action buttons get their names in code, not in the UXML, so look them up by name through a query.
        private static Button ActionButton(VisualElement row, string name) => row.Query<Button>(name).First();

        private List<MemberRow> Rows() =>
            this.hub.Q<VisualElement>("member-list").Children().Select(r => new MemberRow(r)).ToList();

        private static string ExpectedName(FakeGuildMember member) =>
            member.UserId == FakeGuildService.LocalUserId ? member.Username + " (you)" : member.Username;

        private static string RoleText(FakeGuildRole role)
        {
            switch (role)
            {
                case FakeGuildRole.Leader:  return "Leader";
                case FakeGuildRole.Officer: return "Officer";
                default:                    return "Member";
            }
        }

        private static GuildRole ToRole(FakeGuildRole role)
        {
            switch (role)
            {
                case FakeGuildRole.Leader:  return GuildRole.Leader;
                case FakeGuildRole.Officer: return GuildRole.Officer;
                default:                    return GuildRole.Member;
            }
        }

        /// <summary>One rendered member row: the name label, the role badge and the row element that holds the action buttons.</summary>
        private readonly struct MemberRow
        {
            public MemberRow(VisualElement element)
            {
                this.Element = element;
                this.Name    = element.Q<Label>(null, "cuvara-social-guild-member-name")?.text;
                this.Badge   = element.Q<Label>(null, "cuvara-social-guild-role")?.text;
            }

            public VisualElement Element { get; }
            public string        Name    { get; }
            public string        Badge   { get; }
        }

        /// <summary>Records what the ViewModel shows as a toast, so a test reads the text instead of looking for the overlay.</summary>
        private sealed class RecordingToasts : ISocialToasts
        {
            public List<string> Messages { get; } = new();

            public void Show(string text) => this.Messages.Add(text);
        }
    }
}

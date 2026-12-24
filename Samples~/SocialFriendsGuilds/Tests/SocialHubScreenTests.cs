namespace Cuvara.UIToolkit.Samples.SocialFriendsGuilds.Tests
{
    using System.Collections;
    using System.Linq;
    using NUnit.Framework;
    using UnityEngine.TestTools;
    using UnityEngine.UIElements;

    /// <summary>Boots the real sample with its own fakes and checks the hub shell: tabs, the dock and tab switching.</summary>
    public sealed class SocialHubScreenTests
    {
        private SocialHubTestHost hub;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            this.hub = new SocialHubTestHost();

            yield return this.hub.WaitUntilReady();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            this.hub?.Dispose();
            this.hub = null;

            yield return null;
        }

        [Test]
        public void Hub_opens_with_tabs_in_order_first_active_and_dock_attached()
        {
            CollectionAssert.AreEqual(new[] { "Friends", "Guild" }, this.hub.TabTitles());

            var buttons = this.hub.Tabs.Query<Button>().ToList();

            Assert.IsTrue(buttons[0].ClassListContains(SocialHubTestHost.ActiveTabClass), "The first tab is active.");
            Assert.IsFalse(buttons[1].ClassListContains(SocialHubTestHost.ActiveTabClass), "Only the first tab is active.");
            Assert.AreEqual(1, this.hub.Dock.childCount, "The matchmaking widget has one host in the dock.");
            Assert.Greater(this.hub.Dock.Children().First().childCount, 0, "The matchmaking UXML is attached to its host.");
        }

        [Test]
        public void Clicking_second_tab_hides_first_host_and_marks_second_active()
        {
            var content = this.hub.Q<VisualElement>("hub-content");
            var hosts   = content.Children().ToList();

            Assert.AreEqual(2, hosts.Count, "One host per tab panel.");
            Assert.AreEqual(DisplayStyle.Flex, hosts[0].style.display.value, "The first host starts shown.");
            Assert.AreEqual(DisplayStyle.None, hosts[1].style.display.value, "The second host starts hidden.");

            this.hub.OpenTab("Guild");

            Assert.AreEqual(DisplayStyle.None, hosts[0].style.display.value, "The first host is hidden.");
            Assert.AreEqual(DisplayStyle.Flex, hosts[1].style.display.value, "The second host is shown.");
            Assert.IsFalse(this.hub.TabButton("Friends").ClassListContains(SocialHubTestHost.ActiveTabClass));
            Assert.IsTrue(this.hub.TabButton("Guild").ClassListContains(SocialHubTestHost.ActiveTabClass));
        }
    }
}

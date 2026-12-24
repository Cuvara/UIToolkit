namespace Cuvara.UIToolkit.Tests
{
    using System.Collections;
    using System.Collections.Generic;
    using Cuvara.UIToolkit.ViewModel;
    using NUnit.Framework;

    /// <summary>
    /// <see cref="BindableList{T}"/> as plain C#: every mutation raises exactly one change, and
    /// a no-op raises nothing — so a bound list view refreshes once per real change.
    /// </summary>
    public class BindableListTests
    {
        private static List<BindableListChange> Record(BindableList<string> list)
        {
            var changes = new List<BindableListChange>();
            list.Changed += changes.Add;
            return changes;
        }

        [Test]
        public void EachMutation_RaisesOneChange_WithItsIndex()
        {
            var list = new BindableList<string>();
            var changes = Record(list);

            list.Add("a");
            list.Add("b");
            list.Insert(0, "z");
            list[1] = "A";
            list.Move(0, 2);
            list.RemoveAt(0);

            Assert.That(changes.Count, Is.EqualTo(6));
            Assert.That(changes[0].Kind, Is.EqualTo(BindableListChangeKind.Add));
            Assert.That(changes[2].Index, Is.EqualTo(0));
            Assert.That(changes[3].Kind, Is.EqualTo(BindableListChangeKind.Replace));
            Assert.That(changes[4].Kind, Is.EqualTo(BindableListChangeKind.Move));
            Assert.That(changes[4].ToIndex, Is.EqualTo(2));
            Assert.That(changes[5].Kind, Is.EqualTo(BindableListChangeKind.Remove));
            Assert.That(list, Is.EqualTo(new[] { "b", "z" }));
        }

        [Test]
        public void NoOps_RaiseNothing()
        {
            var list = new BindableList<string>(new[] { "a" });
            var changes = Record(list);

            list[0] = "a";
            list.Move(0, 0);
            list.Remove("missing");
            new BindableList<string>().Clear();

            Assert.That(changes, Is.Empty);
        }

        [Test]
        public void ReplaceAll_RaisesASingleReset()
        {
            var list = new BindableList<string>(new[] { "a", "b" });
            var changes = Record(list);

            list.ReplaceAll(new[] { "x", "y", "z" });

            Assert.That(changes.Count, Is.EqualTo(1));
            Assert.That(changes[0].Kind, Is.EqualTo(BindableListChangeKind.Reset));
            Assert.That(list.Count, Is.EqualTo(3));
        }

        [Test]
        public void ReplaceAll_WithAQueryOverItself_SortsInsteadOfEmptying()
        {
            var list = new BindableList<string>(new[] { "c", "a", "b" });

            list.ReplaceAll(System.Linq.Enumerable.OrderBy(list, s => s));

            Assert.That(list, Is.EqualTo(new[] { "a", "b", "c" }));
        }

        [Test]
        public void TheNonGenericIList_IsTheSameList()
        {
            // ListView.itemsSource takes an IList; the View hands this instance over as-is.
            var list = new BindableList<string>();
            var changes = Record(list);
            IList untyped = list;

            untyped.Add("a");

            Assert.That(untyped.Count, Is.EqualTo(1));
            Assert.That(untyped[0], Is.EqualTo("a"));
            Assert.That(changes.Count, Is.EqualTo(1));
        }
    }
}

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintFilterTests
    {
        private static readonly string[] Names = { "Longhouse Big", "longhouse_small", "Stone Tower", "Dock", "Ældre Hall" };

        private static string[] Filter(string query) => BlueprintFilter.Apply(Names, name => name, query).ToArray();

        [TestMethod]
        public void EmptyQueryKeepsEverythingInOrder()
        {
            CollectionAssert.AreEqual(Names, Filter(""));
            CollectionAssert.AreEqual(Names, Filter("   "));
            CollectionAssert.AreEqual(Names, Filter(null));
        }

        [TestMethod]
        public void MatchesIgnoreCaseAndPosition()
        {
            CollectionAssert.AreEqual(new[] { "Longhouse Big", "longhouse_small" }, Filter("HOUSE"));
            CollectionAssert.AreEqual(new[] { "Stone Tower" }, Filter("tow"));
        }

        [TestMethod]
        public void EveryWordMustMatchInAnyOrder()
        {
            CollectionAssert.AreEqual(new[] { "longhouse_small" }, Filter("small long"));
            CollectionAssert.AreEqual(new string[0], Filter("long tower"));
        }

        [TestMethod]
        public void NonAsciiNamesMatch()
        {
            CollectionAssert.AreEqual(new[] { "Ældre Hall" }, Filter("ældre"));
        }

        private static readonly (string name, string[] tags)[] Tagged =
        {
            ("Longhouse", new[] { "large", "wood", "vikings" }),
            ("Watchtower", new[] { "small", "darkwood", "snap" }),
            ("Stone Keep", new[] { "large", "stone" }),
            ("Hut", new string[0]),
            ("Woodshed", null),
        };

        private static string[] Tags(string query) =>
            BlueprintFilter.Apply(Tagged, item => item.name, item => item.tags, query).Select(item => item.name).ToArray();

        [TestMethod]
        public void PlainWordsMatchNameOrTags()
        {
            CollectionAssert.AreEqual(new[] { "Longhouse", "Watchtower", "Woodshed" }, Tags("wood"));
            CollectionAssert.AreEqual(new[] { "Longhouse", "Stone Keep" }, Tags("LARGE"));
            CollectionAssert.AreEqual(new[] { "Watchtower" }, Tags("snap tower"));
            CollectionAssert.AreEqual(new string[0], Tags("snap stone"));
        }

        [TestMethod]
        public void TagWordsMatchTagsOnlyByPrefix()
        {
            // "wood" in a name or inside "darkwood" does not count for tag:wood.
            CollectionAssert.AreEqual(new[] { "Longhouse" }, Tags("tag:wood"));
            CollectionAssert.AreEqual(new[] { "Watchtower" }, Tags("TAG:dark"));
            CollectionAssert.AreEqual(new[] { "Stone Keep" }, Tags("tag:large keep"));
            CollectionAssert.AreEqual(new[] { "Longhouse", "Stone Keep" }, Tags("tag:large tag:"));
            CollectionAssert.AreEqual(new string[0], Tags("tag:longhouse"));
        }

        [TestMethod]
        public void BareTagPrefixKeepsEverything()
        {
            CollectionAssert.AreEqual(Tagged.Select(item => item.name).ToArray(), Tags("tag:"));
        }

        [TestMethod]
        public void ItemsWithoutTagsFailTagWords()
        {
            CollectionAssert.AreEqual(new string[0], Filter("tag:house"));
            Assert.IsTrue(BlueprintFilter.Matches("Hut", null, "hut"));
            Assert.IsFalse(BlueprintFilter.Matches("Hut", null, "tag:hut"));
            Assert.IsTrue(BlueprintFilter.Matches(null, new[] { "cosy" }, "cos"));
        }
    }
}

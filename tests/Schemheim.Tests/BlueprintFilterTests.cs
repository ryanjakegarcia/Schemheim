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
    }
}

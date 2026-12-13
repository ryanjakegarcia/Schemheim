using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class MissingPiecesTests
    {
        [TestMethod]
        public void NothingMissingSaysNothing()
        {
            Assert.AreEqual("", MissingPieces.Summary(new string[0]));
            Assert.AreEqual("", MissingPieces.Status(new string[0]));
        }

        [TestMethod]
        public void MostFrequentFirstThenByName()
        {
            var names = new[] { "b_roof", "a_wall", "c_beam", "c_beam", "c_beam", "a_wall" };
            Assert.AreEqual("c_beam ×3, a_wall ×2, b_roof", MissingPieces.Summary(names));
        }

        [TestMethod]
        public void LongListsAreCut()
        {
            var names = new[] { "a", "b", "c", "d", "e", "f" };
            Assert.AreEqual("a, b, c, d and 2 more", MissingPieces.Summary(names));
            Assert.AreEqual("a and 5 more", MissingPieces.Summary(names, 1));
            Assert.AreEqual("a and 5 more", MissingPieces.Summary(names, 0), "always names at least one");
        }

        [TestMethod]
        public void BlankNamesAreIgnoredAndCaseMatters()
        {
            var counts = MissingPieces.Count(new[] { "Wall", "wall", " ", null, "" });
            CollectionAssert.AreEqual(new[] { "Wall", "wall" }, counts.Select(pair => pair.Key).ToArray());
        }

        [TestMethod]
        public void StatusCountsEveryPiece()
        {
            Assert.AreEqual("1 piece unavailable: mod_gate. Install their mods; the game log lists all.",
                MissingPieces.Status(new[] { "mod_gate" }));
            StringAssert.StartsWith(MissingPieces.Status(new[] { "x", "x", "y" }), "3 pieces unavailable: x ×2, y.");
        }
    }
}

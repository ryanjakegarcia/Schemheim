using System;
using System.Collections.Generic;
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

        [TestMethod]
        public void StatusCanSayHowManyOfTheBlueprintThatIs()
        {
            Assert.AreEqual("2 of 40 pieces unavailable: mod_gate ×2. Install their mods; the game log lists all.",
                MissingPieces.Status(new[] { "mod_gate", "mod_gate" }, 40));
            StringAssert.StartsWith(MissingPieces.Status(new[] { "x" }, 1), "1 piece unavailable", "a total that adds nothing is left out");
        }

        [TestMethod]
        public void NoneShownNamesTheMissingPieces()
        {
            Assert.AreEqual("No pieces in this blueprint can be displayed. Missing: a ×2, b. Install the mods that add them.",
                MissingPieces.NoneShown(new[] { "b", "a", "a" }));
        }

        [TestMethod]
        public void UnknownKeepsFileOrderAndSkipsBlanks()
        {
            var known = new HashSet<string> { "wood_floor" };
            CollectionAssert.AreEqual(new[] { "mod_b", "mod_a", "mod_b" },
                MissingPieces.Unknown(new[] { "mod_b", "wood_floor", "", "mod_a", null, "mod_b" }, known.Contains).ToArray());
            Assert.ThrowsException<ArgumentNullException>(() => MissingPieces.Unknown(new string[0], null));
            Assert.ThrowsException<ArgumentNullException>(() => MissingPieces.Unknown(null, known.Contains));
        }

        [TestMethod]
        public void CheckCountsUnknownPiecesAndPicksTheMessage()
        {
            var known = new HashSet<string> { "wood_floor", "woodwall" };
            var names = new[] { "wood_floor", "woodwall", "mod_gate", "mod_gate", "mod_lamp", "wood_floor" };
            var check = MissingPieces.Check(names, known.Contains);
            Assert.IsFalse(check.AllKnown);
            Assert.IsFalse(check.NoneKnown);
            Assert.AreEqual(3, check.UnknownPieces);
            Assert.AreEqual(6, check.TotalPieces);
            CollectionAssert.AreEqual(new[] { new KeyValuePair<string, int>("mod_gate", 2), new KeyValuePair<string, int>("mod_lamp", 1) },
                check.Unknown.ToArray());
            Assert.AreEqual("3 of 6 pieces unavailable: mod_gate ×2, mod_lamp. Install their mods; the game log lists all.", check.Message);

            var none = MissingPieces.Check(new[] { "mod_gate" }, known.Contains);
            Assert.IsTrue(none.NoneKnown);
            StringAssert.StartsWith(none.Message, "No pieces in this blueprint can be displayed. Missing: mod_gate.");

            var all = MissingPieces.Check(new[] { "wood_floor", " " }, known.Contains);
            Assert.IsTrue(all.AllKnown);
            Assert.AreEqual(1, all.TotalPieces);
            Assert.AreEqual("", all.Message);
            Assert.AreEqual("", MissingPieces.Check(new string[0], known.Contains).Message);
        }

        [TestMethod]
        public void CheckWorksOnAParsedFixture()
        {
            Assert.IsTrue(BlueprintLibrary.TryLoad("resources/Cabin_Metadata.blueprint", out var document, out var error), error);
            var vanilla = new HashSet<string> { "wood_floor", "woodwall", "wood_door", "wood_pole2" };
            var check = MissingPieces.Check(document.Pieces.Select(piece => piece.name), vanilla.Contains);
            Assert.AreEqual("1 of 7 pieces unavailable: sign. Install their mods; the game log lists all.", check.Message);
        }
    }
}

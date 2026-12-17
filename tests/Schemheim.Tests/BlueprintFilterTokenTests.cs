using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintFilterTokenTests
    {
        private sealed class Item
        {
            public string Name;
            public string[] Tags;
            public BlueprintDetails Details;
        }

        private static PieceEntry Piece(string name, int i) =>
            PieceEntry.FromBlueprint(string.Format(CultureInfo.InvariantCulture, "{0};Building;{1};0;0;0;0;0;1;;1;1;1", name, i));

        private static BlueprintDetails Details(string creator, params (string name, int count)[] types)
        {
            var pieces = new List<PieceEntry>();
            foreach (var (name, count) in types)
                for (int i = 0; i < count; i++) pieces.Add(Piece(name, pieces.Count));
            return BlueprintDetails.From(new BlueprintDocument("test", pieces, new List<SnapPointEntry>(), creator, null, null));
        }

        private static readonly Item[] Items =
        {
            new Item { Name = "Longhouse", Tags = new[] { "large", "wood" },
                Details = Details("Ragnar", ("wood_wall", 120), ("wood_floor", 40), ("piece_chest", 2)) },
            new Item { Name = "Stone Tower", Tags = new[] { "medium", "stone" },
                Details = Details("Astrid", ("stone_wall_2x1", 60), ("stone_floor_2x2", 9)) },
            new Item { Name = "Dock", Tags = new[] { "small", "wood" }, Details = Details("ragnar the second", ("wood_pole", 12)) },
            // Not read yet: no details.
            new Item { Name = "Pending Hall", Tags = new[] { "hall" } },
        };

        private static string[] Filter(string query) =>
            BlueprintFilter.Apply(Items, item => item.Name, item => item.Tags, item => item.Details, query).Select(item => item.Name).ToArray();

        [TestMethod]
        public void PieceMatchesAnyPieceTypeContainingTheWord()
        {
            CollectionAssert.AreEqual(new[] { "Stone Tower" }, Filter("piece:stone"));
            CollectionAssert.AreEqual(new[] { "Longhouse" }, Filter("PIECE:chest"));
            CollectionAssert.AreEqual(new[] { "Longhouse", "Dock" }, Filter("piece:wood"));
        }

        [TestMethod]
        public void PieceCountsCompare()
        {
            CollectionAssert.AreEqual(new[] { "Longhouse" }, Filter("pieces>100"));
            CollectionAssert.AreEqual(new[] { "Stone Tower", "Dock" }, Filter("pieces<100"));
            CollectionAssert.AreEqual(new[] { "Stone Tower" }, Filter("pieces>=69 pieces<=69"));
            CollectionAssert.AreEqual(new[] { "Dock" }, Filter("pieces=12"));
            CollectionAssert.AreEqual(new[] { "Dock" }, Filter("pieces:12"));
        }

        [TestMethod]
        public void CreatorMatchesFromTheStart()
        {
            CollectionAssert.AreEqual(new[] { "Longhouse", "Dock" }, Filter("by:ragnar"));
            CollectionAssert.AreEqual(new[] { "Stone Tower" }, Filter("by:AST"));
            CollectionAssert.AreEqual(new string[0], Filter("by:second"));
        }

        [TestMethod]
        public void DashHidesWhatTheWordMatches()
        {
            CollectionAssert.AreEqual(new[] { "Stone Tower", "Pending Hall" }, Filter("-tag:wood"));
            CollectionAssert.AreEqual(new[] { "Longhouse", "Stone Tower", "Pending Hall" }, Filter("-dock"));
            CollectionAssert.AreEqual(new[] { "Dock" }, Filter("tag:wood -pieces>100"));
        }

        [TestMethod]
        public void UnreadBlueprintsMatchNoDetailWordButAreKeptByItsNegation()
        {
            Assert.IsFalse(Filter("piece:wood").Contains("Pending Hall"));
            Assert.IsFalse(Filter("pieces<1000").Contains("Pending Hall"));
            Assert.IsFalse(Filter("by:r").Contains("Pending Hall"));
            Assert.IsTrue(Filter("-piece:wood").Contains("Pending Hall"));
        }

        [TestMethod]
        public void WordsStillBeingTypedNarrowNothing()
        {
            foreach (string query in new[] { "piece:", "by:", "pieces>", "pieces<=", "pieces=", "-", "- -" })
                Assert.AreEqual(Items.Length, Filter(query).Length, query);
        }

        [TestMethod]
        public void WordsThatOnlyLookLikeTokensArePlainWords()
        {
            var names = new[] { "piecesofeight", "pieces>abc yard", "Mill" };
            CollectionAssert.AreEqual(new[] { "piecesofeight" }, BlueprintFilter.Apply(names, n => n, "piecesof").ToArray());
            CollectionAssert.AreEqual(new[] { "pieces>abc yard" }, BlueprintFilter.Apply(names, n => n, "pieces>abc").ToArray());
            // A name filter with no details (parked placements) treats detail words as unmatched.
            CollectionAssert.AreEqual(new string[0], BlueprintFilter.Apply(names, n => n, "pieces>1").ToArray());
        }
    }
}

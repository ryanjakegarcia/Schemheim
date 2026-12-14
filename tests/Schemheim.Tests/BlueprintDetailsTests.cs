using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintDetailsTests
    {
        private static PieceEntry Piece(string name, float x, float y, float z) =>
            PieceEntry.FromBlueprint(string.Format(CultureInfo.InvariantCulture, "{0};Building;{1};{2};{3};0;0;0;1;;1;1;1", name, x, y, z));

        private static BlueprintDocument Document(IEnumerable<PieceEntry> pieces, int snapPoints = 0,
            string creator = null, string description = null, string category = null) =>
            new BlueprintDocument("test", pieces.ToList(),
                Enumerable.Range(0, snapPoints).Select(i => SnapPointEntry.At(new Vector3(i, 0, 0))).ToList(),
                creator, description, category);

        private static BlueprintDetails House(Func<string, bool> known = null) => BlueprintDetails.From(Document(new[]
        {
            Piece("wood_floor", 0, 0, 0), Piece("wood_floor", 2, 0, 0), Piece("wood_wall", 0, 1, 4),
            Piece("wood_wall", 2, 1, 4), Piece("wood_wall", 4, 1, 4), Piece("mod_lamp", 4, 3.5f, 2),
        }, 2, "Ragnar", "A small hut.", "Houses"), known);

        [TestMethod]
        public void DimensionsAreThePositionSpreadPlusOneMetre()
        {
            var details = House();
            Assert.AreEqual(5f, details.Width, 1e-4);
            Assert.AreEqual(5f, details.Depth, 1e-4);
            Assert.AreEqual(4.5f, details.Height, 1e-4);
            Assert.AreEqual("5 x 5 x 4.5 m", details.Size);
        }

        [TestMethod]
        public void NegativeCoordinatesSpanAcrossTheOrigin()
        {
            var details = BlueprintDetails.From(Document(new[] { Piece("a", -6, -2, -3.5f), Piece("a", 4, 1, 1.5f), Piece("a", -1, 0, 0) }));
            Assert.AreEqual(11f, details.Width, 1e-4);
            Assert.AreEqual(6f, details.Depth, 1e-4);
            Assert.AreEqual(4f, details.Height, 1e-4);
        }

        [TestMethod]
        public void AllNegativeCoordinatesDoNotIncludeTheOrigin()
        {
            var details = BlueprintDetails.From(Document(new[] { Piece("a", -10, -5, -20), Piece("a", -8, -5, -18) }));
            Assert.AreEqual(3f, details.Width, 1e-4);
            Assert.AreEqual(3f, details.Depth, 1e-4);
            Assert.AreEqual(1f, details.Height, 1e-4);
        }

        [TestMethod]
        public void ASinglePieceIsOneMetreEachWay()
        {
            var details = BlueprintDetails.From(Document(new[] { Piece("stone_wall_2x1", 123, -45, 678) }));
            Assert.AreEqual("1 x 1 x 1 m", details.Size);
            Assert.AreEqual(1, details.Pieces);
            Assert.AreEqual(1, details.PieceTypes.Count);
            Assert.AreEqual("1 x 1 x 1 m, 1 piece", details.RowLine);
        }

        [TestMethod]
        public void AnEmptyBlueprintHasNoSize()
        {
            var details = BlueprintDetails.From(Document(Array.Empty<PieceEntry>()), _ => true);
            Assert.AreEqual(0f, details.Width);
            Assert.AreEqual(0f, details.Depth);
            Assert.AreEqual(0f, details.Height);
            Assert.AreEqual(0, details.Pieces);
            Assert.AreEqual(0, details.PieceTypes.Count);
            Assert.AreEqual("No pieces", details.RowLine);
            CollectionAssert.AreEqual(new[] { "No pieces" }, details.Lines().ToArray());
            Assert.AreEqual("", details.Badge);
        }

        [TestMethod]
        public void NonFinitePositionsAreLeftOutOfTheSizeButCounted()
        {
            var odd = Piece("a", 0, 0, 0);
            odd.posX = float.NaN;
            var far = Piece("a", 0, 0, 0);
            far.posY = float.PositiveInfinity;
            var details = BlueprintDetails.From(Document(new[] { Piece("a", 0, 0, 0), Piece("a", 3, 0, 0), odd, far }));
            Assert.AreEqual(4f, details.Width, 1e-4);
            Assert.AreEqual(1f, details.Height, 1e-4);
            Assert.AreEqual(4, details.Pieces);
        }

        [TestMethod]
        public void CountsPiecesSnapPointsAndTypesMostFrequentFirst()
        {
            var details = House();
            Assert.AreEqual(6, details.Pieces);
            Assert.AreEqual(2, details.SnapPoints);
            CollectionAssert.AreEqual(new[] { "wood_wall", "wood_floor", "mod_lamp" }, details.PieceTypes.Select(type => type.Key).ToArray());
            CollectionAssert.AreEqual(new[] { 3, 2, 1 }, details.PieceTypes.Select(type => type.Value).ToArray());
        }

        [TestMethod]
        public void KeepsTheHeaderMetadata()
        {
            var details = House();
            Assert.AreEqual("Ragnar", details.Creator);
            Assert.AreEqual("A small hut.", details.Description);
            Assert.AreEqual("Houses", details.Category);
        }

        [TestMethod]
        public void CountsUnavailablePiecesThroughTheKnownCheck()
        {
            var details = House(name => name.StartsWith("wood_", StringComparison.Ordinal));
            Assert.IsTrue(details.Checked);
            Assert.AreEqual(1, details.UnavailablePieces);
            Assert.AreEqual(1, details.UnavailableTypes);
            Assert.AreEqual("mod_lamp", details.UnavailableSummary);
            Assert.AreEqual("1 unavailable", details.Badge);
            Assert.AreEqual("1 piece unavailable: mod_lamp", details.Lines().Last());
        }

        [TestMethod]
        public void UnavailableCountsEveryPieceOfEachMissingType()
        {
            var details = House(name => name == "mod_lamp");
            Assert.AreEqual(5, details.UnavailablePieces);
            Assert.AreEqual(2, details.UnavailableTypes);
            Assert.AreEqual("5 unavailable", details.Badge);
            Assert.AreEqual("wood_wall ×3, wood_floor ×2", details.UnavailableSummary);
        }

        [TestMethod]
        public void EveryPieceKnownShowsNoBadge()
        {
            var details = House(_ => true);
            Assert.IsTrue(details.Checked);
            Assert.AreEqual(0, details.UnavailablePieces);
            Assert.AreEqual("", details.Badge);
            Assert.IsFalse(details.Lines().Any(line => line.Contains("unavailable")));
        }

        [TestMethod]
        public void WithoutTheGamePieceListNothingIsCountedUntilRechecked()
        {
            var details = House();
            Assert.IsFalse(details.Checked);
            Assert.AreEqual(0, details.UnavailablePieces);
            Assert.AreEqual("", details.Badge);
            details.Recheck(name => name != "mod_lamp");
            Assert.IsTrue(details.Checked);
            Assert.AreEqual("1 unavailable", details.Badge);
            details.Recheck(null);
            Assert.IsFalse(details.Checked);
            Assert.AreEqual("", details.Badge);
        }

        [TestMethod]
        public void BlankPieceNamesAreNeitherTypesNorUnavailable()
        {
            var blank = Piece("x", 1, 0, 0);
            blank.name = " ";
            var details = BlueprintDetails.From(Document(new[] { Piece("a", 0, 0, 0), blank }), _ => false);
            Assert.AreEqual(2, details.Pieces);
            Assert.AreEqual(1, details.PieceTypes.Count);
            Assert.AreEqual(1, details.UnavailablePieces);
        }

        [TestMethod]
        public void MissingMetadataLeavesItsLineOut()
        {
            var details = BlueprintDetails.From(Document(new[] { Piece("a", 0, 0, 0), Piece("b", 1, 0, 0) }), _ => true);
            Assert.AreEqual("", details.Creator);
            Assert.AreEqual("", details.Description);
            Assert.AreEqual("", details.Category);
            CollectionAssert.AreEqual(new[] { "2 x 1 x 1 m | 2 pieces, 2 types" }, details.Lines().ToArray());
        }

        [TestMethod]
        public void PartialMetadataListsOnlyWhatIsThere()
        {
            var details = BlueprintDetails.From(Document(new[] { Piece("a", 0, 0, 0) }, category: "Defense"));
            Assert.AreEqual("Category: Defense", details.Lines()[1]);
            details = BlueprintDetails.From(Document(new[] { Piece("a", 0, 0, 0) }, creator: "Sigrid", description: "Gate"));
            Assert.AreEqual("By Sigrid | Gate", details.Lines()[1]);
        }

        [TestMethod]
        public void FormatsAllLines()
        {
            var lines = House(name => name != "mod_lamp").Lines();
            CollectionAssert.AreEqual(new[]
            {
                "5 x 5 x 4.5 m | 6 pieces, 3 types | 2 snap points",
                "By Ragnar | Category: Houses | A small hut.",
                "1 piece unavailable: mod_lamp",
            }, lines.ToArray());
            Assert.AreEqual("5 x 5 x 4.5 m, 6 pieces", House().RowLine);
        }

        [TestMethod]
        public void SingularCounts()
        {
            var details = BlueprintDetails.From(Document(new[] { Piece("a", 0, 0, 0) }, 1));
            Assert.AreEqual("1 x 1 x 1 m | 1 piece, 1 type | 1 snap point", details.Lines()[0]);
        }

        [TestMethod]
        public void LongDescriptionsAreTruncatedToOneLine()
        {
            string description = "First line of a long story.\n\n  Second line\twith tabs. " + new string('x', 300);
            var details = BlueprintDetails.From(Document(new[] { Piece("a", 0, 0, 0) }, description: description));
            var lines = details.Lines(60);
            Assert.AreEqual(2, lines.Count);
            Assert.AreEqual(60, lines[1].Length);
            Assert.IsTrue(lines[1].StartsWith("First line of a long story. Second line with tabs. x", StringComparison.Ordinal), lines[1]);
            Assert.IsTrue(lines[1].EndsWith("...", StringComparison.Ordinal));
            Assert.IsFalse(lines[1].Contains("\n"));
            Assert.IsTrue(details.Lines().All(line => line.Length <= BlueprintDetails.DefaultLineLength));
            // The full description stays available.
            Assert.IsTrue(details.Description.Contains("\n"));
        }

        [TestMethod]
        public void ALongUnavailableListIsTruncatedToo()
        {
            var pieces = Enumerable.Range(0, 30).Select(i => Piece("some_very_long_modded_piece_name_" + i, i, 0, 0));
            var details = BlueprintDetails.From(Document(pieces), _ => false);
            Assert.AreEqual("30 unavailable", details.Badge);
            Assert.IsTrue(details.Lines(80).All(line => line.Length <= 80));
            Assert.IsTrue(details.Lines(80).Last().StartsWith("30 pieces unavailable: ", StringComparison.Ordinal));
        }

        [TestMethod]
        public void TruncateKeepsShortTextAndNeverSplitsASurrogatePair()
        {
            Assert.AreEqual("short", BlueprintDetails.Truncate("short", 10));
            Assert.AreEqual("exactly10!", BlueprintDetails.Truncate("exactly10!", 10));
            Assert.AreEqual("abcd...", BlueprintDetails.Truncate("abcdefghijk", 7));
            Assert.AreEqual("ab...", BlueprintDetails.Truncate("ab\U0001F600cdefgh", 6));
            Assert.AreEqual("", BlueprintDetails.Truncate(null, 5));
            // A tiny limit still yields at least one character and the ellipsis.
            Assert.AreEqual("5...", House().Lines(1)[0]);
        }

        [TestMethod]
        public void OneLineCollapsesWhitespace()
        {
            Assert.AreEqual("a b c", BlueprintDetails.OneLine("  a\r\n\r\nb \t c  "));
            Assert.AreEqual("", BlueprintDetails.OneLine(" \n "));
            Assert.AreEqual("", BlueprintDetails.OneLine(null));
        }

        [TestMethod]
        public void FormattingIsInvariantUnderGermanCulture()
        {
            var previous = Thread.CurrentThread.CurrentCulture;
            var previousUi = Thread.CurrentThread.CurrentUICulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = new CultureInfo("de-DE");
                var details = BlueprintDetails.From(Document(new[] { Piece("a", 0, 0, 0), Piece("a", 1.5f, 2.2f, 10.8f) },
                    1200), _ => false);
                Assert.AreEqual("2.5 x 11.8 x 3.2 m", details.Size);
                Assert.AreEqual("2.5 x 11.8 x 3.2 m | 2 pieces, 1 type | 1200 snap points", details.Lines()[0]);
                Assert.AreEqual("2 unavailable", details.Badge);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
                Thread.CurrentThread.CurrentUICulture = previousUi;
            }
        }

        [TestMethod]
        public void ParsedFilesGiveTheSameDetails()
        {
            string[] lines =
            {
                "#Name:Tower", "#Creator:Astrid", "#Description:\"Tall\"", "#Category:Defense", "#SnapPoints", "0;0;0", "1;0;0",
                "#Pieces", "stone_wall_2x1;Building;-2;0;-2;0;0;0;1;;1;1;1", "stone_wall_2x1;Building;2;8;2;0;0;0;1;;1;1;1",
            };
            Assert.IsTrue(BlueprintDocument.TryParse("tower", lines, false, out var document, out var error), error);
            var details = BlueprintDetails.From(document, _ => true);
            Assert.AreEqual("5 x 5 x 9 m", details.Size);
            Assert.AreEqual(2, details.SnapPoints);
            Assert.AreEqual("Astrid", details.Creator);
            Assert.AreEqual("Defense", details.Category);
            Assert.AreEqual("Tall", details.Description);
        }

        [TestMethod]
        public void NullDocumentThrows()
        {
            Assert.ThrowsException<ArgumentNullException>(() => BlueprintDetails.From(null));
        }
    }
}

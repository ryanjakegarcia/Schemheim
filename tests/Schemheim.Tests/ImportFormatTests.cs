using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;

namespace PlanBuildTest
{
    // Fixture files in resources/ cover the community formats: PlanBuild .blueprint (piece line
    // versions 1 and 2, with metadata, snap points and terrain), the Infinity Hammer / Expand World
    // extensions of it, and BuildShare .vbuild.
    [TestClass]
    public class ImportFormatTests
    {
        private const string Floor = "wood_floor;Building;1;2;3;0;0;0;1;\"\";1;1;1";
        private string directory;
        [TestInitialize] public void Setup() => directory = Path.Combine(Path.GetTempPath(), "schemheim-import-test-" + Guid.NewGuid());
        [TestCleanup] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

        private static BlueprintDocument Load(string file)
        {
            Assert.IsTrue(BlueprintLibrary.TryLoad(Path.Combine("resources", file), out var document, out var error), error);
            return document;
        }

        private static BlueprintDocument Parse(params string[] lines)
        {
            Assert.IsTrue(BlueprintDocument.TryParse("file", lines, false, out var document, out var error), error);
            return document;
        }

        private static string Fails(bool vbuild, params string[] lines)
        {
            Assert.IsFalse(BlueprintDocument.TryParse("file", lines, vbuild, out var document, out var error));
            Assert.IsNull(document);
            return error;
        }

        [TestMethod]
        public void PlanBuildHeadersAreKept()
        {
            var document = Load("Cabin_Metadata.blueprint");
            Assert.AreEqual("Hillside Cabin", document.Name);
            Assert.AreEqual("Ragnhild", document.Creator);
            Assert.AreEqual("A two-room cabin for the Meadows.\nLay the floor first, then the walls.", document.Description);
            Assert.AreEqual("Houses", document.Category);
            Assert.AreEqual(7, document.Pieces.Count);
            Assert.AreEqual(3, document.SnapPoints.Count);
            Assert.AreEqual(2, document.TerrainRows, "#Terrain rows are counted, not read as pieces");
            Assert.AreEqual(1.5f, document.Pieces[6].scaleY);
            Assert.AreEqual("0", document.Pieces[4].additionalInfo);
        }

        [TestMethod]
        public void SignTextKeepsItsCommas()
        {
            var cabin = Load("Cabin_Metadata.blueprint");
            Assert.AreEqual("Welcome, traveler", cabin.Pieces.Single(piece => piece.name == "sign").additionalInfo);
            var tower = Load("Watchtower_InfinityHammer.blueprint");
            Assert.AreEqual("Swamp ahead, bring poison resist", tower.Pieces.Single(piece => piece.name == "sign").additionalInfo);
        }

        [TestMethod]
        public void LegacyMultiLineDescriptionSectionIsKept()
        {
            Assert.IsTrue(BlueprintDocument.TryParse("box", File.ReadLines("resources/TestBox_V2.blueprint"), false,
                out var document, out var error), error);
            Assert.AreEqual("Description with\nnewlines and such :)", document.Description);
            Assert.AreEqual("", document.Creator);
            Assert.AreEqual("", document.Category);
        }

        [TestMethod]
        public void PlainTextDescriptionFromOlderPlanBuild()
        {
            Assert.AreEqual("Just text, no quotes", Parse("#Description:Just text, no quotes", Floor).Description);
            Assert.AreEqual("\"half quoted", Parse("#Description:\"half quoted", Floor).Description);
            Assert.AreEqual("", Parse("#Description:\"\"", Floor).Description);
        }

        [TestMethod]
        public void VersionOneLinesWithCommaDecimalsLoad()
        {
            var document = Load("Shed_V1_CommaDecimals.blueprint");
            Assert.AreEqual("Shed_V1_CommaDecimals", document.Name, "no #Name falls back to the file name");
            Assert.AreEqual(5, document.Pieces.Count);
            Assert.AreEqual(1.5f, document.Pieces[1].posY);
            Assert.AreEqual(3.25f, document.Pieces[3].posY);
            Assert.AreEqual(1f, document.Pieces[0].scaleX, "version 1 lines have no scale");
            Assert.AreEqual(0, document.SnapPoints.Count);
            Assert.AreEqual(0, document.TerrainRows);
            Assert.AreEqual("", document.Creator + document.Description + document.Category);
        }

        [TestMethod]
        public void InfinityHammerExtensionsLoad()
        {
            var document = Load("Watchtower_InfinityHammer.blueprint");
            Assert.AreEqual("Watchtower", document.Name);
            Assert.AreEqual("Infinity Hammer", document.Creator);
            Assert.AreEqual("Lookout over the swamp edge", document.Description);
            Assert.AreEqual("InfinityHammer", document.Category);
            CollectionAssert.AreEqual(new[] { "wood_pole_log_4", "wood_pole_log_4", "wood_floor", "sign", "Pickable_Mushroom" },
                document.Pieces.Select(piece => piece.name).ToArray(),
                "the center marker is dropped, the unknown section is skipped and terrain rows are not pieces");
            Assert.AreEqual(1, document.SnapPoints.Count, "a comment inside #SnapPoints is ignored");
            Assert.AreEqual(4, document.TerrainRows);
            Assert.AreEqual(4f, document.Pieces[2].posY);
            Assert.AreEqual(1f, document.Pieces[2].scaleZ, "data and chance columns after the scale are ignored");
            Assert.AreEqual("", document.Pieces[0].category);
        }

        [TestMethod]
        public void BuildShareFileLoads()
        {
            var document = Load("Dock_BuildShare.vbuild");
            Assert.AreEqual("Dock_BuildShare", document.Name);
            Assert.AreEqual(7, document.Pieces.Count);
            var beam = document.Pieces[4];
            Assert.AreEqual("wood_beam", beam.name);
            Assert.AreEqual(0f, beam.rotX, "an empty field between two spaces is zero");
            Assert.AreEqual(-0.7071068f, beam.rotY, 0.0001f);
            Assert.AreEqual(0.7071068f, beam.rotW, 0.0001f);
            Assert.AreEqual(1f, beam.posY);
            Assert.AreEqual(-2.5f, document.Pieces[5].posZ);
            Assert.AreEqual(3f, document.Pieces[6].posX, "Infinity Hammer data and chance columns are ignored");
            Assert.AreEqual("", document.Creator);
        }

        [TestMethod]
        public void HeadersIgnoreCase()
        {
            var document = Parse("#name:Lower", "#creator:me", "#category:Walls", "#snappoints", "1;2;3", "#PIECES", Floor);
            Assert.AreEqual("Lower", document.Name);
            Assert.AreEqual("me", document.Creator);
            Assert.AreEqual("Walls", document.Category);
            Assert.AreEqual(1, document.SnapPoints.Count);
            Assert.AreEqual(1, document.Pieces.Count);
        }

        [TestMethod]
        public void MetadataRoundTripsThroughSerialize()
        {
            var first = Load("Cabin_Metadata.blueprint");
            var lines = first.Serialize().ToList();
            CollectionAssert.AreEqual(new[] { "#Name:Hillside Cabin", "#Creator:Ragnhild",
                "#Description:\"A two-room cabin for the Meadows.\\nLay the floor first, then the walls.\"", "#Category:Houses", "#SnapPoints" },
                lines.Take(5).ToArray());
            Assert.IsTrue(BlueprintDocument.TryParse("copy", lines, false, out var second, out var error), error);
            Assert.AreEqual(first.Name, second.Name);
            Assert.AreEqual(first.Creator, second.Creator);
            Assert.AreEqual(first.Description, second.Description);
            Assert.AreEqual(first.Category, second.Category);
            Assert.AreEqual(first.Pieces.Count, second.Pieces.Count);
            Assert.AreEqual(first.SnapPoints.Count, second.SnapPoints.Count);
            Assert.AreEqual("Welcome, traveler", second.Pieces[5].additionalInfo);
        }

        [TestMethod]
        public void FilesWithoutMetadataSerializeAsBefore()
        {
            var document = Parse("#Name:Plain", "#Pieces", Floor);
            CollectionAssert.AreEqual(new[] { "#Name:Plain", "#Pieces", document.Pieces[0].line }, document.Serialize().ToArray());
        }

        [TestMethod]
        public void MetadataIsOneLineExceptTheDescription()
        {
            var document = new BlueprintDocument("n", Parse(Floor).Pieces, null, "two\nlines", "  a\nb  ", "x\r\ny");
            Assert.AreEqual("two lines", document.Creator);
            Assert.AreEqual("a\nb", document.Description);
            Assert.AreEqual("x y", document.Category);
            Assert.IsTrue(document.Serialize().All(line => !line.Contains('\n')));
        }

        [TestMethod]
        public void MirrorAndCopyKeepMetadata()
        {
            var cabin = Load("Cabin_Metadata.blueprint");
            var mirrored = BlueprintMirror.Apply(cabin);
            Assert.AreEqual(cabin.Creator, mirrored.Creator);
            Assert.AreEqual(cabin.Description, mirrored.Description);
            Assert.AreEqual(cabin.Category, mirrored.Category);

            Assert.IsTrue(BlueprintLibrary.TryWriteCopy(directory, mirrored, "mirrored", out var name, out var error), error);
            Assert.IsTrue(BlueprintLibrary.TryLoad(Path.Combine(directory, name + ".blueprint"), out var copy, out error), error);
            Assert.AreEqual("Hillside Cabin mirrored", copy.Name);
            Assert.AreEqual("Ragnhild", copy.Creator);
            Assert.AreEqual(cabin.Description, copy.Description);
            Assert.AreEqual("Houses", copy.Category);
        }

        [TestMethod]
        public void CrlfAndByteOrderMarkLoad()
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "Windows.blueprint");
            string text = string.Join("\r\n", "#Name:Saved on Windows", "#Category:Houses", "#Pieces", Floor, Floor) + "\r\n";
            File.WriteAllText(path, text, new UTF8Encoding(true));
            Assert.AreEqual(0xEF, File.ReadAllBytes(path)[0], "the fixture starts with a UTF-8 byte order mark");
            Assert.IsTrue(BlueprintLibrary.TryLoad(path, out var document, out var error), error);
            Assert.AreEqual("Saved on Windows", document.Name);
            Assert.AreEqual("Houses", document.Category);
            Assert.AreEqual(2, document.Pieces.Count);
        }

        [TestMethod]
        public void LinesSplitOnLineFeedOnlyStillParse()
        {
            // A byte order mark and carriage returns left in the lines, as when text is split on '\n' by hand.
            var lines = ("﻿#Name:Split\r\n#SnapPoints\r\n1;2;3\r\n#Pieces\r\n" + Floor + "\r\n").Split('\n');
            var document = Parse(lines);
            Assert.AreEqual("Split", document.Name);
            Assert.AreEqual(1, document.SnapPoints.Count);
            Assert.AreEqual(1, document.Pieces.Count);
        }

        [TestMethod]
        public void TrailingSpacesAndTabsAreIgnored()
        {
            var document = Parse("#Name:Spaced   ", "#Pieces  ", Floor + "   ", "\t" + Floor + "\t", "   ");
            Assert.AreEqual("Spaced", document.Name);
            Assert.AreEqual(2, document.Pieces.Count);
            Assert.AreEqual(3f, document.Pieces[1].posZ);

            Assert.IsTrue(BlueprintDocument.TryParse("v", new[] { "wood_floor 0 0 0 1 4 5 6   " }, true, out var vbuild, out var error), error);
            Assert.AreEqual(6f, vbuild.Pieces[0].posZ);
        }

        [TestMethod]
        public void CommentLinesAreIgnoredAnywhere()
        {
            var document = Parse("# made by hand", "#", "#Pieces", "# ground floor", Floor, "#\tnote", Floor);
            Assert.AreEqual(2, document.Pieces.Count);
        }

        [TestMethod]
        public void UnknownSectionsAreSkippedUntilTheNextKnownHeader()
        {
            var document = Parse("#Pieces", Floor, "#Thumbnail", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk",
                "#Pieces", Floor);
            Assert.AreEqual(2, document.Pieces.Count);
            Assert.AreEqual(1, document.SkippedRows);
        }

        [TestMethod]
        public void AWordHeaderInsidePiecesSkipsAndCountsTheRowsAfterIt()
        {
            var document = Parse("#Pieces", Floor, "#Floor2", Floor, Floor);
            Assert.AreEqual(1, document.Pieces.Count);
            Assert.AreEqual(2, document.SkippedRows);
            Assert.AreEqual(0, Parse("#Pieces", Floor, "# Floor2", Floor).SkippedRows);
        }

        [TestMethod]
        public void RowsAfterAnUnknownKeyValueHeaderAreSkippedAndCounted()
        {
            var document = Parse("#Pieces", Floor, "#Version:2", Floor, Floor);
            Assert.AreEqual(1, document.Pieces.Count);
            Assert.AreEqual(2, document.SkippedRows);
        }

        [TestMethod]
        public void AKeyValueLineEndsADescriptionBlock()
        {
            var document = Parse("#Description", "a", "#Version:2", "#Pieces", Floor);
            Assert.AreEqual("a", document.Description);
            Assert.AreEqual(1, document.Pieces.Count);
        }

        [TestMethod]
        public void PiecesOnlyUnderUnknownHeadersNameTheSkippedRows()
        {
            Assert.IsFalse(BlueprintDocument.TryParse("x", new[] { "#Name:x", "#Version:2", Floor }, false, out _, out var error));
            StringAssert.Contains(error, "1 row under unknown # headers were skipped");
            Assert.IsFalse(BlueprintDocument.TryParse("x", new[] { "#Name:x" }, false, out _, out error));
            StringAssert.Contains(error, "contains no building pieces");
        }

        [TestMethod]
        public void HashLinesInsideADescriptionBlockStayInTheDescription()
        {
            var document = Parse("#Description", "Two floors", "#2 walls on top", "#Pieces", Floor);
            Assert.AreEqual("Two floors\n#2 walls on top", document.Description);
            Assert.AreEqual(1, document.Pieces.Count);
        }

        [TestMethod]
        public void MetadataAfterTerrainDoesNotResumeTerrainOrPieces()
        {
            var document = Parse("#Pieces", Floor, "#TerrainHeight:0,0,0;0;1", "1;2", "#Category:late", "3;4", "#Pieces", Floor);
            Assert.AreEqual(2, document.Pieces.Count);
            Assert.AreEqual(1, document.TerrainRows);
            Assert.AreEqual("late", document.Category);
        }

        [TestMethod]
        public void MissingSectionsAreFine()
        {
            Assert.AreEqual(1, Parse(Floor).Pieces.Count, "pieces without any header");
            Assert.AreEqual(0, Parse("#SnapPoints", "#Pieces", Floor).SnapPoints.Count, "an empty snap point section");
            Assert.AreEqual(1, Parse("#Name:Only name", Floor).Pieces.Count, "metadata keeps the default piece section");
            Assert.AreEqual("file", Parse("#Name:", Floor).Name, "an empty #Name keeps the file name");
            StringAssert.Contains(Fails(false, "#Name:Empty", "#Creator:me", "#Pieces"), "no building pieces");
            StringAssert.Contains(Fails(false, "#Pieces", "piece_bpcenterpoint;;0;0;0;0;0;0;1;;1;1;1;"), "no building pieces");
        }

        [DataTestMethod]
        [DataRow("hello world", "found 1")]
        [DataRow("wood_floor;Building;1;2", "found 4")]
        [DataRow("wood_floor;Building;one;2;3;0;0;0;1;;1;1;1", "'one' in field 3 is not a number")]
        [DataRow("wood_floor;Building;1;2;3;0;0;0;1;;1;x;1", "'x' in field 12")]
        public void GarbagePieceLinesNameTheirLine(string garbage, string reason)
        {
            string error = Fails(false, "#Name:Bad", "# comment", "#Pieces", Floor, garbage, Floor);
            StringAssert.Contains(error, "line 5");
            StringAssert.Contains(error, reason);
        }

        [TestMethod]
        public void GarbageVBuildAndSnapPointLinesNameTheirLine()
        {
            string vbuild = Fails(true, "wood_floor 0 0 0 1 4 5 6", "wood_floor 0 0 0 1 4 5");
            StringAssert.Contains(vbuild, "line 2");
            StringAssert.Contains(vbuild, "found 7");
            StringAssert.Contains(Fails(true, "wood_floor 0 0 zero 1 4 5 6"), "'zero' in field 4");
            StringAssert.Contains(Fails(false, "#SnapPoints", "1;2;3", "1;2", "#Pieces", Floor), "snap point on line 3");
            StringAssert.Contains(Fails(false, Floor, "wood_floor;Building;1;2;3;0;0;0;1;;0;1;1"), "Invalid piece transform on line 2");
        }

        [TestMethod]
        public void ParsingIgnoresTheCurrentCulture()
        {
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                var cabin = Load("Cabin_Metadata.blueprint");
                Assert.AreEqual(1.5f, cabin.Pieces[5].posY);
                Assert.AreEqual(-4.371139E-08f, cabin.Pieces[5].rotW, 1e-12f);
                Assert.AreEqual(1.5f, cabin.Pieces[6].scaleY);
                Assert.AreEqual(4f, cabin.SnapPoints[1].Position.x);
                var shed = Load("Shed_V1_CommaDecimals.blueprint");
                Assert.AreEqual(0.25f, shed.Pieces[4].posY);
                var dock = Load("Dock_BuildShare.vbuild");
                Assert.AreEqual(0.5f, dock.Pieces[5].posY);
                // Written back with decimal points, never the culture's comma.
                Assert.IsTrue(cabin.Pieces[6].line.Contains(";1.5;"), cabin.Pieces[6].line);
                Assert.IsTrue(BlueprintDocument.TryParse("copy", cabin.Serialize(), false, out var copy, out var error), error);
                Assert.AreEqual(1.5f, copy.Pieces[5].posY);
            }
            finally { CultureInfo.CurrentCulture = previous; }
        }

        [TestMethod]
        public void PieceLinesShorterThanVersionTwoReadDefaultScale()
        {
            var entry = PieceEntry.FromBlueprint("wood_floor;Building;1;2;3;0;0;0;1");
            Assert.AreEqual(1f, entry.scaleX);
            Assert.IsNull(entry.additionalInfo);
            Assert.AreEqual(1f, PieceEntry.FromBlueprint("wood_floor;Building;1;2;3;0;0;0;1;;2").scaleZ);
            Assert.AreEqual(2f, PieceEntry.FromBlueprint("wood_floor;Building;1;2;3;0;0;0;1;;2").scaleX);
        }

        [TestMethod]
        public void SavedPlacementsFitTheLargestBlueprintWithMetadata()
        {
            Assert.AreEqual(BlueprintDocument.MaxPieces + BlueprintDocument.MaxSnapPoints + BlueprintDocument.MaxHeaderLines +
                BlueprintDocument.MaxTerrainLines + BlueprintDocument.MaxUnknownLines, BlueprintDocument.MaxSerializedLines);
            var document = new BlueprintDocument("n", Parse(Floor).Pieces, null, "c", "d", "k");
            Assert.AreEqual(BlueprintDocument.MaxHeaderLines - 1, document.Serialize().Count(line => line.StartsWith("#")),
                "every header but #SnapPoints, which only appears with snap points");
        }
    }
}

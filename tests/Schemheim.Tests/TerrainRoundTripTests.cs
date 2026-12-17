using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    // Terrain sections are not applied, but copies and saved placements keep them as read.
    [TestClass]
    public class TerrainRoundTripTests
    {
        private const string Floor = "wood_floor;Building;1;2;3;0;0;0;1;\"\";1;1;1";

        private static readonly string[] CabinTerrain =
            { "#Terrain", "square;1;-0.5;1;2;0;0.5;", "circle;3;-0.5;1;1.5;45;0;paved" };

        private static readonly string[] WatchtowerTerrain =
        {
            "#TerrainHeight:0,0,0;0;1", "1;;3", "4;5;6",
            "#TerrainPaint:0,0,0;0;1", "1:0:0:1;;0:1:0:1", "0:0:1:1;1:1:1:1;0:0:0:1",
        };

        private string directory;
        [TestInitialize] public void Setup() => directory = Path.Combine(Path.GetTempPath(), "schemheim-terrain-test-" + Guid.NewGuid());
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

        // The terrain lines of a fixture file, as its raw bytes hold them.
        private static string[] FileTerrain(string file, string[] expected)
        {
            var lines = File.ReadAllLines(Path.Combine("resources", file));
            return lines.Where(line => expected.Contains(line)).ToArray();
        }

        [DataTestMethod]
        [DataRow("Cabin_Metadata.blueprint", 2)]
        [DataRow("Watchtower_InfinityHammer.blueprint", 4)]
        public void CopiesKeepTerrainLinesByteForByte(string file, int rows)
        {
            string[] expected = file.StartsWith("Cabin") ? CabinTerrain : WatchtowerTerrain;
            CollectionAssert.AreEqual(expected, FileTerrain(file, expected), "the fixture holds these lines");
            var document = Load(file);
            Assert.IsTrue(document.TerrainKept);
            CollectionAssert.AreEqual(expected, document.TerrainLines.ToArray());

            Assert.IsTrue(BlueprintLibrary.TryWriteCopy(directory, document, "copy", out var name, out var error), error);
            var written = File.ReadAllLines(Path.Combine(directory, name + ".blueprint"));
            // Kept unknown sections (the Infinity Hammer fixture has one) come after the terrain.
            var tail = written.Take(written.Length - document.UnknownLines.Count).Skip(written.Length - document.UnknownLines.Count - expected.Length).ToArray();
            CollectionAssert.AreEqual(expected.Select(Encoding.UTF8.GetBytes).SelectMany(b => b).ToArray(),
                tail.Select(Encoding.UTF8.GetBytes).SelectMany(b => b).ToArray(), "terrain follows #Pieces unchanged");
            Assert.AreEqual(document.Pieces.Count, written.SkipWhile(line => line != "#Pieces").Skip(1).Count() - expected.Length - document.UnknownLines.Count);

            Assert.IsTrue(BlueprintLibrary.TryLoad(Path.Combine(directory, name + ".blueprint"), out var copy, out error), error);
            Assert.AreEqual(rows, copy.TerrainRows);
            CollectionAssert.AreEqual(expected, copy.TerrainLines.ToArray());
            Assert.AreEqual(document.Pieces.Count, copy.Pieces.Count, "terrain rows are not read back as pieces");
            CollectionAssert.AreEqual(document.Serialize().Skip(1).ToList(), copy.Serialize().Skip(1).ToList(),
                "a copy of the copy is the same past its name");
        }

        [TestMethod]
        public void TerrainLinesAreKeptUntrimmed()
        {
            var document = Parse("#Pieces", Floor, "  #Terrain  ", "\tsquare;1;0;1;2;0;0.5;  ", "", "# comment", "circle;1");
            CollectionAssert.AreEqual(new[] { "  #Terrain  ", "\tsquare;1;0;1;2;0;0.5;  ", "circle;1" }, document.TerrainLines.ToArray(),
                "blank lines and comments are not rows");
            Assert.AreEqual(2, document.TerrainRows);
        }

        [TestMethod]
        public void MaterialSwapCopiesKeepTerrain()
        {
            var cabin = Load("Cabin_Metadata.blueprint");
            var swapped = cabin.With(cabin.Name, cabin.Pieces.Take(3).ToList(), cabin.SnapPoints);
            CollectionAssert.AreEqual(CabinTerrain, swapped.TerrainLines.ToArray());
            Assert.AreEqual(2, swapped.TerrainRows);
        }

        [TestMethod]
        public void MirrorDropsTerrainButKeepsTheCount()
        {
            foreach (string file in new[] { "Cabin_Metadata.blueprint", "Watchtower_InfinityHammer.blueprint" })
            {
                var document = Load(file);
                var mirrored = BlueprintMirror.Apply(document);
                Assert.AreEqual(0, mirrored.TerrainLines.Count, file);
                Assert.AreEqual(document.TerrainRows, mirrored.TerrainRows, file);
                Assert.IsFalse(mirrored.TerrainKept, file);
                Assert.IsFalse(mirrored.Serialize().Any(line => line.StartsWith("#Terrain", StringComparison.OrdinalIgnoreCase)), file);
                Assert.AreEqual(0, BlueprintMirror.Apply(mirrored).TerrainLines.Count, "mirroring back does not bring it back");

                Assert.IsTrue(BlueprintLibrary.TryWriteCopy(directory, mirrored, "mirrored", out var name, out var error), error);
                Assert.IsTrue(BlueprintLibrary.TryLoad(Path.Combine(directory, name + ".blueprint"), out var copy, out error), error);
                Assert.AreEqual(0, copy.TerrainRows, file);
            }
        }

        private static string[] Terrain(int rows, int length) =>
            new[] { "#Terrain" }.Concat(Enumerable.Repeat(new string('1', length), rows)).ToArray();

        [TestMethod]
        public void TerrainUpToTheLineLimitIsKept()
        {
            var document = Parse(new[] { "#Pieces", Floor }.Concat(Terrain(BlueprintDocument.MaxTerrainLines - 1, 10)).ToArray());
            Assert.AreEqual(BlueprintDocument.MaxTerrainLines, document.TerrainLines.Count);
            Assert.IsTrue(document.TerrainKept);
        }

        [TestMethod]
        public void TerrainOverTheLineLimitIsCountedButNotKept()
        {
            var document = Parse(new[] { "#Pieces", Floor }.Concat(Terrain(BlueprintDocument.MaxTerrainLines, 10)).ToArray());
            Assert.AreEqual(BlueprintDocument.MaxTerrainLines, document.TerrainRows);
            Assert.AreEqual(0, document.TerrainLines.Count, "none is kept rather than part of it");
            Assert.IsFalse(document.TerrainKept);
            CollectionAssert.AreEqual(new[] { "#Name:file", "#Pieces", document.Pieces[0].line }, document.Serialize().ToArray());
        }

        [TestMethod]
        public void TerrainOverOneMegabyteIsCountedButNotKept()
        {
            // 11 lines of 100,000 characters: few lines, but more than 1 MB.
            var document = Parse(new[] { "#Pieces", Floor }.Concat(Terrain(11, 100000)).ToArray());
            Assert.AreEqual(11, document.TerrainRows);
            Assert.IsFalse(document.TerrainKept);
            Assert.IsTrue(Parse(new[] { "#Pieces", Floor }.Concat(Terrain(10, 100000)).ToArray()).TerrainKept);
        }

        // The largest document Serialize can write: every limit reached, all metadata set.
        private static BlueprintDocument Largest()
        {
            var lines = new[] { "#Name:Big", "#Creator:c", "#Description:d", "#Category:k", "#SnapPoints" }
                .Concat(Enumerable.Repeat("0;0;0", BlueprintDocument.MaxSnapPoints))
                .Concat(new[] { "#Pieces" })
                .Concat(Enumerable.Repeat(Floor, BlueprintDocument.MaxPieces))
                // 10,000 lines of 100 characters: just under both terrain limits.
                .Concat(Terrain(BlueprintDocument.MaxTerrainLines - 1, 100))
                // And as many under an unknown header, kept the same way.
                .Concat(new[] { "#Extra" }).Concat(Enumerable.Repeat(new string('2', 100), BlueprintDocument.MaxUnknownLines - 1));
            return Parse(lines.ToArray());
        }

        [TestMethod]
        public void TheLargestBlueprintWithTerrainSavesAndRestores()
        {
            var document = Largest();
            Assert.IsTrue(document.TerrainKept);
            var save = new PlacementSave
            {
                Version = 1,
                Name = document.Name,
                Blueprint = document.Serialize().ToArray(),
                LayerHeight = 2,
                CheckedMaterials = new string[0]
            };
            Assert.AreEqual(BlueprintDocument.MaxSerializedLines, save.Blueprint.Length);
            Assert.IsTrue(save.IsValid());
            Directory.CreateDirectory(directory);
            string path = PlacementStore.PathFor(directory, 1, 2);
            Assert.IsTrue(PlacementStore.TryWrite(path, save, out var error), error);
            Assert.IsTrue(PlacementStore.TryRead(path, out var read, out error), error);
            Assert.IsTrue(BlueprintDocument.TryParse(read.Name, read.Blueprint, false, out var restored, out error), error);
            Assert.AreEqual(BlueprintDocument.MaxTerrainLines - 1, restored.TerrainRows);
            Assert.AreEqual(BlueprintDocument.MaxPieces, restored.Pieces.Count);
        }

        [TestMethod]
        public void ASaveOverTheLineLimitIsRefusedWithAMessage()
        {
            var save = new PlacementSave
            {
                Version = 1,
                Name = "Big",
                LayerHeight = 2,
                CheckedMaterials = new string[0],
                Blueprint = Largest().Serialize().Concat(new[] { "1" }).ToArray()
            };
            Assert.IsFalse(save.IsValid());
            Directory.CreateDirectory(directory);
            Assert.IsFalse(PlacementStore.TryWrite(PlacementStore.PathFor(directory, 1, 2), save, out var error));
            StringAssert.Contains(error, "could not be saved");
        }

        [TestMethod]
        public void ARestoredPlacementStillCountsItsTerrain()
        {
            var cabin = Load("Cabin_Metadata.blueprint");
            var save = PlacementSnapshot.Build(cabin.Name, cabin.Serialize().ToArray(), 1, 2, 3, 0,
                new BlueprintLayers(new[] { 0f }), false, true, new string[0]);
            Directory.CreateDirectory(directory);
            string path = PlacementStore.ParkedPath(directory, 1, 2, 1);
            Assert.IsTrue(PlacementStore.TryWrite(path, save, out var error), error);
            Assert.IsTrue(PlacementStore.TryRead(path, out var read, out error), error);
            Assert.IsTrue(BlueprintDocument.TryParse(read.Name, read.Blueprint, false, out var restored, out error), error);
            Assert.AreEqual(2, restored.TerrainRows, "the \"terrain section is not applied\" message shows again");
            CollectionAssert.AreEqual(CabinTerrain, restored.TerrainLines.ToArray());
        }

        // Serialize output from before terrain was kept, for fixtures without terrain.
        [TestMethod]
        public void FilesWithoutTerrainSerializeExactlyAsBefore()
        {
            CollectionAssert.AreEqual(new[]
            {
                "#Name:Custom Name",
                "#Description:\"Description with\\nnewlines and such :)\"",
                "#Pieces",
                "stone_floor_2x2;Building;1;0;1;0;1;0;-4.371139E-08;null;1;1;1",
                "woodwall;Building;0;1.5;1;0;0.7071068;0;-0.7071068;null;1;1;1",
                "woodwall;Building;1;1.5;0;0;1;0;-4.371139E-08;null;1;1;1",
                "woodwall;Building;1;1.5;2;0;-1.748456E-07;0;1;null;1;1;1",
                "woodwall;Building;2;1.5;1;0;0.7071069;0;0.7071067;null;1;1;1",
                "wood_floor;Building;1;2.5;1;0;0.7071068;0;-0.7071068;null;1;1;1",
            }, Load("TestBox_V2.blueprint").Serialize().ToArray());
            CollectionAssert.AreEqual(new[]
            {
                "#Name:Tree_V2_SnapPoints",
                "#SnapPoints",
                "-0.7653809;4;1.847778",
                "-1.847778;4;-0.7653809",
                "0.7653809;4;-1.847778",
                "1.847778;4;0.7653809",
                "#Pieces",
                "wood_pole_log_4;Building;0;2;0;0;0.1950903;0;-0.9807853;null;1;1;1",
                "woodiron_beam;Building;-0.9238892;4;-0.3826904;0;0.1950903;0;-0.9807853;null;1;1;1",
                "woodiron_beam;Building;-0.3826904;4;0.9238892;0;0.8314697;0;-0.5555702;null;1;1;1",
                "woodiron_beam;Building;0.3826904;4;-0.9238892;0;0.8314697;0;-0.5555702;null;1;1;1",
                "woodiron_beam;Building;0.9238892;4;0.3826904;0;0.1950903;0;-0.9807853;null;1;1;1",
            }, Load("Tree_V2_SnapPoints.blueprint").Serialize().ToArray());
            CollectionAssert.AreEqual(new[]
            {
                "#Name:Dock_BuildShare",
                "#Pieces",
                "wood_pole_log_4;Building;-2;-1;0;0;0;0;1;\"\";1;1;1",
                "wood_pole_log_4;Building;2;-1;0;0;0;0;1;\"\";1;1;1",
                "wood_floor;Building;-1;1;0;0;0;0;1;\"\";1;1;1",
                "wood_floor;Building;1;1;0;0;0;0;1;\"\";1;1;1",
                "wood_beam;Building;0;1;0;0;-0.7071068;0;0.7071068;\"\";1;1;1",
                "wood_stair;Building;0;0.5;-2.5;0;1;0;-4.371139E-08;\"\";1;1;1",
                "wood_floor;Building;3;1;0;0;0;0;1;\"\";1;1;1",
            }, Load("Dock_BuildShare.vbuild").Serialize().ToArray());
            foreach (string file in new[] { "Shed_V1_CommaDecimals.blueprint", "TestBox_V1.blueprint", "Tree_V2_NoSnapPoints.blueprint" })
            {
                var document = Load(file);
                Assert.AreEqual(0, document.TerrainLines.Count, file);
                Assert.IsTrue(document.TerrainKept, file);
            }
        }
    }
}

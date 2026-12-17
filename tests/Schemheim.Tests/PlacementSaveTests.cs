using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class PlacementSaveTests
    {
        private string directory;
        [TestInitialize] public void Setup() { directory = Path.Combine(Path.GetTempPath(), "planbuild-save-test-" + Guid.NewGuid()); Directory.CreateDirectory(directory); }
        [TestCleanup] public void Cleanup() => Directory.Delete(directory, true);

        // A save that cannot be restored is kept under another name, so the next load does not write over it.
        [TestMethod]
        public void AnUnrestorableSaveIsSetAsideNotOverwritten()
        {
            string path = PlacementStore.PathFor(directory, 1, 2);
            File.WriteAllText(path, "not json");
            Assert.IsTrue(PlacementStore.TrySetAside(path, out var moved, out var error), error);
            Assert.IsFalse(File.Exists(path));
            Assert.AreEqual("1-2-unrestored.json", Path.GetFileName(moved));
            Assert.AreEqual("not json", File.ReadAllText(moved));
            File.WriteAllText(path, "again");
            Assert.IsTrue(PlacementStore.TrySetAside(path, out moved, out error), error);
            Assert.AreEqual("1-2-unrestored-2.json", Path.GetFileName(moved));
            Assert.AreEqual(0, PlacementStore.ParkedPaths(directory, 1, 2).Length, "not listed as parked");
            Assert.IsTrue(PlacementStore.TrySetAside(path, out moved, out error), "nothing to move is fine");
            Assert.IsNull(moved);
        }

        private static PlacementSave Sample() => new PlacementSave
        {
            Version = 1,
            Name = "House",
            Blueprint = new[] { "#Name:House", "#Pieces", "wood_wall;Building;0;0;0;0;0;0;1;;1;1;1" },
            X = 123.25f,
            Y = -4.5f,
            Z = 678,
            Yaw = 22.5f,
            LayerHeight = 2,
            Layer = 0,
            PreviewOnly = true,
            CheckedMaterials = new[] { "$item_wood" }
        };

        [TestMethod]
        public void LayerModeAndRangeEndRoundTrip()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            var save = Sample();
            save.LayerMode = 3;
            save.LayerEnd = 2;
            Assert.IsTrue(PlacementStore.TryWrite(path, save, out var error), error);
            Assert.IsTrue(PlacementStore.TryRead(path, out var read, out error), error);
            Assert.AreEqual(3, read.LayerMode);
            Assert.AreEqual(2, read.LayerEnd);
        }

        [TestMethod]
        public void SavesWithoutLayerModeReadAsSingle()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            Assert.IsTrue(PlacementStore.TryWrite(path, Sample(), out var error), error);
            string json = File.ReadAllText(path);
            json = System.Text.RegularExpressions.Regex.Replace(json, "\"LayerMode\":\\d+,?|,?\"LayerEnd\":null", "");
            Assert.IsFalse(json.Contains("LayerMode"));
            File.WriteAllText(path, json);
            Assert.IsTrue(PlacementStore.TryRead(path, out var read, out error), error);
            Assert.AreEqual(0, read.LayerMode);
            Assert.IsNull(read.LayerEnd);
        }

        [TestMethod]
        public void UnknownLayerModeIsInvalid()
        {
            var save = Sample();
            save.LayerMode = 4;
            Assert.IsFalse(save.IsValid());
            save.LayerMode = -1;
            Assert.IsFalse(save.IsValid());
        }

        [TestMethod]
        public void PlacementAndGatheringNotesRoundTripAndCanBeUpdated()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            var original = Sample();
            Assert.IsTrue(PlacementStore.TryWrite(path, original, out var error), error);
            Assert.IsTrue(PlacementStore.TryRead(path, out var read, out error), error);
            Assert.AreEqual(original.X, read.X);
            Assert.AreEqual(original.Y, read.Y);
            Assert.AreEqual(original.Z, read.Z);
            Assert.AreEqual(original.Yaw, read.Yaw);
            Assert.AreEqual(original.Layer, read.Layer);
            Assert.IsTrue(read.PreviewOnly);
            CollectionAssert.AreEqual(original.CheckedMaterials, read.CheckedMaterials);
            CollectionAssert.AreEqual(original.Blueprint, read.Blueprint);
            original.Y = 42;
            Assert.IsTrue(PlacementStore.TryWrite(path, original, out error), error);
            Assert.IsTrue(PlacementStore.TryRead(path, out read, out error), error);
            Assert.AreEqual(42f, read.Y);
        }

        [TestMethod]
        public void DisabledPlacementStaysDisabledUntilEnabledAgain()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            var save = Sample();
            save.Disabled = true;
            Assert.IsTrue(PlacementStore.TryWrite(path, save, out var error), error);
            Assert.IsTrue(PlacementStore.TryRead(path, out var read, out error), error);
            Assert.IsTrue(read.Disabled);
            Assert.AreEqual(save.X, read.X);
            Assert.AreEqual(save.Layer, read.Layer);
            CollectionAssert.AreEqual(save.CheckedMaterials, read.CheckedMaterials);

            read.Disabled = false;
            Assert.IsTrue(PlacementStore.TryWrite(path, read, out error), error);
            Assert.IsTrue(PlacementStore.TryRead(path, out read, out error), error);
            Assert.IsFalse(read.Disabled);
        }

        [TestMethod]
        public void SavesFromBeforeThePlacementToggleRemainEnabled()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            File.WriteAllText(path, "{\"Version\":1,\"Name\":\"House\",\"Blueprint\":[\"#Name:House\",\"#Pieces\",\"wood_wall;Building;0;0;0;0;0;0;1;;1;1;1\"]," +
                "\"X\":123.25,\"Y\":-4.5,\"Z\":678,\"Yaw\":22.5,\"LayerHeight\":2,\"Layer\":0,\"PreviewOnly\":true,\"CheckedMaterials\":[\"$item_wood\"]}");
            Assert.IsTrue(PlacementStore.TryRead(path, out var read, out var error), error);
            Assert.IsFalse(read.Disabled);
            Assert.IsFalse(read.Locked, "older saves stay movable");
            Assert.IsFalse(read.Mirrored, "older saves are not mirrored");
            Assert.AreEqual(123.25f, read.X);
            Assert.IsTrue(read.PreviewOnly);
        }

        [TestMethod]
        public void LockAndMirrorSurviveASaveRoundTrip()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            var save = Sample();
            save.Locked = true;
            save.Mirrored = true;
            Assert.IsTrue(PlacementStore.TryWrite(path, save, out var error), error);
            Assert.IsTrue(PlacementStore.TryRead(path, out var read, out error), error);
            Assert.IsTrue(read.Locked);
            Assert.IsTrue(read.Mirrored);
        }

        [TestMethod]
        public void WorldsAndCharactersHaveSeparateSavesAndClearStaysCleared()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            Assert.IsTrue(PlacementStore.TryWrite(path, Sample(), out _));
            Assert.IsFalse(PlacementStore.TryRead(PlacementStore.PathFor(directory, 333, 222), out _, out _));
            Assert.IsFalse(PlacementStore.TryRead(PlacementStore.PathFor(directory, 111, 444), out _, out _));
            Assert.IsTrue(PlacementStore.TryClear(path, out _));
            Assert.IsFalse(PlacementStore.TryRead(path, out _, out var error));
            Assert.AreEqual("", error);
        }

        [TestMethod]
        public void InvalidTransformsCannotReplaceAGoodSave()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            Assert.IsTrue(PlacementStore.TryWrite(path, Sample(), out _));
            string original = File.ReadAllText(path);
            var invalid = Sample();
            invalid.Yaw = float.NaN;
            Assert.IsFalse(PlacementStore.TryWrite(path, invalid, out _));
            Assert.AreEqual(original, File.ReadAllText(path));
        }

        [TestMethod]
        public void SavesBlueprintAtPieceLimitWithSnapPoints()
        {
            var save = Sample();
            save.Blueprint = new[] { "#Name:House", "#SnapPoints", "0;0;0", "#Pieces" }
                .Concat(Enumerable.Repeat("wood_wall;Building;0;0;0;0;0;0;1;\"\";1;1;1", BlueprintDocument.MaxPieces))
                .ToArray();
            string path = PlacementStore.PathFor(directory, 111, 222);
            Assert.IsTrue(PlacementStore.TryWrite(path, save, out var error), error);
            Assert.IsTrue(PlacementStore.TryRead(path, out var read, out error), error);
            Assert.AreEqual(save.Blueprint.Length, read.Blueprint.Length);
        }

        [DataTestMethod]
        [DataRow("{")]
        [DataRow("null")]
        [DataRow("{}")]
        [DataRow("[]")]
        [DataRow("{\"Version\":\"bad\"}")]
        public void CorruptSavesAreReportedAndPreserved(string contents)
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            File.WriteAllText(path, contents);
            Assert.IsFalse(PlacementStore.TryRead(path, out _, out var error));
            Assert.IsFalse(string.IsNullOrWhiteSpace(error));
            Assert.AreEqual(contents, File.ReadAllText(path));
        }

        [TestMethod]
        public void RestoredLayerMustExistAndCannotCorruptCurrentSelection()
        {
            var layers = new BlueprintLayers(new[] { 0f, 4f });
            Assert.IsTrue(layers.Select(2));
            Assert.AreEqual(2, layers.Selected);
            Assert.IsFalse(layers.Select(100));
            Assert.AreEqual(2, layers.Selected);
            Assert.IsTrue(layers.Select(null));
            Assert.IsNull(layers.Selected);
        }

        // Valid by line count, but over 8 MB once serialized: 2,000 pieces with 5,000-character notes.
        private static string[] Oversized() =>
            new[] { "#Name:House", "#Pieces" }.Concat(Enumerable.Repeat("wood_wall;Building;0;0;0;0;0;0;1;" + new string('x', 5000) + ";1;1;1", 2000)).ToArray();

        [TestMethod]
        public void ReadingRefusesFilesOverEightMegabytesAndKeepsThem()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            using (var stream = new FileStream(path, FileMode.Create)) stream.SetLength(8 * 1024 * 1024 + 1);
            Assert.IsFalse(PlacementStore.TryRead(path, out var save, out var error));
            Assert.IsNull(save);
            StringAssert.Contains(error, "8 MB");
            Assert.IsTrue(File.Exists(path));
        }

        [TestMethod]
        public void WritingRefusesSavesOverEightMegabytesAndLeavesNoFile()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            var save = Sample();
            save.Blueprint = Oversized();
            Assert.IsFalse(PlacementStore.TryWrite(path, save, out var error));
            StringAssert.Contains(error, "too large");
            Assert.IsFalse(File.Exists(path));
            Assert.IsFalse(File.Exists(path + ".tmp"));
        }

        [TestMethod]
        public void AnOversizedWriteKeepsThePreviousSave()
        {
            string path = PlacementStore.PathFor(directory, 111, 222);
            Assert.IsTrue(PlacementStore.TryWrite(path, Sample(), out var error), error);
            var big = Sample();
            big.Blueprint = Oversized();
            Assert.IsFalse(PlacementStore.TryWrite(path, big, out error));
            Assert.IsTrue(PlacementStore.TryRead(path, out var read, out error), error);
            Assert.AreEqual(3, read.Blueprint.Length);
        }
    }
}

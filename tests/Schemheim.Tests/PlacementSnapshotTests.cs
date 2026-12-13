using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class PlacementSnapshotTests
    {
        private static readonly string[] Blueprint = { "#Name:House", "#Pieces", "wood_wall;Building;0;0;0;0;0;0;1;;1;1;1" };
        private static BlueprintLayers Five() => new BlueprintLayers(new[] { 0f, 2f, 4f, 6f, 8f });

        private static PlacementSave Snap(BlueprintLayers layers, float x = 1, float yaw = 0, bool preview = false,
            bool enabled = true, string[] checks = null) =>
            PlacementSnapshot.Build("House", Blueprint, x, 2, 3, yaw, layers, preview, enabled, checks ?? new string[0]);

        [TestMethod]
        public void SnapshotCarriesLayerModeAndRange()
        {
            var layers = Five();
            layers.SetMode(LayerMode.Range);
            layers.Move(1);
            layers.MoveEnd(1);
            var save = Snap(layers);
            Assert.AreEqual(1, save.Layer);
            Assert.AreEqual((int)LayerMode.Range, save.LayerMode);
            Assert.AreEqual(2, save.LayerEnd);
            Assert.IsTrue(save.IsValid());
        }

        [TestMethod]
        public void LockIsSavedAndOffByDefault()
        {
            Assert.IsFalse(Snap(Five()).Locked);
            var save = PlacementSnapshot.Build("House", Blueprint, 1, 2, 3, 0, Five(), false, true, new string[0], locked: true);
            Assert.IsTrue(save.Locked);
            Assert.IsTrue(save.IsValid());
        }

        [TestMethod]
        public void UnchangedPlacementKeepsItsSignature()
        {
            var layers = Five();
            Assert.AreEqual(PlacementSnapshot.Signature(Snap(layers)), PlacementSnapshot.Signature(Snap(layers)));
        }

        [TestMethod]
        public void EveryPlayerChangeAltersTheSignature()
        {
            var layers = Five();
            string before = PlacementSnapshot.Signature(Snap(layers));
            Assert.AreNotEqual(before, PlacementSnapshot.Signature(Snap(layers, x: 1.5f)), "position");
            Assert.AreNotEqual(before, PlacementSnapshot.Signature(Snap(layers, yaw: 22.5f)), "rotation");
            Assert.AreNotEqual(before, PlacementSnapshot.Signature(Snap(layers, preview: true)), "preview only");
            Assert.AreNotEqual(before, PlacementSnapshot.Signature(Snap(layers, enabled: false)), "disabled");
            Assert.AreNotEqual(before, PlacementSnapshot.Signature(Snap(layers, checks: new[] { "$item_wood" })), "checklist");
            var locked = PlacementSnapshot.Build("House", Blueprint, 1, 2, 3, 0, layers, false, true, new string[0], locked: true);
            Assert.AreNotEqual(before, PlacementSnapshot.Signature(locked), "lock");
            var mirrored = Snap(layers);
            mirrored.Mirrored = true;
            Assert.AreNotEqual(before, PlacementSnapshot.Signature(mirrored), "mirrored");

            var signatures = new System.Collections.Generic.HashSet<string> { before };
            layers.Bottom();
            Assert.IsTrue(signatures.Add(PlacementSnapshot.Signature(Snap(layers))), "layer chosen");
            layers.SetMode(LayerMode.Above);
            Assert.IsTrue(signatures.Add(PlacementSnapshot.Signature(Snap(layers))), "mode");
            layers.SetMode(LayerMode.Range);
            Assert.IsTrue(signatures.Add(PlacementSnapshot.Signature(Snap(layers))), "range mode");
            layers.MoveEnd(1);
            Assert.IsTrue(signatures.Add(PlacementSnapshot.Signature(Snap(layers))), "range end");
            layers.SetHeight(1);
            Assert.IsTrue(signatures.Add(PlacementSnapshot.Signature(Snap(layers))), "layer height");
        }

        [TestMethod]
        public void SavedLayerSelectionRestoresAfterReconnecting()
        {
            string directory = Path.Combine(Path.GetTempPath(), "schemheim-snapshot-test-" + Guid.NewGuid());
            try
            {
                var layers = Five();
                layers.SetMode(LayerMode.Range);
                layers.Move(1);
                layers.MoveEnd(1);
                layers.MoveEnd(1);
                string path = PlacementStore.PathFor(directory, 1, 2);
                Assert.IsTrue(PlacementStore.TryWrite(path, Snap(layers), out var error), error);
                Assert.IsTrue(PlacementStore.TryRead(path, out var read, out error), error);

                var restored = Five();
                Assert.IsTrue(restored.SetHeight(read.LayerHeight));
                Assert.IsTrue(restored.Restore(read.Layer, (LayerMode)read.LayerMode, read.LayerEnd));
                Assert.AreEqual(layers.Describe(), restored.Describe());
                Assert.AreEqual("Layers 2-4/5", restored.Describe());
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
    }
}

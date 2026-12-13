using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintLayerTests
    {
        [TestMethod]
        public void StartsWithAllPiecesVisible()
        {
            var layers = new BlueprintLayers(new[] { -1f, 0f, 2f });
            Assert.IsNull(layers.Selected);
            Assert.IsTrue(layers.Contains(-1f));
            Assert.IsTrue(layers.Contains(2f));
        }

        [TestMethod]
        public void BottomLayerIncludesNegativeHeightsWithoutLeakingTheNextBand()
        {
            var layers = new BlueprintLayers(new[] { -2f, -0.1f, 0f, 2f });
            layers.Bottom();
            Assert.IsTrue(layers.Contains(-2f));
            Assert.IsTrue(layers.Contains(-0.1f));
            Assert.IsFalse(layers.Contains(0f));
        }

        [TestMethod]
        public void MovingUpSkipsEmptyLayersAndStopsAtTheTop()
        {
            var layers = new BlueprintLayers(new[] { 0f, 6f });
            layers.Bottom();
            layers.Move(1);
            Assert.IsTrue(layers.Contains(6f));
            Assert.IsFalse(layers.Contains(0f));
            layers.Move(1);
            Assert.IsTrue(layers.Contains(6f));
            layers.Move(-1);
            Assert.IsTrue(layers.Contains(0f));
        }

        [TestMethod]
        public void ChangingBandHeightRebuildsLayersAndRestartsAtBottom()
        {
            var layers = new BlueprintLayers(new[] { 0f, 1f, 2f });
            layers.Bottom();
            Assert.IsTrue(layers.Contains(1f));
            Assert.IsTrue(layers.SetHeight(1f));
            Assert.IsFalse(layers.Contains(1f));
            layers.Move(1);
            Assert.IsTrue(layers.Contains(1f));
            layers.All();
            Assert.IsTrue(layers.Contains(0f));
            Assert.IsTrue(layers.Contains(2f));
        }

        [TestMethod]
        public void InvalidLayerHeightPreservesTheCurrentSelection()
        {
            var layers = new BlueprintLayers(new[] { 0f, 2f });
            layers.Bottom();
            layers.Move(1);
            foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                Assert.IsFalse(layers.SetHeight(invalid));
            Assert.AreEqual(2f, layers.Height);
            Assert.IsTrue(layers.Contains(2f));
        }

        [TestMethod]
        public void AutobuildCannotSelectOutsideTheActiveLayer()
        {
            float[] origins = { 4f, 0f, 2f };
            var layers = new BlueprintLayers(origins);
            var queue = new AutoBuildQueue();
            layers.Bottom();
            Assert.AreEqual(1, queue.Next(origins.Length, 0f, index => layers.Contains(origins[index])));
            layers.Move(1);
            Assert.AreEqual(2, queue.Next(origins.Length, 1f, index => layers.Contains(origins[index])));
            layers.Move(1);
            Assert.AreEqual(0, queue.Next(origins.Length, 2f, index => layers.Contains(origins[index])));
        }

        // Bands at 2 m: heights 0, 2, 4, 6, 8 are layers 1-5.
        private static BlueprintLayers Five() => new BlueprintLayers(new[] { 0f, 2f, 4f, 6f, 8f });

        [TestMethod]
        public void AboveShowsTheAnchorAndEverythingHigher()
        {
            var layers = Five();
            layers.SetMode(LayerMode.Above);
            layers.Move(1);
            layers.Move(1);
            Assert.AreEqual("Layers 3-5 (above)", layers.Describe());
            Assert.IsFalse(layers.Contains(2f));
            Assert.IsTrue(layers.Contains(4f));
            Assert.IsTrue(layers.Contains(8f));
        }

        [TestMethod]
        public void BelowShowsTheAnchorAndEverythingLower()
        {
            var layers = Five();
            layers.SetMode(LayerMode.Below);
            layers.Move(1);
            Assert.AreEqual("Layers 1-2 (below)", layers.Describe());
            Assert.IsTrue(layers.Contains(0f));
            Assert.IsTrue(layers.Contains(2f));
            Assert.IsFalse(layers.Contains(4f));
        }

        [TestMethod]
        public void ChoosingAModeFromAllLayersStartsAtTheBottom()
        {
            var layers = Five();
            Assert.IsNull(layers.Selected);
            layers.SetMode(LayerMode.Single);
            Assert.AreEqual(1, layers.Ordinal);
            Assert.IsTrue(layers.ShowsOneLayer);
        }

        [TestMethod]
        public void SwitchingModesKeepsTheAnchor()
        {
            var layers = Five();
            layers.Bottom();
            layers.Move(1);
            layers.Move(1);
            layers.SetMode(LayerMode.Below);
            Assert.AreEqual(3, layers.Ordinal);
            layers.SetMode(LayerMode.Range);
            Assert.AreEqual(3, layers.Ordinal);
            Assert.AreEqual(3, layers.EndOrdinal);
        }

        [TestMethod]
        public void RangeGrowsFromItsTopAndNeverBelowItsAnchor()
        {
            var layers = Five();
            layers.SetMode(LayerMode.Range);
            layers.Move(1);
            Assert.IsTrue(layers.MoveEnd(1));
            Assert.IsTrue(layers.MoveEnd(1));
            Assert.AreEqual("Layers 2-4/5", layers.Describe());
            Assert.IsFalse(layers.Contains(0f));
            Assert.IsTrue(layers.Contains(2f));
            Assert.IsTrue(layers.Contains(6f));
            Assert.IsFalse(layers.Contains(8f));
            Assert.IsTrue(layers.MoveEnd(-1));
            Assert.IsTrue(layers.MoveEnd(-1));
            Assert.IsFalse(layers.MoveEnd(-1));
            Assert.AreEqual(2, layers.EndOrdinal);
            Assert.IsTrue(layers.ShowsOneLayer);
        }

        [TestMethod]
        public void MovingARangeKeepsItsWidthAndStopsAtTheEdges()
        {
            var layers = Five();
            layers.SetMode(LayerMode.Range);
            layers.MoveEnd(1);
            layers.Move(1);
            layers.Move(1);
            layers.Move(1);
            Assert.AreEqual(4, layers.Ordinal);
            Assert.AreEqual(5, layers.EndOrdinal);
            layers.Move(1);
            Assert.AreEqual(4, layers.Ordinal);
            for (int i = 0; i < 6; i++) layers.Move(-1);
            Assert.AreEqual(1, layers.Ordinal);
            Assert.AreEqual(2, layers.EndOrdinal);
        }

        [TestMethod]
        public void RangeEndsSkipEmptyBands()
        {
            var layers = new BlueprintLayers(new[] { 0f, 6f, 8f });
            layers.SetMode(LayerMode.Range);
            layers.MoveEnd(1);
            Assert.IsTrue(layers.Contains(6f));
            Assert.IsTrue(layers.Contains(3f), "empty bands between the ends are inside the range");
            Assert.IsFalse(layers.Contains(8f));
        }

        [TestMethod]
        public void MoveEndOnlyAppliesToRanges()
        {
            var layers = Five();
            Assert.IsFalse(layers.MoveEnd(1));
            layers.SetMode(LayerMode.Above);
            Assert.IsFalse(layers.MoveEnd(1));
            Assert.IsNull(layers.RangeEnd);
        }

        [TestMethod]
        public void ChangingBandHeightCollapsesARangeToTheBottom()
        {
            var layers = Five();
            layers.SetMode(LayerMode.Range);
            layers.MoveEnd(1);
            layers.Move(1);
            Assert.IsTrue(layers.SetHeight(4f));
            Assert.AreEqual(LayerMode.Range, layers.Mode);
            Assert.AreEqual(1, layers.Ordinal);
            Assert.AreEqual(1, layers.EndOrdinal);
        }

        [TestMethod]
        public void AllLayersIgnoresTheModeUntilALayerIsChosenAgain()
        {
            var layers = Five();
            layers.SetMode(LayerMode.Below);
            layers.All();
            Assert.IsTrue(layers.Contains(8f));
            Assert.AreEqual("All layers", layers.Describe());
            Assert.IsFalse(layers.ShowsOneLayer);
            layers.Move(1);
            Assert.AreEqual(LayerMode.Below, layers.Mode);
            Assert.AreEqual(1, layers.Ordinal);
        }

        [TestMethod]
        public void NextModeCyclesThroughEveryMode()
        {
            var layers = Five();
            Assert.AreEqual(LayerMode.Above, layers.NextMode());
            Assert.AreEqual(LayerMode.Below, layers.NextMode());
            Assert.AreEqual(LayerMode.Range, layers.NextMode());
            Assert.AreEqual(LayerMode.Single, layers.NextMode());
        }

        [TestMethod]
        public void OneLayerAtTheEdgeOfAboveOrBelowCountsAsSingle()
        {
            var layers = Five();
            layers.SetMode(LayerMode.Below);
            Assert.IsTrue(layers.ShowsOneLayer);
            layers.SetMode(LayerMode.Above);
            Assert.IsFalse(layers.ShowsOneLayer);
            for (int i = 0; i < 4; i++) layers.Move(1);
            Assert.IsTrue(layers.ShowsOneLayer);
        }

        [TestMethod]
        public void RestoreAcceptsValidSelectionsAndRefusesStaleOnes()
        {
            var layers = Five();
            Assert.IsTrue(layers.Restore(1, LayerMode.Range, 3));
            Assert.AreEqual("Layers 2-4/5", layers.Describe());
            Assert.IsFalse(layers.Restore(1, LayerMode.Range, 0), "end below anchor");
            Assert.IsFalse(layers.Restore(1, LayerMode.Range, null), "range without end");
            Assert.IsFalse(layers.Restore(9, LayerMode.Single, null), "band not in blueprint");
            Assert.IsFalse(layers.Restore(1, (LayerMode)7, null), "unknown mode");
            Assert.AreEqual("Layers 2-4/5", layers.Describe(), "refusals keep the selection");
            Assert.IsTrue(layers.Restore(2, LayerMode.Single, 4));
            Assert.IsNull(layers.RangeEnd, "end only belongs to ranges");
            Assert.IsTrue(layers.Restore(null, LayerMode.Range, null));
            Assert.AreEqual("All layers", layers.Describe());
        }

        [TestMethod]
        public void PlacementsSavedBeforeModesRestoreAsSingleLayers()
        {
            var layers = Five();
            Assert.IsTrue(layers.Restore(2, (LayerMode)0, null));
            Assert.AreEqual(LayerMode.Single, layers.Mode);
            Assert.AreEqual("Layer 3/5", layers.Describe(), "band index 2 is the third layer");
        }

        [TestMethod]
        public void AssistanceSeesWorkAnywhereInsideARange()
        {
            float[] origins = { 0f, 2f, 4f };
            bool[] built = { true, true, false };
            var layers = new BlueprintLayers(origins);
            layers.SetMode(LayerMode.Range);
            layers.MoveEnd(1);
            Assert.IsFalse(AssistanceWork.HasWork(3, i => (built[i], origins[i]), layers));
            layers.MoveEnd(1);
            Assert.IsTrue(AssistanceWork.HasWork(3, i => (built[i], origins[i]), layers));
        }
    }
}

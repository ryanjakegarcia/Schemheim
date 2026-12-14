using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintThumbnailTests
    {
        private static List<(int column, int row)> Filled(BlueprintThumbnail thumbnail)
        {
            var filled = new List<(int, int)>();
            for (int row = 0; row < thumbnail.Size; row++)
                for (int column = 0; column < thumbnail.Size; column++)
                    if (thumbnail[column, row] != 0) filled.Add((column, row));
            return filled;
        }

        [TestMethod]
        public void EmptyAndNullInputGiveAnEmptyGrid()
        {
            foreach (var thumbnail in new[] { BlueprintThumbnail.From(null), BlueprintThumbnail.From(new Vector3[0]) })
            {
                Assert.AreEqual(BlueprintThumbnail.DefaultSize, thumbnail.Size);
                Assert.AreEqual(thumbnail.Size * thumbnail.Size, thumbnail.Cells.Length);
                Assert.AreEqual(0, thumbnail.Occupied);
                Assert.IsTrue(thumbnail.Cells.All(cell => cell == 0));
            }
        }

        [TestMethod]
        public void SinglePieceSitsInTheCentreAtFullHeight()
        {
            var thumbnail = BlueprintThumbnail.From(new[] { new Vector3(123, 45, -678) }, 9);
            CollectionAssert.AreEqual(new[] { (4, 4) }, Filled(thumbnail));
            Assert.AreEqual(255, thumbnail[4, 4]);
            Assert.AreEqual(1, thumbnail.Occupied);
            Assert.AreEqual(0, thumbnail.MetresPerCell);
        }

        [TestMethod]
        public void CornersMapToGridCornersWithSouthInRowZero()
        {
            var thumbnail = BlueprintThumbnail.From(new[]
            {
                new Vector3(0, 0, 0), new Vector3(10, 0, 0), new Vector3(0, 0, 10), new Vector3(10, 0, 10),
            }, 11);
            CollectionAssert.AreEquivalent(new[] { (0, 0), (10, 0), (0, 10), (10, 10) }, Filled(thumbnail));
            Assert.AreEqual(1f, thumbnail.MetresPerCell, 1e-6f);
        }

        [TestMethod]
        public void AspectRatioIsKeptAndTheShortSideIsCentred()
        {
            // 20 m wide, 4 m deep: x spans the grid, z covers a fifth of it around the middle row.
            var points = new List<Vector3>();
            for (int x = 0; x <= 20; x++) { points.Add(new Vector3(x, 0, 0)); points.Add(new Vector3(x, 0, 4)); }
            var thumbnail = BlueprintThumbnail.From(points, 21);
            var filled = Filled(thumbnail);
            Assert.AreEqual(0, filled.Min(cell => cell.column));
            Assert.AreEqual(20, filled.Max(cell => cell.column));
            CollectionAssert.AreEquivalent(new[] { 8, 12 }, filled.Select(cell => cell.row).Distinct().ToArray());
            Assert.AreEqual(42, thumbnail.Occupied);
        }

        [TestMethod]
        public void DeepBlueprintsAreCentredSideways()
        {
            var thumbnail = BlueprintThumbnail.From(new[] { new Vector3(5, 0, 0), new Vector3(5, 0, 30) }, 31);
            CollectionAssert.AreEquivalent(new[] { (15, 0), (15, 30) }, Filled(thumbnail));
        }

        [TestMethod]
        public void HeightKeepsTheHighestPieceInEachCell()
        {
            var thumbnail = BlueprintThumbnail.From(new[]
            {
                new Vector3(0, 0, 0), new Vector3(0, 10, 0), new Vector3(10, 0, 10), new Vector3(10, 5, 0),
            }, 2);
            Assert.AreEqual(255, thumbnail[0, 0]);
            Assert.AreEqual(BlueprintThumbnail.Lowest, thumbnail[1, 1]);
            Assert.AreEqual(160, thumbnail[1, 0]);
            Assert.AreEqual(0, thumbnail[0, 1]);
            Assert.AreEqual(3, thumbnail.Occupied);
        }

        [TestMethod]
        public void FlatBlueprintsAreDrawnAtFullHeight()
        {
            var thumbnail = BlueprintThumbnail.From(new[] { new Vector3(0, 3, 0), new Vector3(4, 3, 0) }, 5);
            Assert.AreEqual(255, thumbnail[0, 2]);
            Assert.AreEqual(255, thumbnail[4, 2]);
        }

        [TestMethod]
        public void HugeExtentsStayInsideTheGrid()
        {
            var thumbnail = BlueprintThumbnail.From(new[]
            {
                new Vector3(-3e38f, -3e38f, -3e38f), new Vector3(3e38f, 3e38f, 3e38f), new Vector3(0, 0, 0),
            }, 16);
            var filled = Filled(thumbnail);
            Assert.AreEqual(3, filled.Count);
            Assert.IsTrue(filled.All(cell => cell.column >= 0 && cell.column < 16 && cell.row >= 0 && cell.row < 16));
            Assert.IsTrue(float.IsFinite(thumbnail.MetresPerCell) && thumbnail.MetresPerCell > 0);
        }

        [TestMethod]
        public void NonFinitePositionsAreSkipped()
        {
            var thumbnail = BlueprintThumbnail.From(new[]
            {
                new Vector3(float.NaN, 0, 0), new Vector3(0, float.PositiveInfinity, 0), new Vector3(1, 1, 1),
            }, 5);
            Assert.AreEqual(1, thumbnail.Occupied);
            Assert.AreEqual(255, thumbnail[2, 2]);
        }

        [TestMethod]
        public void ManyPiecesInOneCellCountOnce()
        {
            var thumbnail = BlueprintThumbnail.From(Enumerable.Repeat(new Vector3(1, 2, 3), 1000), 8);
            Assert.AreEqual(1, thumbnail.Occupied);
        }

        [TestMethod]
        public void SizeIsClamped()
        {
            Assert.AreEqual(BlueprintThumbnail.MinSize, BlueprintThumbnail.From(new[] { Vector3.zero }, 0).Size);
            Assert.AreEqual(BlueprintThumbnail.MaxSize, BlueprintThumbnail.From(new[] { Vector3.zero }, 100000).Size);
        }

        [TestMethod]
        public void CacheEvictsTheLeastRecentlyUsed()
        {
            var evicted = new List<string>();
            var cache = new LruCache<string, int>(2, (key, _) => evicted.Add(key));
            cache.Add("a", 1);
            cache.Add("b", 2);
            Assert.IsTrue(cache.TryGet("a", out int a));
            Assert.AreEqual(1, a);
            cache.Add("c", 3);
            CollectionAssert.AreEqual(new[] { "b" }, evicted);
            Assert.IsFalse(cache.TryGet("b", out _));
            Assert.AreEqual(2, cache.Count);
        }

        [TestMethod]
        public void CacheReplacementReleasesTheOldValueAndClearReleasesAll()
        {
            var evicted = new List<int>();
            var cache = new LruCache<string, int>(3, (_, value) => evicted.Add(value));
            cache.Add("a", 1);
            cache.Add("a", 1);
            Assert.AreEqual(0, evicted.Count);
            cache.Add("a", 2);
            CollectionAssert.AreEqual(new[] { 1 }, evicted);
            cache.Add("b", 3);
            cache.Clear();
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, evicted);
            Assert.AreEqual(0, cache.Count);
        }

        [TestMethod]
        [ExpectedException(typeof(System.ArgumentOutOfRangeException))]
        public void CacheNeedsRoom() => new LruCache<string, int>(0);
    }
}

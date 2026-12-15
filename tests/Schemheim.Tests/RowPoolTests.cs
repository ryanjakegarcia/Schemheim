using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class RowPoolTests
    {
        // As the Blueprints tab uses it: 56 px rows, 16 rows plus 2 above and 2 below, a 342 px viewport.
        private const float Row = 56, Viewport = 342;

        private static RowPool Pool(int count, float header = 4)
        {
            var pool = new RowPool(20, Row, 2);
            pool.Reset(count, header);
            return pool;
        }

        private static int[] Shown(RowPool pool) =>
            Enumerable.Range(0, pool.Size).Select(pool.ItemAt).Where(item => item != RowPool.NoItem).OrderBy(item => item).ToArray();

        private static void AssertRange(int first, int end, int[] actual) =>
            CollectionAssert.AreEqual(Enumerable.Range(first, end - first).ToArray(), actual);

        private static void AssertSlotsHoldTheirItems(RowPool pool)
        {
            for (int slot = 0; slot < pool.Size; slot++)
            {
                int item = pool.ItemAt(slot);
                if (item == RowPool.NoItem) continue;
                Assert.AreEqual(slot, item % pool.Size);
                Assert.AreEqual(pool.Header + item * Row, pool.SlotTop(slot), 1e-3);
            }
        }

        [TestMethod]
        public void MapsTheTopOfALongList()
        {
            var pool = Pool(1000);
            var changed = pool.Layout(0, Viewport);
            Assert.AreEqual(20, changed.Count);
            AssertRange(0, 20, Shown(pool));
            Assert.AreEqual(0, pool.FirstVisible);
            Assert.AreEqual(7, pool.EndVisible); // (342 - 4) / 56 = 6.04, so 7 rows show
            AssertSlotsHoldTheirItems(pool);
        }

        [TestMethod]
        public void MapsTheMiddleWithOverscanAboveAndBelow()
        {
            var pool = Pool(1000);
            pool.Layout(4 + 100 * Row, Viewport);
            Assert.AreEqual(100, pool.FirstVisible);
            Assert.AreEqual(107, pool.EndVisible);
            // Two rows above the first one on screen; the rest of the pool below the last.
            AssertRange(98, 118, Shown(pool));
            Assert.IsFalse(pool.Visible(99));
            Assert.IsTrue(pool.Visible(100));
            Assert.IsTrue(pool.Visible(106));
            Assert.IsFalse(pool.Visible(107));
            AssertSlotsHoldTheirItems(pool);
        }

        [TestMethod]
        public void MapsTheBottomWithoutRunningPastTheLastItem()
        {
            var pool = Pool(1000);
            pool.Layout(pool.ContentHeight - Viewport, Viewport);
            AssertRange(980, 1000, Shown(pool));
            Assert.AreEqual(1000, pool.EndVisible);
            Assert.AreEqual(993, pool.FirstVisible);
            AssertSlotsHoldTheirItems(pool);
        }

        [TestMethod]
        public void SmallListsLeaveTheSpareSlotsEmpty()
        {
            var pool = Pool(5);
            var changed = pool.Layout(0, Viewport);
            Assert.AreEqual(20, changed.Count, "every slot is reported, so the spare ones get hidden");
            AssertRange(0, 5, Shown(pool));
            Assert.AreEqual(RowPool.NoItem, pool.ItemAt(5));
            Assert.AreEqual(RowPool.NoItem, pool.ItemAt(19));
            Assert.AreEqual(0, pool.FirstVisible);
            Assert.AreEqual(5, pool.EndVisible);
        }

        [TestMethod]
        public void AListExactlyThePoolSizeFillsEverySlotAtAnyScroll()
        {
            var pool = Pool(20);
            pool.Layout(0, Viewport);
            AssertRange(0, 20, Shown(pool));
            Assert.AreEqual(0, pool.Layout(pool.ContentHeight - Viewport, Viewport).Count);
            AssertRange(0, 20, Shown(pool));
        }

        [TestMethod]
        public void AnEmptyListShowsNothing()
        {
            var pool = Pool(0);
            var changed = pool.Layout(0, Viewport);
            Assert.AreEqual(20, changed.Count);
            Assert.AreEqual(0, Shown(pool).Length);
            Assert.AreEqual(0, pool.FirstVisible);
            Assert.AreEqual(0, pool.EndVisible);
            Assert.IsFalse(pool.Visible(0));
            // Room for the "No blueprints" message, as the row-by-row list leaves.
            Assert.AreEqual(102, pool.ContentHeight);
            Assert.AreEqual(0, pool.Layout(500, Viewport).Count);
        }

        [TestMethod]
        public void AHeaderPushesTheRowsDown()
        {
            // Two parked placements: 4 + 36 + 2 × 44 + 40.
            const float header = 168;
            var pool = Pool(1000, header);
            pool.Layout(0, Viewport);
            Assert.AreEqual(0, pool.FirstVisible);
            Assert.AreEqual(4, pool.EndVisible); // (342 - 168) / 56 = 3.1
            Assert.AreEqual(header, pool.SlotTop(0));
            Assert.AreEqual(header + 3 * Row, pool.ItemTop(3));
            // The header still on screen keeps the first row first.
            pool.Layout(header - 1, Viewport);
            Assert.AreEqual(0, pool.FirstVisible);
            pool.Layout(header + Row, Viewport);
            Assert.AreEqual(1, pool.FirstVisible);
            AssertSlotsHoldTheirItems(pool);
        }

        [TestMethod]
        public void AHeaderTallerThanTheViewportShowsNoRowsYet()
        {
            var pool = Pool(50, 400);
            pool.Layout(0, Viewport);
            Assert.AreEqual(0, pool.FirstVisible);
            Assert.AreEqual(0, pool.EndVisible);
            // Still bound, ready for the first scroll.
            AssertRange(0, 20, Shown(pool));
        }

        [TestMethod]
        public void ContentHeightMatchesTheRowByRowList()
        {
            // Math.Max(100, y + Math.Max(rows * RowHeight, 94) + 4), as RefreshLibrary sizes the list.
            foreach (var (count, header) in new[] { (0, 4f), (1, 4f), (2, 4f), (1000, 4f), (5000, 4f), (3, 168f), (0, 168f) })
                Assert.AreEqual(Math.Max(100, header + Math.Max(count * Row, 94) + 4), Pool(count, header).ContentHeight, $"{count} rows, header {header}");
            Assert.AreEqual(56008, Pool(1000).ContentHeight);
        }

        [TestMethod]
        public void ScrollingOneRowRebindsOneSlot()
        {
            var pool = Pool(1000);
            float top = 4 + 100 * Row;
            pool.Layout(top, Viewport);
            Assert.AreEqual(0, pool.Layout(top, Viewport).Count, "the same position rebinds nothing");
            Assert.AreEqual(0, pool.Layout(top + 20, Viewport).Count, "part of a row rebinds nothing");
            var down = pool.Layout(top + Row, Viewport).ToArray();
            CollectionAssert.AreEqual(new[] { 118 % 20 }, down);
            Assert.AreEqual(118, pool.ItemAt(down[0]));
            var up = pool.Layout(top, Viewport).ToArray();
            CollectionAssert.AreEqual(new[] { 98 % 20 }, up);
            Assert.AreEqual(98, pool.ItemAt(up[0]));
            var three = pool.Layout(top + 3 * Row, Viewport);
            Assert.AreEqual(3, three.Count);
            Assert.AreEqual(20, pool.Layout(top + 300 * Row, Viewport).Count, "a jump rebinds everything");
            AssertSlotsHoldTheirItems(pool);
        }

        [TestMethod]
        public void ChangedSlotsAreReportedInSlotOrder()
        {
            var pool = Pool(1000);
            pool.Layout(4 + 100 * Row, Viewport);
            var changed = pool.Layout(4 + 105 * Row, Viewport).ToArray();
            CollectionAssert.AreEqual(changed.OrderBy(slot => slot).ToArray(), changed);
            Assert.AreEqual(5, changed.Length);
        }

        [TestMethod]
        public void ResetReportsEverySlotEvenAtTheSamePosition()
        {
            // Filtering or sorting keeps indexes but changes the blueprint behind them.
            var pool = Pool(1000);
            pool.Layout(4 + 100 * Row, Viewport);
            pool.Reset(1000, 4);
            Assert.AreEqual(20, pool.Layout(4 + 100 * Row, Viewport).Count);
            Assert.AreEqual(0, pool.Layout(4 + 100 * Row, Viewport).Count);
        }

        [TestMethod]
        public void ShrinkingTheListPullsTheWindowBack()
        {
            var pool = Pool(1000);
            pool.Layout(4 + 500 * Row, Viewport);
            // A filter leaves three; the scroll position is still far down until the scroll view clamps it.
            pool.Reset(3, 4);
            var changed = pool.Layout(4 + 500 * Row, Viewport);
            Assert.AreEqual(20, changed.Count);
            AssertRange(0, 3, Shown(pool));
            Assert.AreEqual(3, pool.FirstVisible);
            Assert.AreEqual(3, pool.EndVisible);
            pool.Layout(0, Viewport);
            Assert.AreEqual(0, pool.FirstVisible);
            Assert.AreEqual(3, pool.EndVisible);
        }

        [TestMethod]
        public void AHeaderChangeMovesEverySlot()
        {
            var pool = Pool(100, 4);
            pool.Layout(0, Viewport);
            pool.Reset(100, 212);
            Assert.AreEqual(20, pool.Layout(0, Viewport).Count);
            Assert.AreEqual(212 + 5 * Row, pool.SlotTop(5));
        }

        [TestMethod]
        public void RowBoundariesCountAsTheNextRow()
        {
            // A header built from float sums, as the parked block makes it: 4 + 36 + 3 × 44 + 40.
            float header = 4f + 36f + 44f + 44f + 44f + 40f;
            var pool = Pool(1000, header);
            float top = header + 7 * Row;
            pool.Layout(top, 6 * Row);
            Assert.AreEqual(7, pool.FirstVisible, "the row ending exactly at the top is off screen");
            Assert.AreEqual(13, pool.EndVisible, "the row starting exactly at the bottom is off screen");
            // Rounding a hair either side of the boundary does not bring in another row.
            pool.Layout(top - 1e-4f, 6 * Row + 2e-4f);
            Assert.AreEqual(7, pool.FirstVisible);
            Assert.AreEqual(13, pool.EndVisible);
            pool.Layout(top + 1e-4f, 6 * Row - 2e-4f);
            Assert.AreEqual(7, pool.FirstVisible);
            Assert.AreEqual(13, pool.EndVisible);
            // A real part of a row counts.
            pool.Layout(top + 1, 6 * Row);
            Assert.AreEqual(7, pool.FirstVisible);
            Assert.AreEqual(14, pool.EndVisible);
            pool.Layout(top - 1, 6 * Row);
            Assert.AreEqual(6, pool.FirstVisible);
            Assert.AreEqual(13, pool.EndVisible);
        }

        [TestMethod]
        public void ScrollPastEitherEndIsClamped()
        {
            var pool = Pool(1000);
            pool.Layout(-500, Viewport);
            AssertRange(0, 20, Shown(pool));
            Assert.AreEqual(0, pool.FirstVisible);
            Assert.AreEqual(7, pool.EndVisible);
            pool.Layout(1e9f, Viewport);
            AssertRange(980, 1000, Shown(pool));
            Assert.AreEqual(1000, pool.FirstVisible);
            Assert.AreEqual(1000, pool.EndVisible);
            pool.Layout(float.MaxValue, float.MaxValue);
            AssertRange(980, 1000, Shown(pool));
            pool.Layout(float.NaN, float.NaN);
            AssertRange(0, 20, Shown(pool));
            Assert.AreEqual(0, pool.EndVisible);
            pool.Layout(float.NegativeInfinity, -10);
            AssertRange(0, 20, Shown(pool));
        }

        [TestMethod]
        public void AViewportTallerThanTheContentShowsEveryItem()
        {
            var pool = Pool(5);
            pool.Layout(0, 2000);
            AssertRange(0, 5, Shown(pool));
            Assert.AreEqual(5, pool.EndVisible);
            // Taller than the pool: the window starts at the first row and covers what it can.
            var big = Pool(1000);
            big.Layout(0, 5000);
            Assert.AreEqual(0, big.FirstVisible);
            Assert.AreEqual(90, big.EndVisible);
            AssertRange(0, 20, Shown(big));
        }

        [TestMethod]
        public void EveryScrollPositionKeepsTheVisibleRowsBound()
        {
            var pool = Pool(137, 168);
            var bound = new HashSet<int>();
            for (float top = -100; top < pool.ContentHeight + 100; top += 7.3f)
            {
                pool.Layout(top, Viewport);
                bound.Clear();
                foreach (int item in Shown(pool)) Assert.IsTrue(bound.Add(item), $"item {item} bound twice at {top}");
                for (int item = pool.FirstVisible; item < pool.EndVisible; item++)
                    Assert.IsTrue(bound.Contains(item), $"visible item {item} not bound at {top}");
                AssertSlotsHoldTheirItems(pool);
            }
        }

        [TestMethod]
        public void RejectsAnUnusablePool()
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new RowPool(0, Row, 2));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new RowPool(20, 0, 2));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new RowPool(20, float.NaN, 2));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new RowPool(20, Row, -1));
        }
    }
}

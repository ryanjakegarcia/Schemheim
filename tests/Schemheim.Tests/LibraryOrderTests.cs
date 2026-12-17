using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class LibraryOrderTests
    {
        private sealed class Item
        {
            public string Name;
            public BlueprintDetails Details;
            public long? Ticks;
        }

        // A row of count pieces, one metre apart along x, so the footprint is count x 1 m.
        private static BlueprintDetails Row(int count) => BlueprintDetails.From(new BlueprintDocument("test",
            Enumerable.Range(0, count).Select(i => PieceEntry.FromBlueprint(
                string.Format(CultureInfo.InvariantCulture, "wood_wall;Building;{0};0;0;0;0;0;1;;1;1;1", i))).ToList(),
            new List<SnapPointEntry>(), null, null, null));

        // A square of side x side pieces: fewer pieces than a long row can have, but a bigger footprint.
        private static BlueprintDetails Square(int side) => BlueprintDetails.From(new BlueprintDocument("test",
            Enumerable.Range(0, side * side).Select(i => PieceEntry.FromBlueprint(string.Format(CultureInfo.InvariantCulture,
                "wood_floor;Building;{0};0;{1};0;0;0;1;;1;1;1", (i % side) * 4, (i / side) * 4))).ToList(),
            new List<SnapPointEntry>(), null, null, null));

        private static readonly Item[] Items =
        {
            new Item { Name = "a", Details = Row(5), Ticks = 300 },
            new Item { Name = "b", Details = Square(3), Ticks = 100 },
            new Item { Name = "c" },
            new Item { Name = "d", Details = Row(30), Ticks = 200 },
            new Item { Name = "e", Details = Row(5), Ticks = -1 },
        };

        private static string Sorted(LibraryOrder order) =>
            string.Concat(LibraryOrders.Sort(Items, order, item => item.Details, item => item.Ticks).Select(item => item.Name));

        [TestMethod]
        public void UsualAndRecentKeepTheListedOrder()
        {
            Assert.AreEqual("abcde", Sorted(LibraryOrder.Usual));
            Assert.AreEqual("abcde", Sorted(LibraryOrder.Recent));
        }

        [TestMethod]
        public void MostPiecesPutsUnreadLastAndKeepsTiesInOrder()
        {
            // d 30, b 9, a and e 5 each (a listed first), c not read.
            Assert.AreEqual("dbaec", Sorted(LibraryOrder.MostPieces));
        }

        [TestMethod]
        public void LargestComparesTheFootprint()
        {
            // b 9 x 9 m, d 30 x 1 m, a and e 5 x 1 m.
            Assert.AreEqual("bdaec", Sorted(LibraryOrder.Largest));
        }

        [TestMethod]
        public void NewestFileUsesTheFileTimeAndPutsUncheckedLast()
        {
            Assert.AreEqual("adbce", Sorted(LibraryOrder.Newest));
        }

        [TestMethod]
        public void TheButtonStepsThroughEveryOrderAndBack()
        {
            var seen = new List<string>();
            var order = LibraryOrder.Usual;
            do { seen.Add(LibraryOrders.Name(order)); order = LibraryOrders.Next(order); } while (order != LibraryOrder.Usual);
            CollectionAssert.AreEqual(new[] { "Usual order", "Recent first", "Most pieces", "Largest", "Newest file" }, seen);
        }

        [TestMethod]
        public void NullItemsSortToNothing()
        {
            Assert.AreEqual(0, LibraryOrders.Sort<Item>(null, LibraryOrder.MostPieces, null, null).Count());
        }
    }
}

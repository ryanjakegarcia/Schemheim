using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class ParkedPlacementTests
    {
        private string directory;

        [TestInitialize]
        public void Create() => directory = Path.Combine(Path.GetTempPath(), "schemheim-parked-" + Guid.NewGuid().ToString("N"));

        [TestCleanup]
        public void Remove() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

        private void Touch(string name)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, name), "{}");
        }

        [TestMethod]
        public void MissingFolderHasNoParkedPlacements()
        {
            Assert.AreEqual(0, PlacementStore.ParkedPaths(directory, 1, 2).Length);
            Assert.AreEqual(Path.Combine(directory, "1-2-parked-1.json"), PlacementStore.NextParkedPath(directory, 1, 2));
        }

        [TestMethod]
        public void ListsNewestFirstAndOnlyThisWorldAndPlayer()
        {
            Touch("1-2.json");
            Touch("1-2-parked-3.json");
            Touch("1-2-parked-10.json");
            Touch("1-2-parked-1.json");
            Touch("1-22-parked-5.json");
            Touch("9-2-parked-4.json");
            Touch("1-2-parked-x.json");
            Touch("1-2-parked-.json");
            Touch("1-2-parked-4.json.tmp");
            var paths = PlacementStore.ParkedPaths(directory, 1, 2);
            CollectionAssert.AreEqual(new[] { "1-2-parked-10.json", "1-2-parked-3.json", "1-2-parked-1.json" },
                Array.ConvertAll(paths, Path.GetFileName));
            Assert.AreEqual("1-2-parked-11.json", Path.GetFileName(PlacementStore.NextParkedPath(directory, 1, 2)));
        }

        [TestMethod]
        public void NegativeIdsKeepTheirOwnFiles()
        {
            Touch("-5--7-parked-2.json");
            Touch("5-7-parked-9.json");
            var paths = PlacementStore.ParkedPaths(directory, -5, -7);
            Assert.AreEqual("-5--7-parked-2.json", Path.GetFileName(paths[0]));
            Assert.AreEqual(1, paths.Length);
        }

        [TestMethod]
        public void NumbersMustBePositiveDigits()
        {
            Assert.AreEqual(7, PlacementStore.ParkedNumber("/x/1-2-parked-7.json", 1, 2));
            Assert.AreEqual(0, PlacementStore.ParkedNumber("/x/1-2-parked-0.json", 1, 2));
            Assert.AreEqual(0, PlacementStore.ParkedNumber("/x/1-2-parked--3.json", 1, 2));
            Assert.AreEqual(0, PlacementStore.ParkedNumber("/x/1-2-parked-9999999999.json", 1, 2));
            Assert.AreEqual(0, PlacementStore.ParkedNumber("/x/1-2.json", 1, 2));
        }

        [TestMethod]
        public void ParkingStopsAtTheLimitUnlessOneIsBeingFreed()
        {
            for (int i = 1; i < PlacementStore.MaxParked; i++) Touch($"1-2-parked-{i}.json");
            Assert.IsTrue(PlacementStore.CanPark(directory, 1, 2, 0, out _));
            Touch($"1-2-parked-{PlacementStore.MaxParked}.json");
            Assert.IsFalse(PlacementStore.CanPark(directory, 1, 2, 0, out var error));
            StringAssert.Contains(error, PlacementStore.MaxParked.ToString());
            Assert.IsTrue(PlacementStore.CanPark(directory, 1, 2, 1, out _), "resuming one makes room for the current placement");
            Assert.IsTrue(PlacementStore.CanPark(directory, 9, 2, 0, out _), "other worlds have their own limit");
        }
    }
}

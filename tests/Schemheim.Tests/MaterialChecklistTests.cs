using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class MaterialChecklistTests
    {
        private static Dictionary<string, int> Wood(int amount) => new Dictionary<string, int> { ["Wood"] = amount };

        [TestMethod]
        public void ReopeningAChestReplacesItsCountAndTransfersAreNotCountedTwice()
        {
            var checklist = new MaterialChecklist();
            checklist.Observe("chest-1", Wood(20));
            checklist.Observe("chest-1", Wood(12));
            var row = checklist.Rows(Wood(40), Wood(8)).Single();
            Assert.AreEqual(12L, row.Stored);
            Assert.AreEqual(20L, row.Missing);
        }

        [TestMethod]
        public void SeparateChestsAndStacksAreSummedWithoutOverflow()
        {
            var checklist = new MaterialChecklist();
            checklist.Observe("one", Wood(12));
            checklist.Observe("two", Wood(8));
            var costs = new[] { new KeyValuePair<string, int>("Wood", int.MaxValue), new KeyValuePair<string, int>("Wood", 1) };
            var row = checklist.Rows(costs, Wood(3)).Single();
            Assert.AreEqual(2147483648L, row.Required);
            Assert.AreEqual(20L, row.Stored);
            Assert.AreEqual(2147483625L, row.Missing);
        }

        [TestMethod]
        public void BulkCheckingIsANoteAndNeverChangesMaterialCounts()
        {
            var checklist = new MaterialChecklist();
            checklist.CheckAll(checklist.Rows(Wood(40), Wood(0)));
            var row = checklist.Rows(Wood(40), Wood(0)).Single();
            Assert.IsTrue(row.Checked);
            Assert.AreEqual(40L, row.Missing);
            checklist.ClearChecks();
            Assert.IsFalse(checklist.Rows(Wood(40), Wood(0)).Single().Checked);
        }

        [TestMethod]
        public void SurplusDoesNotBecomeNegativeAndForgettingChestsClearsAvailability()
        {
            var checklist = new MaterialChecklist();
            checklist.Observe("one", Wood(100));
            Assert.AreEqual(0L, checklist.Rows(Wood(40), Wood(5)).Single().Missing);
            checklist.ForgetChests();
            Assert.AreEqual(35L, checklist.Rows(Wood(40), Wood(5)).Single().Missing);
            Assert.AreEqual(0, checklist.ChestCount);
        }

        [TestMethod]
        public void MaterialsStillToGatherAreListedFirst()
        {
            var rows = new[]
            {
                new MaterialChecklist.Row("$item_wood", 10, 10, 0, false),
                new MaterialChecklist.Row("$item_stone", 20, 5, 0, false),
                new MaterialChecklist.Row("$item_bronze", 4, 0, 4, false),
                new MaterialChecklist.Row("$item_flint", 3, 0, 0, false),
            };
            var names = MaterialChecklist.ForDisplay(rows, name => name.Substring(6)).Select(row => row.Name).ToArray();
            CollectionAssert.AreEqual(new[] { "$item_flint", "$item_stone", "$item_bronze", "$item_wood" }, names);
            Assert.AreEqual("2 of 4 materials still to gather", MaterialChecklist.Progress(rows));
        }

        [TestMethod]
        public void ProgressSaysWhenEverythingIsStocked()
        {
            Assert.AreEqual("Everything is in your bag or chests", MaterialChecklist.Progress(new[] { new MaterialChecklist.Row("a", 1, 1, 0, false) }));
            Assert.AreEqual("", MaterialChecklist.Progress(new MaterialChecklist.Row[0]));
        }

        [TestMethod]
        public void UncheckingRemovesOnlyThatMark()
        {
            var checklist = new MaterialChecklist();
            checklist.Check("$item_wood", true);
            checklist.Check("$item_stone", true);
            checklist.Check("$item_wood", false);
            checklist.Check("$item_flint", false);
            CollectionAssert.AreEqual(new[] { "$item_stone" }, checklist.CheckedNames);
            checklist.Check("$item_bronze", true);
            CollectionAssert.AreEqual(new[] { "$item_bronze", "$item_stone" }, checklist.CheckedNames, "sorted");
        }
    }
}

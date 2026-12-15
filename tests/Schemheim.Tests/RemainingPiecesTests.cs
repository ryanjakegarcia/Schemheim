using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    [TestClass]
    public class RemainingPiecesTests
    {
        private static PieceEntry Entry(string name, float x = 0) =>
            new PieceEntry(name, "Building", new Vector3(x, 0, 0), Quaternion.identity, "", Vector3.one);

        [TestMethod]
        public void LeavesOutBuiltPiecesInOrder()
        {
            var a = Entry("wood_wall", 0); var b = Entry("wood_floor", 1); var c = Entry("wood_beam", 2); var d = Entry("wood_roof", 3);
            var result = RemainingPieces.Select(new[] { a, b, c, d }, new[] { c, a });
            CollectionAssert.AreEqual(new[] { b, d }, result.Pieces.ToArray());
            Assert.AreEqual(2, result.Built);
            Assert.AreEqual(4, result.Total);
            Assert.AreEqual(RemainingPieces.Outcome.Partial, result.Outcome);
        }

        [TestMethod]
        public void TellsIdenticalPiecesApartByInstance()
        {
            // Two equal entries at one spot: only the built instance is left out.
            var first = Entry("wood_wall"); var second = Entry("wood_wall");
            var result = RemainingPieces.Select(new[] { first, second }, new[] { second });
            Assert.AreSame(first, result.Pieces.Single());
        }

        [TestMethod]
        public void EverythingBuiltLeavesNothing()
        {
            var a = Entry("wood_wall"); var b = Entry("wood_floor");
            var result = RemainingPieces.Select(new[] { a, b }, new[] { a, b });
            Assert.AreEqual(0, result.Pieces.Count);
            Assert.AreEqual(RemainingPieces.Outcome.AllBuilt, result.Outcome);
            StringAssert.Contains(RemainingPieces.Describe(result, "Hall", null), "nothing left to save");
        }

        [TestMethod]
        public void NothingBuiltKeepsEveryPieceAndSaysSo()
        {
            var pieces = new[] { Entry("wood_wall"), Entry("wood_floor") };
            var result = RemainingPieces.Select(pieces, null);
            CollectionAssert.AreEqual(pieces, result.Pieces.ToArray());
            Assert.AreEqual(RemainingPieces.Outcome.NoneBuilt, result.Outcome);
            StringAssert.Contains(RemainingPieces.Describe(result, "Hall", "Hall remaining"), "matches the original");
        }

        [TestMethod]
        public void PiecesNotInTheHologramStayToBuild()
        {
            // Pieces this game cannot show are not in the hologram, so they can never be built and are kept.
            var shown = Entry("wood_wall"); var unavailable = Entry("modded_piece");
            var result = RemainingPieces.Select(new[] { shown, unavailable }, new[] { shown });
            Assert.AreSame(unavailable, result.Pieces.Single());
            StringAssert.Contains(RemainingPieces.Describe(result, "Hall", "Hall remaining"), "1 of 2 pieces still to build (1 built left out)");
        }

        [TestMethod]
        public void IgnoresNullEntriesAndBuiltPiecesFromElsewhere()
        {
            var a = Entry("wood_wall");
            var result = RemainingPieces.Select(new[] { a, null }, new[] { Entry("wood_wall"), null });
            Assert.AreSame(a, result.Pieces.Single());
            Assert.AreEqual(1, result.Total);
            Assert.AreEqual(0, result.Built);
            Assert.AreEqual(RemainingPieces.Outcome.AllBuilt, RemainingPieces.Select(null, null).Outcome);
        }

        [TestMethod]
        public void RemainingCopyKeepsSnapPointsAndMetadata()
        {
            var a = Entry("wood_wall"); var b = Entry("wood_floor");
            var snaps = new[] { SnapPointEntry.At(new Vector3(1, 0, 0)) };
            var document = new BlueprintDocument("Hall", new[] { a, b }, snaps, "Ana", "A hall", "Halls");
            var result = RemainingPieces.Select(document.Pieces, new[] { a });
            var copy = document.With(document.Name, result.Pieces, document.SnapPoints);
            Assert.AreSame(b, copy.Pieces.Single());
            Assert.AreEqual(1, copy.SnapPoints.Count);
            Assert.AreEqual("Ana", copy.Creator);
            Assert.AreEqual("A hall", copy.Description);
            Assert.AreEqual("Halls", copy.Category);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    [TestClass]
    public class MaterialSwapTests
    {
        private static PieceEntry Entry(string name, string info = null) =>
            new PieceEntry(name, "Building", new Vector3(1.5f, 2, -3.25f), new Quaternion(0, 0.7071068f, 0, 0.7071068f), info, new Vector3(1, 2, 0.5f));

        private static MaterialSwap.Result Swap(string from, string to, params string[] names) =>
            MaterialSwap.Swap(names.Select(name => Entry(name)).ToList(), from, to, null);

        [DataTestMethod]
        [DataRow(MaterialSwap.Wood, MaterialSwap.Darkwood, "wood_beam", "darkwood_beam")]
        [DataRow(MaterialSwap.Wood, MaterialSwap.Darkwood, "wood_pole2", "darkwood_pole")]
        [DataRow(MaterialSwap.Wood, MaterialSwap.Darkwood, "wood_roof_45", "darkwood_roof_45")]
        [DataRow(MaterialSwap.Wood, MaterialSwap.Darkwood, "wood_roof_icorner", "darkwood_roof_icorner")]
        [DataRow(MaterialSwap.Darkwood, MaterialSwap.Wood, "darkwood_roof_top", "wood_roof_top")]
        [DataRow(MaterialSwap.Wood, MaterialSwap.IronWood, "wood_beam_26", "woodiron_beam_26")]
        [DataRow(MaterialSwap.IronWood, MaterialSwap.Wood, "woodiron_pole", "wood_pole2")]
        [DataRow(MaterialSwap.Darkwood, MaterialSwap.IronWood, "darkwood_beam_45", "woodiron_beam_45")]
        [DataRow(MaterialSwap.Stone, MaterialSwap.BlackMarble, "stone_wall_1x1", "blackmarble_1x1")]
        [DataRow(MaterialSwap.Stone, MaterialSwap.BlackMarble, "stone_wall_2x1", "blackmarble_2x1x1")]
        [DataRow(MaterialSwap.BlackMarble, MaterialSwap.Stone, "blackmarble_2x1x1", "stone_wall_2x1")]
        public void MapsEachFamily(string from, string to, string piece, string expected)
        {
            var result = Swap(from, to, piece);
            Assert.AreEqual(expected, result.Pieces.Single().name);
            Assert.AreEqual(1, result.Swapped);
            Assert.AreEqual(0, result.Unchanged);
            Assert.AreEqual(0, result.Unavailable);
        }

        [TestMethod]
        public void EveryDirectionHasAShapeAndEveryShapeRoundTrips()
        {
            Assert.IsTrue(MaterialSwap.Directions.Count > 0);
            foreach (var direction in MaterialSwap.Directions)
                Assert.AreNotEqual(direction.From, direction.To);
            Assert.IsTrue(MaterialSwap.Directions.Any(d => d.From == MaterialSwap.Wood && d.To == MaterialSwap.Darkwood));
            Assert.IsFalse(MaterialSwap.Directions.Any(d => d.From == MaterialSwap.Wood && d.To == MaterialSwap.Stone));
            Assert.AreEqual("wood_roof", MaterialSwap.Equivalent(MaterialSwap.Equivalent("wood_roof", "wood", "darkwood"), "darkwood", "wood"));
        }

        [TestMethod]
        public void UnknownPiecesAndUnmatchedShapesStayAsTheyAre()
        {
            var result = Swap(MaterialSwap.Wood, MaterialSwap.Darkwood, "piece_chest", "wood_pole", "woodwall", "stone_wall_1x1", "wood_beam");
            CollectionAssert.AreEqual(new[] { "piece_chest", "wood_pole", "woodwall", "stone_wall_1x1", "darkwood_beam" },
                result.Pieces.Select(p => p.name).ToArray());
            Assert.AreEqual(1, result.Swapped);
            Assert.AreEqual(4, result.Unchanged);
        }

        [TestMethod]
        public void UnavailableTargetIsLeftAloneAndCounted()
        {
            var pieces = new List<PieceEntry> { Entry("wood_beam"), Entry("wood_roof"), Entry("piece_chest") };
            var result = MaterialSwap.Swap(pieces, MaterialSwap.Wood, MaterialSwap.Darkwood, name => name != "darkwood_roof");
            CollectionAssert.AreEqual(new[] { "darkwood_beam", "wood_roof", "piece_chest" }, result.Pieces.Select(p => p.name).ToArray());
            Assert.AreSame(pieces[1], result.Pieces[1]);
            Assert.AreEqual(1, result.Swapped);
            Assert.AreEqual(1, result.Unchanged);
            Assert.AreEqual(1, result.Unavailable);
        }

        [TestMethod]
        public void SameFamilyOrUnknownFamilyChangesNothing()
        {
            var same = Swap(MaterialSwap.Wood, MaterialSwap.Wood, "wood_beam", "wood_roof");
            Assert.AreEqual(0, same.Swapped);
            Assert.AreEqual(2, same.Unchanged);
            CollectionAssert.AreEqual(new[] { "wood_beam", "wood_roof" }, same.Pieces.Select(p => p.name).ToArray());
            var unknown = Swap("copper", MaterialSwap.Darkwood, "wood_beam");
            Assert.AreEqual(0, unknown.Swapped);
            Assert.AreEqual("wood_beam", unknown.Pieces.Single().name);
            Assert.IsNull(MaterialSwap.Equivalent("wood_beam", null, MaterialSwap.Darkwood));
        }

        [TestMethod]
        public void NullAndEmptyInputGiveAnEmptyResult()
        {
            foreach (var pieces in new[] { null, new List<PieceEntry>() })
            {
                var result = MaterialSwap.Swap(pieces, MaterialSwap.Wood, MaterialSwap.Darkwood, null);
                Assert.AreEqual(0, result.Pieces.Count);
                Assert.AreEqual(0, result.Swapped + result.Unchanged + result.Unavailable);
            }
        }

        [TestMethod]
        public void TransformCategoryAndAdditionalInfoAreKept()
        {
            var original = new PieceEntry("wood_roof_top", "Roofs", new Vector3(4, 5.5f, -6), new Quaternion(0.1f, 0.2f, 0.3f, 0.9273618f),
                "note text", new Vector3(0.5f, 1.5f, 2));
            var swapped = MaterialSwap.Swap(new[] { original }, MaterialSwap.Wood, MaterialSwap.Darkwood, null).Pieces.Single();
            Assert.AreEqual("darkwood_roof_top", swapped.name);
            Assert.AreEqual("Roofs", swapped.category);
            Assert.AreEqual("note text", swapped.additionalInfo);
            Assert.AreEqual(original.posX, swapped.posX);
            Assert.AreEqual(original.posY, swapped.posY);
            Assert.AreEqual(original.posZ, swapped.posZ);
            Assert.AreEqual(original.rotX, swapped.rotX);
            Assert.AreEqual(original.rotY, swapped.rotY);
            Assert.AreEqual(original.rotZ, swapped.rotZ);
            Assert.AreEqual(original.rotW, swapped.rotW);
            Assert.AreEqual(original.scaleX, swapped.scaleX);
            Assert.AreEqual(original.scaleY, swapped.scaleY);
            Assert.AreEqual(original.scaleZ, swapped.scaleZ);
            Assert.AreEqual(original.line.Substring(original.line.IndexOf(';')), swapped.line.Substring(swapped.line.IndexOf(';')));
        }

        [TestMethod]
        public void NamesMatchWithoutRegardToCase()
        {
            var result = Swap(MaterialSwap.Wood, MaterialSwap.Darkwood, "Wood_Beam");
            Assert.AreEqual("darkwood_beam", result.Pieces.Single().name);
        }
    }
}

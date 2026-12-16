using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    // Round trips found by an outside review: each case wrote a file Schemheim could not read back.
    [TestClass]
    public class ReviewRoundTripTests
    {
        private static BlueprintDocument Parse(bool vbuild, params string[] lines)
        {
            Assert.IsTrue(BlueprintDocument.TryParse("file", lines, vbuild, out var document, out var error), error);
            return document;
        }

        [TestMethod]
        public void AnEscapedSemicolonInSignTextIsDroppedFromTheSavedLineToo()
        {
            var piece = PieceEntry.FromBlueprint("sign;Furniture;1;2;3;0;0;0;1;\"a\\u003bb\";1;1;1");
            Assert.AreEqual("ab", piece.additionalInfo);
            Assert.AreEqual(13, piece.line.Split(';').Length, piece.line);
            var back = PieceEntry.FromBlueprint(piece.line);
            Assert.AreEqual("ab", back.additionalInfo);
            Assert.AreEqual(1f, back.scaleX);
        }

        [TestMethod]
        public void CapturedSignTextWithASemicolonSavesAsAReadableLine()
        {
            var piece = new PieceEntry("sign", "Furniture", Vector3.zero, Quaternion.identity, "x;y", Vector3.one);
            Assert.AreEqual(13, piece.line.Split(';').Length, piece.line);
            var document = Parse(false, "#Pieces", piece.line);
            Assert.AreEqual("xy", document.Pieces.Single().additionalInfo);
        }

        [TestMethod]
        public void AVBuildPieceNameWithASemicolonIsRefusedOnLoad()
        {
            Assert.IsFalse(BlueprintDocument.TryParse("file", new[] { "mod;wall 0 0 0 1 0 0 0" }, true, out var document, out var error));
            Assert.IsNull(document);
            StringAssert.Contains(error, "';'");
        }

        [TestMethod]
        public void AQuoteWrappedDescriptionSurvivesInfinityHammerExport()
        {
            var floor = PieceEntry.FromBlueprint("wood_floor;Building;0;0;0;0;0;0;1;;1;1;1");
            var source = new BlueprintDocument("Hall", new List<PieceEntry> { floor }, description: "\"Built for Odin\"");
            var result = BlueprintExport.InfinityHammer(source);
            Assert.IsTrue(result.Dropped.Any(item => item.Contains("quotes around the description")), string.Join("; ", result.Dropped));
            var back = Parse(false, result.Lines.ToArray());
            Assert.AreEqual("\"Built for Odin\"", back.Description);
        }

        [TestMethod]
        public void ForgettingABrokenChestStopsCountingOnlyItsItems()
        {
            var checklist = new MaterialChecklist();
            checklist.Observe("broken", new Dictionary<string, int> { ["Wood"] = 20 });
            checklist.Observe("kept", new Dictionary<string, int> { ["Wood"] = 5 });
            checklist.Forget("broken");
            checklist.Forget("never-seen");
            Assert.AreEqual(1, checklist.ChestCount);
            Assert.AreEqual(5L, checklist.Rows(new Dictionary<string, int> { ["Wood"] = 30 }, new Dictionary<string, int>()).Single().Stored);
        }
    }
}

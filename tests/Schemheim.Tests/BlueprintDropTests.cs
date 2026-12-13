using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintDropTests
    {
        [TestMethod]
        public void PiecesBelowCornerARaiseTheOriginAboveTheFeet()
        {
            // The capture from issue #3: walls 0.66 m below corner A.
            float lowest = BlueprintDrop.LowestOrigin(new[] { -0.66f, -0.66f, 1.34f, 2f });
            Assert.AreEqual(-0.66f, lowest);
            var origin = BlueprintDrop.OriginAtFeet(new Vector3(10, 30, -5), lowest);
            Assert.AreEqual(10f, origin.x);
            Assert.AreEqual(30.66f, origin.y, 1e-4f);
            Assert.AreEqual(-5f, origin.z);
            Assert.AreEqual(30f, origin.y + lowest, 1e-4f, "lowest piece lands at the feet");
        }

        [TestMethod]
        public void PiecesAboveCornerALowerTheOrigin()
        {
            float lowest = BlueprintDrop.LowestOrigin(new[] { 3f, 5f });
            Assert.AreEqual(27f, BlueprintDrop.OriginAtFeet(new Vector3(0, 30, 0), lowest).y, 1e-4f);
        }

        [TestMethod]
        public void PiecesAtCornerALeaveTheOriginAtTheFeet()
        {
            float lowest = BlueprintDrop.LowestOrigin(new[] { 0f, 2f });
            Assert.AreEqual(new Vector3(1, 2, 3), BlueprintDrop.OriginAtFeet(new Vector3(1, 2, 3), lowest));
        }

        [TestMethod]
        public void NoUsableHeightsMeansNoOffset()
        {
            Assert.AreEqual(0f, BlueprintDrop.LowestOrigin(new float[0]));
            Assert.AreEqual(0f, BlueprintDrop.LowestOrigin(new[] { float.NaN, float.NegativeInfinity }));
            Assert.AreEqual(-1f, BlueprintDrop.LowestOrigin(new[] { float.NaN, -1f, float.PositiveInfinity }));
        }
    }
}

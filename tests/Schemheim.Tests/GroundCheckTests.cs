using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class GroundCheckTests
    {
        [TestMethod]
        public void FlatGroundIsOk()
        {
            var result = GroundCheck.Measure(new[] { (10f, 10f), (10.2f, 10f), (9.8f, 10f) });
            Assert.AreEqual(3, result.Checked);
            Assert.AreEqual(0, result.Floating);
            Assert.AreEqual(0, result.Buried);
            Assert.AreEqual("ground OK", GroundCheck.Describe(result));
        }

        [TestMethod]
        public void SlopeShowsFloatingAndBuriedPieces()
        {
            var result = GroundCheck.Measure(new[] { (10f, 8.8f), (10f, 9.5f), (10f, 10.6f), (10f, 10f) });
            Assert.AreEqual(2, result.Floating);
            Assert.AreEqual(1.2f, result.MaxGap, 1e-4f);
            Assert.AreEqual(1, result.Buried);
            Assert.AreEqual(0.6f, result.MaxDepth, 1e-4f);
            Assert.AreEqual("ground: 2 float ≤1.2 m, 1 buried ≤0.6 m", GroundCheck.Describe(result));
        }

        [TestMethod]
        public void OnlyFloatingOrOnlyBuriedNameJustThatSide()
        {
            Assert.AreEqual("ground: 1 float ≤2.0 m", GroundCheck.Describe(GroundCheck.Measure(new[] { (12f, 10f) })));
            Assert.AreEqual("ground: 1 buried ≤0.5 m", GroundCheck.Describe(GroundCheck.Measure(new[] { (9.5f, 10f) })));
        }

        [TestMethod]
        public void UnusableSamplesAreSkipped()
        {
            var result = GroundCheck.Measure(new[] { (float.NaN, 1f), (1f, float.PositiveInfinity) });
            Assert.AreEqual(0, result.Checked);
            Assert.AreEqual("", GroundCheck.Describe(result));
        }

        [TestMethod]
        public void BottomBandAndStride()
        {
            Assert.IsTrue(GroundCheck.InBottomBand(-0.6f, -0.66f));
            Assert.IsFalse(GroundCheck.InBottomBand(1.34f, -0.66f));
            Assert.AreEqual(1, GroundCheck.Stride(500));
            Assert.AreEqual(2, GroundCheck.Stride(501));
            Assert.AreEqual(20, GroundCheck.Stride(10000));
        }
    }
}

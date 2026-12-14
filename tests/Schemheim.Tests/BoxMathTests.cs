using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    [TestClass]
    public class BoxMathTests
    {
        [TestMethod]
        public void MovesTurnsAndScalesTheBox()
        {
            var local = new Bounds(new Vector3(1, 0, 0), new Vector3(4, 2, 1));
            // Moved 10 m along x, a quarter turn about y, twice as wide (Unity's TRS is native, so built by hand).
            var matrix = new Matrix4x4(new Vector4(0, 0, -2, 0), new Vector4(0, 1, 0, 0), new Vector4(1, 0, 0, 0), new Vector4(10, 0, 0, 1));
            var box = BoxMath.Transform(local, matrix);
            Assert.AreEqual(10f, box.center.x, 1e-4f);
            Assert.AreEqual(-2f, box.center.z, 1e-4f, "the offset turns with the box");
            Assert.AreEqual(1f, box.size.x, 1e-4f, "a quarter turn swaps width and depth");
            Assert.AreEqual(2f, box.size.y, 1e-4f);
            Assert.AreEqual(8f, box.size.z, 1e-4f, "scaled before turning");
        }

        [TestMethod]
        public void IdentityKeepsTheBox()
        {
            var local = new Bounds(new Vector3(1, 2, 3), new Vector3(4, 5, 6));
            var box = BoxMath.Transform(local, Matrix4x4.identity);
            Assert.AreEqual(local.center, box.center);
            Assert.AreEqual(local.size, box.size);
        }
    }
}

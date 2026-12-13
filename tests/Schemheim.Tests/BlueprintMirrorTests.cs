using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintMirrorTests
    {
        private static Quaternion Axis(float degrees, Vector3 axis)
        {
            double half = degrees * Math.PI / 360;
            axis = axis.normalized;
            float s = (float)Math.Sin(half);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, (float)Math.Cos(half));
        }

        private static PieceEntry Entry(string name, Vector3 position, Quaternion rotation, string info = null) =>
            new PieceEntry(name, "Building", position, rotation, info, new Vector3(1, 2, 1));

        private static void Near(Vector3 expected, Vector3 actual, string message = null)
        {
            Assert.AreEqual(expected.x, actual.x, 1e-4f, message);
            Assert.AreEqual(expected.y, actual.y, 1e-4f, message);
            Assert.AreEqual(expected.z, actual.z, 1e-4f, message);
        }

        private static Vector3 Flip(Vector3 v) => new Vector3(-v.x, v.y, v.z);

        [TestMethod]
        public void PositionFlipsAcrossLocalXAndKeepsEverythingElse()
        {
            var entry = Entry("wood_wall", new Vector3(3, 1.5f, -2), Quaternion.identity, "sign text");
            var mirrored = BlueprintMirror.Piece(entry);
            Assert.AreEqual("wood_wall", mirrored.name);
            Assert.AreEqual("Building", mirrored.category);
            Assert.AreEqual("sign text", mirrored.additionalInfo);
            Assert.AreEqual(-3f, mirrored.posX);
            Assert.AreEqual(1.5f, mirrored.posY);
            Assert.AreEqual(-2f, mirrored.posZ);
            Assert.AreEqual(new Vector3(1, 2, 1), mirrored.GetScale());
        }

        [TestMethod]
        public void YawTurnsTheOtherWay()
        {
            var entry = Entry("wood_wall", Vector3.zero, Axis(30, Vector3.up));
            var mirrored = BlueprintMirror.Piece(entry).GetRotation();
            var expected = Axis(-30, Vector3.up);
            Assert.AreEqual(expected.y, mirrored.y, 1e-5f);
            Assert.AreEqual(expected.w, mirrored.w, 1e-5f);
        }

        [TestMethod]
        public void SymmetricPieceLandsOnTheMirrorImage()
        {
            // A piece symmetric across its own X axis looks like the reflection of the original
            // when each of its points p maps to where the original's point Flip(p) went, reflected.
            var rotation = Axis(37, new Vector3(0.3f, 1, -0.4f));
            var position = new Vector3(2.5f, 1, -4);
            var mirrored = BlueprintMirror.Piece(Entry("roof", position, rotation));
            foreach (var point in new[] { new Vector3(1, 0, 0), new Vector3(0.5f, 2, -1), new Vector3(-2, 0.3f, 4) })
            {
                var original = position + rotation * point;
                var reflected = mirrored.GetPosition() + mirrored.GetRotation() * Flip(point);
                Near(Flip(original), reflected, $"point {point}");
            }
        }

        [TestMethod]
        public void MirroringTwiceRestoresTheBlueprint()
        {
            var document = new BlueprintDocument("Hall",
                new[] { Entry("wood_floor", new Vector3(1.25f, 0, 3), Axis(90, Vector3.up)),
                        Entry("wood_stair", new Vector3(-0.7f, 2, 1), Axis(-22.5f, Vector3.up), "x") },
                new[] { SnapPointEntry.At(new Vector3(0.1f, 0, -3)) });
            var twice = BlueprintMirror.Apply(BlueprintMirror.Apply(document));
            CollectionAssert.AreEqual(document.Serialize().ToList(), twice.Serialize().ToList());
        }

        [TestMethod]
        public void SnapPointsFlipWithThePieces()
        {
            var document = new BlueprintDocument("Hall", new[] { Entry("wood_floor", Vector3.zero, Quaternion.identity) },
                new[] { SnapPointEntry.At(new Vector3(2, 1, -3)) });
            var mirrored = BlueprintMirror.Apply(document);
            Assert.AreEqual("Hall", mirrored.Name);
            Assert.AreEqual(new Vector3(-2, 1, -3), mirrored.SnapPoints.Single().Position);
        }

        [TestMethod]
        public void OriginShiftKeepsTheFootprintInPlace()
        {
            var document = new BlueprintDocument("Hall",
                new[] { Entry("a", new Vector3(1, 0, 0), Quaternion.identity),
                        Entry("b", new Vector3(5, 0, 2), Quaternion.identity),
                        Entry("c", new Vector3(3, 1, 1), Quaternion.identity) });
            var mirrored = BlueprintMirror.Apply(document);
            float shift = BlueprintMirror.OriginShift(document);
            Assert.AreEqual(6f, shift);
            var yaw = Axis(45, Vector3.up);
            var origin = new Vector3(100, 20, -50);
            var moved = origin + yaw * new Vector3(shift, 0, 0);
            // Each piece lands at the same distance from the middle of the X range, on the other side.
            for (int i = 0; i < document.Pieces.Count; i++)
            {
                var before = document.Pieces[i].GetPosition();
                var flipped = new Vector3(shift - before.x, before.y, before.z);
                Near(origin + yaw * flipped, moved + yaw * mirrored.Pieces[i].GetPosition(), document.Pieces[i].name);
            }
            // The footprint keeps its X extent.
            Assert.AreEqual(5f, shift + mirrored.Pieces.Max(piece => piece.posX));
            Assert.AreEqual(1f, shift + mirrored.Pieces.Min(piece => piece.posX));
        }

        [TestMethod]
        public void EmptyBlueprintNeedsNoShift()
        {
            Assert.AreEqual(0f, BlueprintMirror.OriginShift(new BlueprintDocument("Empty", new PieceEntry[0])));
        }
    }
}

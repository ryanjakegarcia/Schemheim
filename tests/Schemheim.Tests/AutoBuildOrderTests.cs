using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    [TestClass]
    public class AutoBuildOrderTests
    {
        private static readonly string[] Enclosing = { "woodwall", "wood_wall_half", "wood_door", "wood_pole_log_4" };

        [TestMethod]
        public void LowerLayersComeFirstThenInsideOut()
        {
            var positions = new List<Vector3>
            {
                new Vector3(0, 0, 0),   // corner, ground layer
                new Vector3(4, 4, 2),   // centre, upper layer
                new Vector3(4, 0, 2),   // centre, ground layer
                new Vector3(8, 0, 4),   // corner, ground layer
                new Vector3(2, 0, 2),   // halfway out, ground layer
            };
            var layers = new BlueprintLayers(positions.Select(p => p.y));
            CollectionAssert.AreEqual(new[] { 2, 4, 0, 3, 1 }, AutoBuildOrder.Compute(positions, layers.OrdinalOf));
        }

        [TestMethod]
        public void DepthIsMeasuredInMetresFromTheNearestSide()
        {
            // 20 m long, 4 m wide: a piece 1 m in from a long wall is nearer the outline than one
            // 2 m in from both long walls, although it is nearer the centre of the footprint.
            var positions = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(20, 0, 4), new Vector3(10, 0, 3), new Vector3(4, 0, 2) };
            var order = AutoBuildOrder.Compute(positions, _ => 1);
            Assert.IsTrue(Array.IndexOf(order, 3) < Array.IndexOf(order, 2));
        }

        [TestMethod]
        public void EmptyAndSinglePieceBlueprints()
        {
            Assert.AreEqual(0, AutoBuildOrder.Compute(new List<Vector3>(), _ => 1).Length);
            CollectionAssert.AreEqual(new[] { 0 }, AutoBuildOrder.Compute(new List<Vector3> { Vector3.one }, _ => 1));
        }

        [TestMethod]
        public void PlacingRestartsFromTheBestPiece()
        {
            var queue = new AutoBuildQueue();
            queue.SetOrder(new[] { 2, 0, 1 });
            Assert.AreEqual(2, queue.Next(3, 0f, _ => true));
            Assert.IsTrue(queue.TryAttempt(0.5f));
            Assert.AreEqual(2, queue.Attempted);
            queue.Placed();
            Assert.IsNull(queue.Attempted);
            Assert.AreEqual(0, queue.Next(3, 0.5f, index => index != 2), "the scan starts again at the top of the order");
        }

        [TestMethod]
        public void AMissedPieceWaitsBeforeItIsTriedAgain()
        {
            var queue = new AutoBuildQueue();
            queue.SetOrder(new[] { 1, 0 });
            Assert.AreEqual(1, queue.Next(2, 0f, _ => true));
            Assert.IsTrue(queue.TryAttempt(0.5f));
            queue.Missed(0.5f);
            Assert.AreEqual(0, queue.Next(2, 0.6f, _ => true));
            Assert.IsTrue(queue.TryAttempt(1.1f));
            queue.Placed(1.1f);
            // Piece 1 waits after its miss; piece 0 was just placed (it would only be eligible again if it fell).
            Assert.IsNull(queue.Next(2, 1.2f, _ => true), "both pieces are waiting");
            Assert.AreEqual(1, queue.Next(2, 0.5f + AutoBuildQueue.RetryDelay + 0.1f, _ => true));
        }

        // A placed piece that collapses comes back Missing; it must not be re-placed once a second.
        [TestMethod]
        public void APieceThatKeepsFallingWaitsLongerAndIsThenLeftAlone()
        {
            var queue = new AutoBuildQueue();
            float now = 0;
            for (int placed = 1; placed <= AutoBuildQueue.MaxPlacements; placed++)
            {
                Assert.AreEqual(0, queue.Next(1, now, _ => true), $"placement {placed}");
                Assert.IsTrue(queue.TryAttempt(now + 1));
                now += 1;
                queue.Placed(now);
                if (placed < AutoBuildQueue.MaxPlacements)
                {
                    Assert.IsNull(queue.Next(1, now + 0.6f, _ => true), "waits after falling");
                    now += AutoBuildQueue.RetryDelay * placed + 0.1f;
                }
            }
            Assert.AreEqual(1, queue.GaveUp);
            Assert.IsNull(queue.Next(1, now + 1000, _ => true), "left alone");
            queue.Reset();
            Assert.AreEqual(0, queue.Next(1, now + 1000, _ => true), "a reset tries again");
        }

        [TestMethod]
        public void AWrongSizedOrderIsIgnored()
        {
            var queue = new AutoBuildQueue();
            queue.SetOrder(new[] { 1, 0 });
            Assert.AreEqual(0, queue.Next(3, 0f, _ => true));
        }

        // The in-game stall, replayed. The ground layer of the showcase Longhouse is built from
        // outside it. A piece is reachable unless a built wall or post stands between it and the
        // nearest side of the footprint, which is what hammer assistance's first-collider rays see.
        // In file order the walls close the house while floors are still missing; inside-out, every
        // ground-layer piece gets built. The fixture is the Longhouse exactly as filmed: its generator
        // stood walls and posts on y = 0 although they pivot at their centre (since corrected, along
        // with its flipped roof slabs), which is what put them in the floor's layer.
        [TestMethod]
        public void TheLonghouseGroundLayerIsNoLongerClosedOffByItsWalls()
        {
            Assert.IsTrue(BlueprintDocument.TryParse("Longhouse", File.ReadLines("resources/Longhouse-as-filmed.blueprint"), false,
                out var document, out var error), error);
            var layers = new BlueprintLayers(document.Pieces.Select(p => p.posY));
            var ground = document.Pieces.Where(p => layers.OrdinalOf(p.posY) == 1).ToList();
            Assert.IsTrue(ground.Count > 60, "the ground layer holds the floor, the walls and the posts");

            Assert.IsTrue(Simulate(ground, ordered: false) < ground.Count, "file order closes the house off early (the bug)");
            Assert.AreEqual(ground.Count, Simulate(ground, ordered: true));
        }

        private static int Simulate(IList<PlanBuild.Blueprints.PieceEntry> pieces, bool ordered)
        {
            var positions = pieces.Select(p => p.GetPosition()).ToList();
            float minX = positions.Min(p => p.x), maxX = positions.Max(p => p.x);
            float minZ = positions.Min(p => p.z), maxZ = positions.Max(p => p.z);
            var built = new bool[pieces.Count];
            bool Encloses(int i) => Enclosing.Contains(pieces[i].name);

            bool Reachable(int i)
            {
                if (Encloses(i)) return true;
                var p = positions[i];
                // The nearest side of the footprint, and the strip of it in front of this piece.
                var sides = new (float distance, Func<Vector3, bool> inFront)[]
                {
                    (p.x - minX, q => q.x < p.x && Math.Abs(q.z - p.z) <= 1.5f),
                    (maxX - p.x, q => q.x > p.x && Math.Abs(q.z - p.z) <= 1.5f),
                    (p.z - minZ, q => q.z < p.z && Math.Abs(q.x - p.x) <= 1.5f),
                    (maxZ - p.z, q => q.z > p.z && Math.Abs(q.x - p.x) <= 1.5f),
                };
                var side = sides.OrderBy(s => s.distance).First();
                return !Enumerable.Range(0, pieces.Count).Any(j => built[j] && Encloses(j) && side.inFront(positions[j]));
            }

            var queue = new AutoBuildQueue();
            if (ordered) queue.SetOrder(AutoBuildOrder.Compute(positions, _ => 1));
            float now = 0;
            for (int step = 0; step < 5000 && built.Contains(false); step++, now += 0.5f)
            {
                if (queue.Attempted is int attempted)
                {
                    if (built[attempted]) queue.Placed(); else queue.Missed(now);
                }
                if (queue.Next(pieces.Count, now, i => !built[i]) is int next && queue.TryAttempt(now + 0.5f) && Reachable(next))
                    built[next] = true;
            }
            return built.Count(b => b);
        }
    }
}

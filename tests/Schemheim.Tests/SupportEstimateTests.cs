using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;
using UnityEngine;
using static PlanBuild.Client.SupportEstimate;

namespace PlanBuildTest
{
    [TestClass]
    public class SupportEstimateTests
    {
        private static readonly Strength Wood = For(0);

        private static Node At(float x, float y, bool grounded = false, bool supports = true) =>
            new Node(new Vector3(x, y, 0), new Vector3(x, y, 0), Wood, grounded, supports);

        // Each node touches the next one in the list.
        private static IReadOnlyList<IReadOnlyList<int>> Chain(int count) => Enumerable.Range(0, count)
            .Select(i => (IReadOnlyList<int>)new[] { i - 1, i + 1 }.Where(j => j >= 0 && j < count).ToList()).ToList();

        [TestMethod]
        public void WoodTowerHoldsSevenLevelsAboveGround()
        {
            var nodes = Enumerable.Range(0, 11).Select(i => At(0, i * 2f, grounded: i == 0)).ToList();
            var support = Solve(nodes, Chain(nodes.Count));
            Assert.AreEqual(100f, support[0]);
            Assert.AreEqual(73.75f, support[1], 1e-3f, "straight down loses the vertical rate over 2.1 m");
            var holds = nodes.Select((node, i) => Holds(node, support[i])).ToList();
            Assert.IsTrue(holds.Take(8).All(x => x), "ground + 7 levels");
            Assert.IsFalse(holds[8], "the 8th level falls below wood's minimum of 10");
        }

        [TestMethod]
        public void WoodCantileverHoldsFourBeams()
        {
            var nodes = Enumerable.Range(0, 7).Select(i => At(i * 2f, 0, grounded: i == 0)).ToList();
            var support = Solve(nodes, Chain(nodes.Count));
            Assert.AreEqual(58f, support[1], 1e-3f, "sideways loses the horizontal rate over 2.1 m");
            var holds = nodes.Select((node, i) => Holds(node, support[i])).ToList();
            CollectionAssert.AreEqual(new[] { true, true, true, true, true, false, false }, holds);
        }

        [TestMethod]
        public void BridgeBetweenTwoPostsIsStrongerInTheMiddle()
        {
            // Posts at both ends; the middle beam rests on two supports on opposite sides, slightly below it.
            var nodes = new List<Node> { At(-2, -0.5f, grounded: true), At(0, 0), At(2, -0.5f, grounded: true) };
            var around = new List<IReadOnlyList<int>> { new[] { 1 }, new[] { 0, 2 }, new[] { 1 } };
            float bridged = Solve(nodes, around)[1];
            float oneSided = Solve(nodes.Take(2).ToList(), new List<IReadOnlyList<int>> { new[] { 1 }, new[] { 0 } })[1];
            Assert.IsTrue(bridged >= oneSided);
            Assert.IsTrue(Holds(nodes[1], bridged));
        }

        [TestMethod]
        public void FloatingPiecesHaveNoSupport()
        {
            var nodes = new List<Node> { At(0, 0, grounded: true), At(10, 5), At(12, 5) };
            var around = new List<IReadOnlyList<int>> { new int[0], new[] { 2 }, new[] { 1 } };
            var support = Solve(nodes, around);
            Assert.AreEqual(0f, support[1]);
            Assert.AreEqual(0f, support[2]);
            Assert.IsFalse(Holds(nodes[1], support[1]));
        }

        [TestMethod]
        public void NonSupportingPiecesPassNothingOn()
        {
            var nodes = new List<Node> { At(0, 0, grounded: true), At(0, 2, supports: false), At(0, 4) };
            var support = Solve(nodes, Chain(3));
            Assert.IsTrue(support[1] > 0, "it is itself supported");
            Assert.AreEqual(0f, support[2], "but does not carry the piece above");
        }

        [TestMethod]
        public void BuiltPiecesKeepTheSupportTheGameReports()
        {
            // A wall already built on a weak spot (support 20) carries less than one standing on the ground.
            var nodes = new List<Node>
            {
                new Node(Vector3.zero, Vector3.zero, Wood, false, known: 20),
                new Node(new Vector3(0, 2, 0), new Vector3(0, 2, 0), Wood, false),
            };
            var support = Solve(nodes, Chain(2));
            Assert.AreEqual(20f, support[0]);
            Assert.AreEqual(20f * (1 - 0.125f * 2.1f), support[1], 1e-3f);
            Assert.IsTrue(Holds(nodes[1], support[1]));
        }

        [TestMethod]
        public void SupportNeverExceedsTheMaterialMaximum()
        {
            var stone = For(1);
            var nodes = new List<Node>
            {
                new Node(Vector3.zero, Vector3.zero, stone, true),
                new Node(new Vector3(0, 0.1f, 0), new Vector3(0, 0.1f, 0), Wood, false),
            };
            var support = Solve(nodes, Chain(2));
            Assert.AreEqual(Wood.Max, support[1]);
        }

        [TestMethod]
        public void MaterialsMatchTheGame()
        {
            Assert.AreEqual(100f, Wood.Max);
            Assert.AreEqual(10f, Wood.Min);
            Assert.AreEqual(0.2f, Wood.HorizontalLoss);
            Assert.AreEqual(0.125f, Wood.VerticalLoss);
            Assert.AreEqual(1000f, For(1).Max, "stone");
            Assert.AreEqual(200f, For(8).Max, "timberwood");
            Assert.AreEqual(0f, For(99).Max, "unknown materials give no support");
        }

        [TestMethod]
        public void NeighboursAreTouchingBoxes()
        {
            var boxes = new[]
            {
                new Bounds(new Vector3(0, 0, 0), new Vector3(2, 0.2f, 2)),
                new Bounds(new Vector3(2.05f, 0, 0), new Vector3(2, 0.2f, 2)),
                new Bounds(new Vector3(0, 1.1f, 0), new Vector3(0.2f, 2, 0.2f)),
                new Bounds(new Vector3(20, 0, 0), new Vector3(2, 0.2f, 2)),
            };
            var around = Neighbours(boxes);
            CollectionAssert.AreEquivalent(new[] { 1, 2 }, around[0]);
            CollectionAssert.AreEquivalent(new[] { 0 }, around[1]);
            CollectionAssert.AreEquivalent(new[] { 0 }, around[2]);
            Assert.AreEqual(0, around[3].Count);
        }

        [TestMethod]
        public void LargeBoxesSpanningCellsAreListedOnce()
        {
            var boxes = new[]
            {
                new Bounds(Vector3.zero, new Vector3(10, 10, 10)),
                new Bounds(new Vector3(1, 1, 1), Vector3.one),
            };
            var around = Neighbours(boxes);
            Assert.AreEqual(1, around[0].Count);
            Assert.AreEqual(1, around[1].Count);
        }

        [TestMethod]
        public void EmptyBuildsGiveEmptyResults()
        {
            Assert.AreEqual(0, Neighbours(new Bounds[0]).Length);
            Assert.AreEqual(0, Solve(new List<Node>(), new List<IReadOnlyList<int>>()).Length);
        }

        [TestMethod]
        public void InputOrderDoesNotChangeTheResult()
        {
            // A wood frame: posts on the ground, a beam course and a floor held from both ends, listed top first.
            var nodes = new List<Node>();
            for (int y = 3; y >= 0; y--)
                for (int x = 0; x < 6; x++)
                    if (y > 0 || x == 0 || x == 5)
                        nodes.Add(At(x * 2f, y * 2f, grounded: y == 0));
            var boxes = nodes.Select(n => new Bounds(n.Com, new Vector3(2, 2, 2))).ToList();
            var support = Solve(nodes, Neighbours(boxes));

            var order = Enumerable.Range(0, nodes.Count).Reverse().ToList();
            var shuffled = order.Select(i => nodes[i]).ToList();
            var again = Solve(shuffled, Neighbours(order.Select(i => boxes[i]).ToList()));
            for (int k = 0; k < order.Count; k++)
                Assert.AreEqual(support[order[k]], again[k], 1e-3f, $"piece {order[k]}");
        }

        [TestMethod]
        public void NeighboursWorkAcrossNegativeCoordinates()
        {
            // Boxes meeting at x = 0 and y = 0 fall into different grid cells but still touch.
            var boxes = new[]
            {
                new Bounds(new Vector3(-1, -1, -1), new Vector3(2, 2, 2)),
                new Bounds(new Vector3(1.05f, -1, -1), new Vector3(2, 2, 2)),
                new Bounds(new Vector3(-1, 1.05f, -1), new Vector3(2, 2, 2)),
                new Bounds(new Vector3(-1, -1, -3.2f), new Vector3(2, 2, 2)),
            };
            var around = Neighbours(boxes);
            CollectionAssert.AreEquivalent(new[] { 1, 2 }, around[0]);
            Assert.AreEqual(0, around[3].Count, "a gap of 0.2 m is wider than the margin");
        }

        [TestMethod]
        public void GroundedPiecesHoldWhateverTheirMaterial()
        {
            var nodes = new List<Node> { new Node(Vector3.zero, Vector3.zero, For(99), true) };
            Assert.IsTrue(Holds(nodes[0], Solve(nodes, Chain(1))[0]));
        }

        [TestMethod]
        public void BuiltPieceThatCarriesNothingPassesNoSupportOn()
        {
            var nodes = new List<Node>
            {
                new Node(Vector3.zero, Vector3.zero, Wood, false, supports: false, known: 100),
                At(0, 2),
            };
            var support = Solve(nodes, Chain(2));
            Assert.AreEqual(0f, support[1]);
        }

        [TestMethod]
        public void ReportedSupportIsUsedAsIsAndCanBeTooLow()
        {
            var nodes = new List<Node>
            {
                new Node(Vector3.zero, Vector3.zero, Wood, false, known: 150),
                new Node(new Vector3(0, 3, 0), new Vector3(0, 3, 0), Wood, false, known: 5),
            };
            var support = Solve(nodes, new List<IReadOnlyList<int>> { new int[0], new int[0] });
            Assert.AreEqual(150f, support[0], "the game's value is not clamped");
            Assert.IsFalse(Holds(nodes[1], support[1]), "a built piece below its minimum is about to break");
        }

        [TestMethod]
        public void NeighbourMarginDecidesWhetherAGapTouches()
        {
            var boxes = new[] { new Bounds(Vector3.zero, Vector3.one * 2), new Bounds(new Vector3(2.15f, 0, 0), Vector3.one * 2) };
            Assert.AreEqual(0, Neighbours(boxes)[0].Count, "0.15 m is wider than the default 0.1 m");
            Assert.AreEqual(1, Neighbours(boxes, margin: 0.2f)[0].Count);
            Assert.AreEqual(1, Neighbours(boxes, margin: 0.2f, cell: 0.5f)[0].Count, "small cells find the same pairs");
        }
    }
}

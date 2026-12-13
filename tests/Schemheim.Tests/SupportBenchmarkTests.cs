using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;
using UnityEngine;
using static PlanBuild.Client.SupportEstimate;

namespace PlanBuildTest
{
    [TestClass]
    public class SupportBenchmarkTests
    {
        // Synthetic 10,000-piece builds: the hold counts pin the result, and the timings are printed
        // (dotnet test --logger "console;verbosity=detailed") to compare solver changes.
        private static int Run(string name, List<Node> nodes, List<Bounds> boxes)
        {
            var watch = Stopwatch.StartNew();
            var around = Neighbours(boxes);
            long n = watch.ElapsedMilliseconds;
            watch.Restart();
            var support = Solve(nodes, around);
            long s = watch.ElapsedMilliseconds;
            int holds = 0;
            for (int i = 0; i < nodes.Count; i++) if (Holds(nodes[i], support[i])) holds++;
            System.Console.WriteLine($"{name}: {nodes.Count} pieces, neighbours {n} ms, solve {s} ms, {holds} hold");
            return holds;
        }

        private static void Add(List<Node> nodes, List<Bounds> boxes, Vector3 centre, Vector3 size, int material, bool grounded)
        {
            nodes.Add(new Node(centre, centre, For(material), grounded));
            boxes.Add(new Bounds(centre, size));
        }

        // A flat floor 100 x 100 of 2 m tiles held only along one edge.
        private static int Floor(int material)
        {
            var nodes = new List<Node>(); var boxes = new List<Bounds>();
            for (int x = 99; x >= 0; x--)
                for (int z = 0; z < 100; z++)
                    Add(nodes, boxes, new Vector3(x * 2, 0, z * 2), new Vector3(2, 0.2f, 2), material, x == 99);
            return Run($"floor {material}", nodes, boxes);
        }

        // A tower 10 x 10 x 100 of 2 m cubes on the ground.
        private static int Tower(int material)
        {
            var nodes = new List<Node>(); var boxes = new List<Bounds>();
            for (int y = 99; y >= 0; y--)
                for (int x = 0; x < 10; x++)
                    for (int z = 0; z < 10; z++)
                        Add(nodes, boxes, new Vector3(x * 2, y * 2, z * 2), new Vector3(2, 2, 2), material, y == 0);
            return Run($"tower {material}", nodes, boxes);
        }

        [TestMethod]
        public void FloorsReachAsFarAsTheirMaterial()
        {
            Assert.AreEqual(500, Floor(0), "wood: 5 rows");
            Assert.AreEqual(100, Floor(1), "stone: the grounded row only");
            Assert.AreEqual(2500, Floor(2), "iron: 25 rows");
        }

        [TestMethod]
        public void TowersReachAsHighAsTheirMaterial()
        {
            Assert.AreEqual(800, Tower(0), "wood: 8 levels");
            Assert.AreEqual(800, Tower(1), "stone: 8 levels");
            Assert.AreEqual(2500, Tower(2), "iron: 25 levels");
        }

        [TestMethod]
        public void PiecesOnOneHugeSupportAllGetNeighbours()
        {
            // Like a big world piece pulled in as a support: support falls off with distance to its origin.
            var nodes = new List<Node>(); var boxes = new List<Bounds>();
            Add(nodes, boxes, new Vector3(100, -5, 100), new Vector3(200, 10, 200), 1, true);
            for (int x = 0; x < 100; x++)
                for (int z = 0; z < 100; z++)
                    Add(nodes, boxes, new Vector3(x * 2, 0.1f, z * 2), new Vector3(2, 0.2f, 2), 0, false);
            Assert.AreEqual(110, Run("huge support", nodes, boxes));
        }
    }
}

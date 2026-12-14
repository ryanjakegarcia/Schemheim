using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlanBuild.Client
{
    // Estimates Valheim's structural support for a planned building before it exists, by running the
    // game's support rule (WearNTear.UpdateSupport) over the blueprint's own pieces instead of colliders:
    // pieces touching terrain hold full support, and support falls off with distance to each neighbour,
    // faster sideways than downward. Built pieces near the blueprint count with the support the game
    // reports (ProjectionProgress.AddWorldSupports); rocks and other objects that are not buildings count as nothing.
    internal static class SupportEstimate
    {
        public readonly struct Strength
        {
            public float Max { get; }
            public float Min { get; }
            public float HorizontalLoss { get; }
            public float VerticalLoss { get; }
            public Strength(float max, float min, float horizontalLoss, float verticalLoss)
            { Max = max; Min = min; HorizontalLoss = horizontalLoss; VerticalLoss = verticalLoss; }
        }

        // WearNTear.GetMaterialProperties, indexed by WearNTear.MaterialType.
        public static Strength For(int materialType)
        {
            switch (materialType)
            {
                case 0: return new Strength(100, 10, 0.2f, 0.125f);           // Wood
                case 1: return new Strength(1000, 100, 1f, 0.125f);           // Stone
                case 2: return new Strength(1500, 20, 1f / 13, 1f / 13);      // Iron
                case 3: return new Strength(140, 10, 1f / 6, 0.1f);           // HardWood
                case 4: return new Strength(1500, 100, 0.5f, 0.125f);         // Marble
                case 5: return new Strength(2000, 100, 1f / 3, 0.1f);         // Ashstone
                case 6: return new Strength(5000, 100, 0.25f, 1f / 15);       // Ancient
                case 7: return new Strength(1000, 100, 1f / 3, 0.125f);       // Ice
                case 8: return new Strength(200, 10, 0.2f, 1f / 13);          // Timberwood
                default: return new Strength(0, 0, 0, 0);
            }
        }

        public sealed class Node
        {
            public Vector3 Com { get; }
            public Vector3 Position { get; }
            public Strength Strength { get; }
            public bool Grounded { get; }
            // False for pieces that never pass support on, like WearNTear.m_supports = false.
            public bool Supports { get; }
            // Support the game already reports for a piece that is built, used as is.
            public float? Known { get; }
            public bool Fixed => Grounded || Known.HasValue;
            public Node(Vector3 com, Vector3 position, Strength strength, bool grounded, bool supports = true, float? known = null)
            { Com = com; Position = position; Strength = strength; Grounded = grounded; Supports = supports; Known = known; }
        }

        public const int MaxPasses = 200;

        // Support per node; a piece holds when its support is at least its material's minimum.
        public static float[] Solve(IReadOnlyList<Node> nodes, IReadOnlyList<IReadOnlyList<int>> neighbours)
        {
            var support = new float[nodes.Count];
            for (int i = 0; i < nodes.Count; i++) support[i] = nodes[i].Grounded ? nodes[i].Strength.Max : nodes[i].Known ?? 0;
            var points = new List<(Vector3 point, float value)>();
            // Support mostly flows upward, so visiting low pieces first settles most buildings in a few passes.
            var order = new int[nodes.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) => nodes[a].Com.y.CompareTo(nodes[b].Com.y));
            // Re-evaluate only pieces whose neighbours changed, so settled parts of a big build cost nothing.
            var queue = new Queue<int>();
            var queued = new bool[nodes.Count];
            foreach (int i in order)
                if (!nodes[i].Fixed) { queue.Enqueue(i); queued[i] = true; }
            long budget = (long)MaxPasses * nodes.Count;
            while (queue.Count > 0 && budget-- > 0)
            {
                int i = queue.Dequeue();
                queued[i] = false;
                float next = Evaluate(i, nodes, neighbours[i], support, points);
                if (Math.Abs(next - support[i]) <= 1e-4f) continue;
                support[i] = next;
                if (!nodes[i].Supports) continue;
                foreach (int j in neighbours[i])
                    if (!queued[j] && !nodes[j].Fixed) { queue.Enqueue(j); queued[j] = true; }
            }
            return support;
        }

        public static bool Holds(Node node, float support) => node.Grounded || support >= node.Strength.Min;

        private static float Evaluate(int index, IReadOnlyList<Node> nodes, IReadOnlyList<int> around, float[] support,
            List<(Vector3 point, float value)> points)
        {
            var node = nodes[index];
            var material = node.Strength;
            float best = 0;
            points.Clear();
            foreach (int j in around)
            {
                var other = nodes[j];
                if (j == index || !other.Supports) continue;
                float held = support[j];
                if (held <= 0) continue;
                float distance = Vector3.Distance(node.Com, other.Com) + 0.1f;
                float toOrigin = Vector3.Distance(node.Com, other.Position) + 0.1f;
                if (toOrigin < distance) distance = toOrigin;
                best = Math.Max(best, held - material.HorizontalLoss * distance * held);
                // The game uses the closest point of the neighbour's collider; its centre of mass stands in here.
                var point = other.Com;
                if (point.y >= node.Com.y + 0.05f) continue;
                var direction = (point - node.Com).normalized;
                if (direction.y < 0)
                {
                    float t = (float)(Math.Acos(1 - Math.Abs(direction.y)) / (Math.PI / 2));
                    float loss = Mathf.Lerp(material.HorizontalLoss, material.VerticalLoss, t);
                    best = Math.Max(best, held - loss * distance * held);
                }
                points.Add((point, held - material.VerticalLoss * distance * held));
            }
            // Two supports on opposite sides (at least 100° apart seen from above) carry their average.
            for (int a = 0; a < points.Count - 1; a++)
            {
                var first = points[a].point - node.Com;
                first.y = 0;
                for (int b = a + 1; b < points.Count; b++)
                {
                    float average = (points[a].value + points[b].value) * 0.5f;
                    if (average <= best) continue;
                    var second = points[b].point - node.Com;
                    second.y = 0;
                    if (Vector3.Angle(first, second) >= 100f) best = average;
                }
            }
            return Math.Min(best, material.Max);
        }

        // Pairs of pieces whose world boxes overlap after growing each by margin, found through a coarse grid.
        public static List<int>[] Neighbours(IReadOnlyList<Bounds> boxes, float margin = 0.1f, float cell = 2f)
        {
            var result = new List<int>[boxes.Count];
            var grid = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < boxes.Count; i++)
            {
                result[i] = new List<int>();
                foreach (var key in Cells(boxes[i], margin, cell))
                {
                    if (!grid.TryGetValue(key, out var bucket)) grid[key] = bucket = new List<int>();
                    bucket.Add(i);
                }
            }
            var seen = new HashSet<long>();
            foreach (var bucket in grid.Values)
                for (int a = 0; a < bucket.Count; a++)
                    for (int b = a + 1; b < bucket.Count; b++)
                    {
                        int i = Math.Min(bucket[a], bucket[b]), j = Math.Max(bucket[a], bucket[b]);
                        if (!seen.Add((long)i * boxes.Count + j)) continue;
                        if (!Touch(boxes[i], boxes[j], margin)) continue;
                        result[i].Add(j);
                        result[j].Add(i);
                    }
            return result;
        }

        private static bool Touch(Bounds a, Bounds b, float margin) =>
            a.min.x - margin <= b.max.x && b.min.x - margin <= a.max.x &&
            a.min.y - margin <= b.max.y && b.min.y - margin <= a.max.y &&
            a.min.z - margin <= b.max.z && b.min.z - margin <= a.max.z;

        private static IEnumerable<Vector3Int> Cells(Bounds box, float margin, float cell)
        {
            Vector3Int Floor(Vector3 v) => new Vector3Int((int)Math.Floor(v.x / cell), (int)Math.Floor(v.y / cell), (int)Math.Floor(v.z / cell));
            var low = Floor(box.min - Vector3.one * margin);
            var high = Floor(box.max + Vector3.one * margin);
            for (int x = low.x; x <= high.x; x++)
                for (int y = low.y; y <= high.y; y++)
                    for (int z = low.z; z <= high.z; z++)
                        yield return new Vector3Int(x, y, z);
        }
    }
}

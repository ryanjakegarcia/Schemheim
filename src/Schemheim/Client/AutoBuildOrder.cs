using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PlanBuild.Client
{
    // The order Automatic mode tries pieces in. Lower layers come first, and within a layer the
    // pieces deepest inside the footprint come before the ones on its edge. Hammer assistance only
    // reaches a piece along a ray that stops at the first real collider, so a wall built early
    // hides the floor behind it: an in-game run stalled at 65 of 217 pieces that way, with the
    // remaining floors and poles all reporting "No reachable surface".
    internal static class AutoBuildOrder
    {
        // positions are the pieces' blueprint-local origins; layerOf maps an origin height to its layer.
        public static int[] Compute(IReadOnlyList<Vector3> positions, Func<float, int> layerOf)
        {
            int count = positions.Count;
            if (count == 0) return Array.Empty<int>();
            float minX = positions.Min(p => p.x), maxX = positions.Max(p => p.x);
            float minZ = positions.Min(p => p.z), maxZ = positions.Max(p => p.z);
            // How far inside the footprint's outline a piece stands, in metres, so a piece 1 m from
            // a long wall and one 1 m from an end wall are equally close to being closed off.
            float Depth(Vector3 p) => Mathf.Min(Mathf.Min(p.x - minX, maxX - p.x), Mathf.Min(p.z - minZ, maxZ - p.z));
            return Enumerable.Range(0, count)
                .OrderBy(i => layerOf(positions[i].y))
                .ThenByDescending(i => Mathf.Round(Depth(positions[i]) * 10))
                .ThenBy(i => i)
                .ToArray();
        }
    }
}

// Where the capture character walks and where the crafting stations go, worked out from the
// blueprint's own footprint. Kept free of game calls so tests/Schemheim.Tests can dry-run it
// offline against the showcase blueprints (CaptureLayoutTests).
//
// Hammer assistance only reaches a piece it can see from the player's eye, so a walk that only
// circles the outside leaves everything behind the walls unbuilt once they are up: run r10 of the
// Longhouse stopped at 191/217 with its indoor floors, chests and campfire all "No reachable
// surface". The walk below circles outside, and when nothing has been built for a while it
// switches to a loop inside the walls, then back, until neither loop gets anything more built.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SchemheimCapture
{
    // A rectangle in the blueprint's own frame (x across, z along, metres), from its piece origins.
    public readonly struct Footprint
    {
        public readonly float MinX, MaxX, MinZ, MaxZ;
        public Footprint(float minX, float maxX, float minZ, float maxZ) { MinX = minX; MaxX = maxX; MinZ = minZ; MaxZ = maxZ; }
        public static Footprint Of(IEnumerable<Vector3> origins)
        {
            var list = origins.ToList();
            return new Footprint(list.Min(p => p.x), list.Max(p => p.x), list.Min(p => p.z), list.Max(p => p.z));
        }
        public Vector3 Centre => new Vector3((MinX + MaxX) / 2, 0, (MinZ + MaxZ) / 2);
        public float HalfX => (MaxX - MinX) / 2;
        public float HalfZ => (MaxZ - MinZ) / 2;
        public bool Contains(Vector3 p) => p.x > MinX && p.x < MaxX && p.z > MinZ && p.z < MaxZ;
    }

    public enum Station { Workbench, Stonecutter }

    public static class CaptureLayout
    {
        // Outside loop: this far past the footprint at the side midpoints.
        public const float OuterMargin = 3f;
        // Inside loop: this far in from the outer piece origins (the walls).
        public const float InnerInset = 1.3f;
        // Stations stand this far past the walls, outside the outer loop, so the walk never runs into them.
        public const float StationMargin = OuterMargin + 2.5f;
        // Valheim's workbench and stonecutter both allow building within 20 m.
        public const float StationRange = 20f;
        // Radians per second of game time around either loop.
        public const float LoopSpeed = 0.12f;

        // A point on the outside loop, an ellipse through the side midpoints OuterMargin out.
        public static Vector3 Outer(Footprint f, float angle) =>
            f.Centre + new Vector3(Mathf.Cos(angle) * (f.HalfX + OuterMargin), 0, Mathf.Sin(angle) * (f.HalfZ + OuterMargin));

        // A point on the inside loop, an ellipse InnerInset in from the walls; a footprint too narrow
        // for one gives a short line, or the centre.
        public static Vector3 Inner(Footprint f, float angle) =>
            f.Centre + new Vector3(Mathf.Cos(angle) * Mathf.Max(0, f.HalfX - InnerInset), 0, Mathf.Sin(angle) * Mathf.Max(0, f.HalfZ - InnerInset));

        // Where the character waits during the opening shots: outside the -z side.
        public static Vector3 Stand(Footprint f) => Outer(f, -Mathf.PI / 2);

        // A workbench outside each side, and a stonecutter beside the -z one. Each faces the building.
        public static IReadOnlyList<(Station kind, Vector3 at)> Stations(Footprint f)
        {
            var c = f.Centre;
            var benches = new[]
            {
                c + new Vector3(0, 0, -(f.HalfZ + StationMargin)),
                c + new Vector3(0, 0, f.HalfZ + StationMargin),
                c + new Vector3(-(f.HalfX + StationMargin), 0, 0),
                c + new Vector3(f.HalfX + StationMargin, 0, 0),
            };
            var list = benches.Select(b => (Station.Workbench, b)).ToList();
            list.Add((Station.Stonecutter, benches[0] + new Vector3(3, 0, 0)));
            return list;
        }
    }

    // Which loop to walk, from how the build is going. Switch loops after StallSeconds with nothing
    // built; finished when two loops in a row ended with nothing built.
    public sealed class WalkPlan
    {
        public const float StallSeconds = 90f;
        private int built = -1;
        private float lastProgress, loopStart;
        private bool loopProgressed;
        private int idleLoops;
        public bool Inside { get; private set; }
        public bool Finished => idleLoops >= 2;
        public int Switches { get; private set; }

        public void Start(float now) { lastProgress = loopStart = now; }

        public void Update(float now, int builtNow)
        {
            if (builtNow > built) { if (built >= 0) loopProgressed = true; built = builtNow; lastProgress = now; }
            if (Finished || now - lastProgress < StallSeconds) return;
            idleLoops = loopProgressed ? 0 : idleLoops + 1;
            loopProgressed = false;
            Inside = !Inside;
            Switches++;
            lastProgress = loopStart = now;
        }

        // Where to stand now, in the blueprint frame.
        public Vector3 At(Footprint f, float now)
        {
            float a = -Mathf.PI / 2 + (now - loopStart) * CaptureLayout.LoopSpeed;
            return Inside ? CaptureLayout.Inner(f, a) : CaptureLayout.Outer(f, a);
        }
    }
}

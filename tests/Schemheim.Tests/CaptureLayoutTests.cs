using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;
using SchemheimCapture;
using UnityEngine;

namespace PlanBuildTest
{
    // An offline dry run of the in-game capture helper (tools/capture/director) against the showcase
    // blueprints, so a recapture is not spent finding out the walk or the stations are wrong.
    //
    // Hammer assistance builds a piece only when a ray from the player's eye reaches a surface it
    // rests on. The worst case for that is every wall already up, so these checks build the whole
    // blueprint first and then ask, for each piece, whether some point on the walk still sees it.
    // Pieces that rest on a floor or the ground were only ever built in game from close by, so for
    // them the walk must pass within GroundReach.
    [TestClass]
    public class CaptureLayoutTests
    {
        private const float Reach = 30f;       // the director's m_maxPlaceDistance
        private const float GroundReach = 8f;  // floors, chests and the campfire: from close by only
        private const float EyeHeight = 1.6f;

        // Vertical pieces that block sight: half width, and bottom and top relative to their origin.
        private static readonly Dictionary<string, (float half, float bottom, float top)> Walls =
            new Dictionary<string, (float, float, float)>
            {
                { "woodwall", (1f, -1f, 1f) }, { "wood_door", (1f, -1f, 1f) }, { "wood_wall_half", (1f, -0.5f, 0.5f) },
                { "wood_wall_roof", (1f, 0f, 1f) }, { "wood_wall_roof_45", (1f, 0f, 2f) },
            };

        // Horizontal pieces that block sight, and their top surface relative to their origin.
        private static readonly Dictionary<string, float> Floors = new Dictionary<string, float>
            { { "wood_floor", 0f }, { "stone_floor_2x2", 0.5f } };

        private static readonly string[] OnTheGround = { "wood_floor", "stone_floor_2x2", "piece_chest_wood", "fire_pit", "piece_workbench", "sign" };

        [DataTestMethod]
        [DataRow("showcase/Longhouse.blueprint")]
        [DataRow("showcase/Watchtower.blueprint")]
        [DataRow("showcase/Storehouse.blueprint")]
        public void WithEveryWallUpTheWalkStillSeesEveryPiece(string path)
        {
            var pieces = Load(path);
            var unseen = Unseen(pieces, Walk(pieces, inside: true));
            Assert.AreEqual(0, unseen.Count, string.Join("\n", unseen));
        }

        // Run r10 walked only the outside loop and left the Longhouse's indoor pieces unbuilt.
        [TestMethod]
        public void TheOutsideLoopAloneMissesTheLonghouseInterior()
        {
            var pieces = Load("showcase/Longhouse.blueprint");
            var unseen = Unseen(pieces, Walk(pieces, inside: false));
            Assert.IsTrue(unseen.Count(line => line.StartsWith("wood_floor ")) >= 20, string.Join("\n", unseen));
            Assert.IsTrue(unseen.Any(line => line.StartsWith("fire_pit ")), string.Join("\n", unseen));
            Assert.AreEqual(2, unseen.Count(line => line.StartsWith("piece_chest_wood ")), string.Join("\n", unseen));
        }

        [DataTestMethod]
        [DataRow("showcase/Longhouse.blueprint")]
        [DataRow("showcase/Watchtower.blueprint")]
        [DataRow("showcase/Storehouse.blueprint")]
        public void StationsCoverEveryPieceAndStayOffTheWalk(string path)
        {
            var pieces = Load(path);
            var footprint = Footprint.Of(pieces.Select(p => p.GetPosition()));
            var stations = CaptureLayout.Stations(footprint);
            var problems = new List<string>();
            foreach (var piece in pieces)
            {
                var p = piece.GetPosition();
                if (!stations.Any(s => s.kind == Station.Workbench && Flat(s.at - p) < CaptureLayout.StationRange))
                    problems.Add($"{piece.name} at {p} is out of every workbench's range");
                if (piece.name.StartsWith("stone_") && !stations.Any(s => s.kind == Station.Stonecutter && Flat(s.at - p) < CaptureLayout.StationRange))
                    problems.Add($"{piece.name} at {p} is out of the stonecutter's range");
            }
            for (int degrees = 0; degrees < 360; degrees += 5)
            {
                var at = CaptureLayout.Outer(footprint, degrees * Mathf.Deg2Rad);
                foreach (var s in stations)
                    if (Flat(s.at - at) < 1.5f) problems.Add($"{s.kind} at {s.at} is in the way of the walk at {at}");
            }
            Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
        }

        [DataTestMethod]
        [DataRow("showcase/Longhouse.blueprint")]
        [DataRow("showcase/Watchtower.blueprint")]
        [DataRow("showcase/Storehouse.blueprint")]
        public void TheInsideLoopStaysInsideTheWalls(string path)
        {
            var footprint = Footprint.Of(Load(path).Select(p => p.GetPosition()));
            for (int degrees = 0; degrees < 360; degrees += 5)
            {
                var at = CaptureLayout.Inner(footprint, degrees * Mathf.Deg2Rad);
                Assert.IsTrue(footprint.Contains(at), $"{at} is outside {footprint.MinX}..{footprint.MaxX} x {footprint.MinZ}..{footprint.MaxZ}");
            }
        }

        [TestMethod]
        public void WalkSwitchesLoopsWhenTheBuildStallsAndStopsWhenBothStall()
        {
            var walk = new WalkPlan();
            walk.Start(0);
            float t = 0;
            int built = 0;
            // Building steadily outside: stays outside.
            for (; t < 300; t += 10) walk.Update(t, built++);
            Assert.IsFalse(walk.Inside);
            // Outside stalls: goes inside after StallSeconds.
            float stalled = t;
            for (; t < stalled + WalkPlan.StallSeconds - 1; t += 1) walk.Update(t, built);
            Assert.IsFalse(walk.Inside);
            walk.Update(t += 2, built);
            Assert.IsTrue(walk.Inside);
            Assert.IsFalse(walk.Finished);
            // Inside gets more built, then stalls: back outside, not finished.
            walk.Update(t += 10, ++built);
            for (float until = t + WalkPlan.StallSeconds + 1; t < until; t += 1) walk.Update(t, built);
            Assert.IsFalse(walk.Inside);
            Assert.IsFalse(walk.Finished);
            // Outside then inside both stall with nothing built: finished.
            for (float until = t + 2 * WalkPlan.StallSeconds + 5; t < until; t += 1) walk.Update(t, built);
            Assert.IsTrue(walk.Finished);
            Assert.AreEqual(4, walk.Switches);
        }

        [TestMethod]
        public void BuildingFromTheStartDoesNotCountAsProgress()
        {
            var walk = new WalkPlan();
            walk.Start(0);
            for (float t = 0; t < 3 * WalkPlan.StallSeconds + 5; t += 1) walk.Update(t, 0);
            Assert.IsTrue(walk.Finished, "nothing was ever built, so both loops stalled");
        }

        private static List<Vector3> Walk(List<PieceEntry> pieces, bool inside)
        {
            var footprint = Footprint.Of(pieces.Select(p => p.GetPosition()));
            var points = new List<Vector3>();
            for (int degrees = 0; degrees < 360; degrees += 5)
            {
                points.Add(CaptureLayout.Outer(footprint, degrees * Mathf.Deg2Rad));
                if (inside) points.Add(CaptureLayout.Inner(footprint, degrees * Mathf.Deg2Rad));
            }
            // Stand on the highest floor top under the point, as Director.Grounded does.
            return points.Select(at =>
            {
                float ground = pieces.Where(p => Floors.ContainsKey(p.name) && Under(p, at))
                    .Select(p => p.posY + Floors[p.name]).Where(top => top <= 1.8f).DefaultIfEmpty(0f).Max();
                return new Vector3(at.x, ground + EyeHeight, at.z);
            }).ToList();
        }

        private static List<string> Unseen(List<PieceEntry> pieces, List<Vector3> eyes)
        {
            var unseen = new List<string>();
            foreach (var piece in pieces)
            {
                float range = OnTheGround.Contains(piece.name) ? GroundReach : Reach;
                bool seen = Samples(piece).Any(sample => eyes.Any(eye =>
                    Flat(sample - eye) < range && Vector3.Distance(sample, eye) < Reach && Clear(pieces, piece, eye, sample)));
                if (!seen) unseen.Add($"{piece.name} at ({piece.posX}, {piece.posY}, {piece.posZ})");
            }
            return unseen;
        }

        // Points on a piece the hammer could aim at: its origin (a floor's top) and a step each way.
        private static IEnumerable<Vector3> Samples(PieceEntry piece)
        {
            var o = piece.GetPosition() + new Vector3(0, (Floors.TryGetValue(piece.name, out var top) ? top : 0f) + 0.05f, 0);
            yield return o;
            foreach (var step in new[] { new Vector3(0.7f, 0, 0), new Vector3(-0.7f, 0, 0), new Vector3(0, 0, 0.7f), new Vector3(0, 0, -0.7f) })
                yield return o + step;
        }

        private static bool Clear(List<PieceEntry> pieces, PieceEntry target, Vector3 eye, Vector3 sample)
        {
            var d = sample - eye;
            foreach (var other in pieces)
            {
                if (ReferenceEquals(other, target)) continue;
                var c = other.GetPosition();
                if (Walls.TryGetValue(other.name, out var wall))
                {
                    var u = Rotate(other.GetRotation(), new Vector3(1, 0, 0));
                    var n = new Vector3(-u.z, 0, u.x);
                    float denom = Vector3.Dot(n, d);
                    if (Mathf.Abs(denom) < 1e-6f) continue;
                    float t = Vector3.Dot(n, c - eye) / denom;
                    if (t <= 0.001f || t >= 0.999f) continue;
                    var q = eye + d * t;
                    if (Mathf.Abs(Vector3.Dot(u, q - c)) < wall.half + 0.02f && q.y > c.y + wall.bottom && q.y < c.y + wall.top) return false;
                }
                else if (Floors.TryGetValue(other.name, out var top))
                {
                    float y = c.y + top;
                    if (Mathf.Abs(d.y) < 1e-6f) continue;
                    float t = (y - eye.y) / d.y;
                    if (t <= 0.001f || t >= 0.98f) continue;
                    if (Under(other, eye + d * t)) return false;
                }
            }
            return true;
        }

        // Whether a point lies over a 2 by 2 m floor tile (all showcase floors are axis-aligned).
        private static bool Under(PieceEntry floor, Vector3 at) =>
            Mathf.Abs(at.x - floor.posX) < 0.95f && Mathf.Abs(at.z - floor.posZ) < 0.95f;

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private static List<PieceEntry> Load(string path)
        {
            Assert.IsTrue(BlueprintDocument.TryParse(Path.GetFileNameWithoutExtension(path), File.ReadLines(path), false,
                out var document, out var error), error);
            return document.Pieces.ToList();
        }

        private static Vector3 Rotate(Quaternion q, Vector3 v)
        {
            float x = q.x, y = q.y, z = q.z, w = q.w;
            return new Vector3(
                (1 - 2 * (y * y + z * z)) * v.x + 2 * (x * y - z * w) * v.y + 2 * (x * z + y * w) * v.z,
                2 * (x * y + z * w) * v.x + (1 - 2 * (x * x + z * z)) * v.y + 2 * (y * z - x * w) * v.z,
                2 * (x * z - y * w) * v.x + 2 * (y * z + x * w) * v.y + (1 - 2 * (x * x + y * y)) * v.z);
        }
    }
}

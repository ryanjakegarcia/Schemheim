using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    // The showcase blueprints (tools/showcase/gen.py) are checked against how Valheim's own pieces
    // are made, measured from the game's meshes on 2026-12-16. The first Longhouse filmed in game
    // broke both rules: every roof slab sloped away from the ridge, and walls and posts stood half
    // their height underground.
    [TestClass]
    public class ShowcaseBlueprintTests
    {
        // The direction, at zero rotation, in which each sloped piece rises.
        private static readonly Dictionary<string, Vector3> RisesToward = new Dictionary<string, Vector3>
        {
            { "wood_roof", new Vector3(0, 0, -1) },
            { "wood_roof_45", new Vector3(0, 0, -1) },
            { "wood_wall_roof", new Vector3(1, 0, 0) },
            { "wood_wall_roof_45", new Vector3(1, 0, 0) },
        };

        // Indoor floors. Stone floors are left out: the Watchtower stands on a wider stone plinth.
        private static readonly string[] Floors = { "wood_floor" };
        private static readonly string[] Roofs = { "wood_roof", "wood_roof_45", "wood_roof_top", "wood_roof_top_45" };

        // Pieces whose pivot is at their centre: half their height lies below the position.
        private static readonly Dictionary<string, float> HalfHeight = new Dictionary<string, float>
        {
            { "woodwall", 1f }, { "wood_door", 1f }, { "wood_pole_log_4", 2f }, { "wood_pole2", 1f },
            { "wood_wall_half", 0.5f }, { "stone_floor_2x2", 0.5f },
        };

        [DataTestMethod]
        [DataRow("showcase/Longhouse.blueprint")]
        [DataRow("showcase/Watchtower.blueprint")]
        [DataRow("showcase/Storehouse.blueprint")]
        public void SlopedPiecesRiseTowardTheMiddle(string path)
        {
            var problems = SlopeProblems(Load(path));
            Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
        }

        [DataTestMethod]
        [DataRow("showcase/Longhouse.blueprint")]
        [DataRow("showcase/Watchtower.blueprint")]
        [DataRow("showcase/Storehouse.blueprint")]
        public void NothingStandsBelowTheGround(string path)
        {
            var problems = GroundProblems(Load(path));
            Assert.AreEqual(0, problems.Count, string.Join("\n", problems));
        }

        // Every indoor floor tile has a roof piece above it, overlapping it by at least half a tile.
        [DataTestMethod]
        [DataRow("showcase/Longhouse.blueprint")]
        [DataRow("showcase/Watchtower.blueprint")]
        [DataRow("showcase/Storehouse.blueprint")]
        public void EveryFloorIsUnderTheRoof(string path)
        {
            var pieces = Load(path);
            var roofs = pieces.Where(p => Roofs.Contains(p.name)).ToList();
            var open = pieces.Where(f => Floors.Contains(f.name) && !roofs.Any(r => r.posY > f.posY
                && System.Math.Abs(r.posX - f.posX) <= 1f && System.Math.Abs(r.posZ - f.posZ) <= 1f))
                .Select(f => $"{f.name} at ({f.posX}, {f.posY}, {f.posZ}) has no roof above it").ToList();
            Assert.AreEqual(0, open.Count, string.Join("\n", open));
        }

        [TestMethod]
        public void TheLonghouseAsFilmedFailsBothChecks()
        {
            var filmed = Load("resources/Longhouse-as-filmed.blueprint");
            Assert.IsTrue(SlopeProblems(filmed).Count > 50, "its roof sloped away from the ridge");
            Assert.IsTrue(GroundProblems(filmed).Count > 30, "its walls and posts were sunk");
        }

        private static List<PieceEntry> Load(string path)
        {
            Assert.IsTrue(BlueprintDocument.TryParse(Path.GetFileNameWithoutExtension(path), File.ReadLines(path), false,
                out var document, out var error), error);
            return document.Pieces.ToList();
        }

        private static List<string> SlopeProblems(List<PieceEntry> pieces)
        {
            var positions = pieces.Select(p => p.GetPosition()).ToList();
            var middle = new Vector3((positions.Min(p => p.x) + positions.Max(p => p.x)) / 2, 0,
                (positions.Min(p => p.z) + positions.Max(p => p.z)) / 2);
            var problems = new List<string>();
            foreach (var piece in pieces.Where(p => RisesToward.ContainsKey(p.name)))
            {
                var p = piece.GetPosition();
                var up = Rotate(piece.GetRotation(), RisesToward[piece.name]);
                var inward = new Vector3(middle.x - p.x, 0, middle.z - p.z);
                if (up.x * inward.x + up.z * inward.z <= 0.01f)
                {
                    problems.Add($"{piece.name} at ({p.x}, {p.y}, {p.z}) rises away from the middle");
                }
            }
            return problems;
        }

        private static List<string> GroundProblems(List<PieceEntry> pieces)
        {
            var problems = new List<string>();
            foreach (var piece in pieces)
            {
                float bottom = piece.posY - (HalfHeight.TryGetValue(piece.name, out var half) ? half : 0f);
                if (bottom < -0.05f)
                {
                    problems.Add($"{piece.name} at ({piece.posX}, {piece.posY}, {piece.posZ}) reaches {bottom} m below the ground");
                }
            }
            return problems;
        }

        // q * v, written out so the check does not depend on the engine's operator.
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

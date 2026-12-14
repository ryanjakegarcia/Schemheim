using System;
using System.Collections.Generic;
using PlanBuild.Blueprints;
using UnityEngine;

namespace PlanBuild.Client
{
    // Litematica-style "replace block" for blueprints: converts pieces of one material family to the
    // matching piece of another, keeping position, rotation, scale and additional info.
    internal static class MaterialSwap
    {
        public const string Wood = "wood", Darkwood = "darkwood", IronWood = "woodiron", Stone = "stone", BlackMarble = "blackmarble";

        public static readonly string[] Families = { Wood, Darkwood, IronWood, Stone, BlackMarble };

        // PROPOSED (2026-12-14, not verified in game): vanilla pieces that share a footprint and snap
        // layout across families. Each row is one shape; the columns follow Families, and null means
        // that family has no such piece. Deliberately conservative: pieces whose sizes differ between
        // families (wood_pole is 1 m but darkwood_pole is 2 m, wood walls have no darkwood wall,
        // stone floors, stairs and arches differ from the black marble ones) are left out, so they
        // stay as they are. Check each row in game before adding more.
        private static readonly string[][] Shapes =
        {
            //           wood                      darkwood                      woodiron
            new[] { "wood_beam",                "darkwood_beam",              "woodiron_beam",    null, null },   // 2 m beam
            new[] { "wood_beam_26",             "darkwood_beam_26",           "woodiron_beam_26", null, null },   // 26° beam
            new[] { "wood_beam_45",             "darkwood_beam_45",           "woodiron_beam_45", null, null },   // 45° beam
            new[] { "wood_pole2",               "darkwood_pole",              "woodiron_pole",    null, null },   // 2 m pole
            new[] { "wood_roof",                "darkwood_roof",              null, null, null },               // 26° roof
            new[] { "wood_roof_45",             "darkwood_roof_45",           null, null, null },               // 45° roof
            new[] { "wood_roof_top",            "darkwood_roof_top",          null, null, null },
            new[] { "wood_roof_top_45",         "darkwood_roof_top_45",       null, null, null },
            new[] { "wood_roof_ocorner",        "darkwood_roof_ocorner",      null, null, null },
            new[] { "wood_roof_icorner",        "darkwood_roof_icorner",      null, null, null },
            new[] { "wood_roof_ocorner_45",     "darkwood_roof_ocorner_45",   null, null, null },
            new[] { "wood_roof_icorner_45",     "darkwood_roof_icorner_45",   null, null, null },
            //                                                                  stone              blackmarble
            new[] { null, null, null,                                         "stone_wall_1x1",  "blackmarble_1x1" },
            new[] { null, null, null,                                         "stone_wall_2x1",  "blackmarble_2x1x1" },
        };

        public sealed class Direction
        {
            public string From { get; }
            public string To { get; }
            public string Label => $"{DisplayName(From)} to {DisplayName(To).ToLowerInvariant()}";
            public Direction(string from, string to) { From = from; To = to; }
        }

        // Every from/to pair that shares at least one shape, in table order.
        public static readonly IReadOnlyList<Direction> Directions = BuildDirections();

        public sealed class Result
        {
            public IReadOnlyList<PieceEntry> Pieces { get; }
            public int Swapped { get; }
            public int Unchanged { get; }
            // Pieces with an equivalent that this game does not have (a missing mod or an older version).
            public int Unavailable { get; }
            public Result(IReadOnlyList<PieceEntry> pieces, int swapped, int unchanged, int unavailable)
            { Pieces = pieces; Swapped = swapped; Unchanged = unchanged; Unavailable = unavailable; }
        }

        public static string DisplayName(string family)
        {
            switch (family)
            {
                case Wood: return "Wood";
                case Darkwood: return "Darkwood";
                case IronWood: return "Iron wood";
                case Stone: return "Stone";
                case BlackMarble: return "Black marble";
                default: return family ?? "";
            }
        }

        // The equivalent of a piece in another family, or null when the table has none.
        public static string Equivalent(string piece, string from, string to)
        {
            int source = Array.IndexOf(Families, from), target = Array.IndexOf(Families, to);
            if (piece == null || source < 0 || target < 0 || source == target) return null;
            foreach (var shape in Shapes)
                if (shape[source] != null && string.Equals(shape[source], piece, StringComparison.OrdinalIgnoreCase)) return shape[target];
            return null;
        }

        // known tells whether the game has a prefab; null treats every target as available.
        public static Result Swap(IReadOnlyList<PieceEntry> pieces, string from, string to, Func<string, bool> known)
        {
            var swapped = new List<PieceEntry>(pieces?.Count ?? 0);
            int changed = 0, unchanged = 0, unavailable = 0;
            if (pieces == null) return new Result(swapped, 0, 0, 0);
            foreach (var entry in pieces)
            {
                if (entry == null) continue;
                string target = Equivalent(entry.name, from, to);
                if (target == null) { swapped.Add(entry); unchanged++; continue; }
                if (known != null && !known(target)) { swapped.Add(entry); unavailable++; continue; }
                swapped.Add(Renamed(entry, target));
                changed++;
            }
            return new Result(swapped, changed, unchanged, unavailable);
        }

        private static PieceEntry Renamed(PieceEntry entry, string name) =>
            new PieceEntry(name, entry.category, new Vector3(entry.posX, entry.posY, entry.posZ),
                new Quaternion(entry.rotX, entry.rotY, entry.rotZ, entry.rotW), entry.additionalInfo,
                new Vector3(entry.scaleX, entry.scaleY, entry.scaleZ));

        private static IReadOnlyList<Direction> BuildDirections()
        {
            var found = new List<Direction>();
            for (int from = 0; from < Families.Length; from++)
                for (int to = 0; to < Families.Length; to++)
                {
                    if (from == to) continue;
                    foreach (var shape in Shapes)
                        if (shape[from] != null && shape[to] != null) { found.Add(new Direction(Families[from], Families[to])); break; }
                }
            return found;
        }
    }
}

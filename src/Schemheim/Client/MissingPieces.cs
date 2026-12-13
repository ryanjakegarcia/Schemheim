using System;
using System.Collections.Generic;
using System.Linq;

namespace PlanBuild.Client
{
    // Names the blueprint pieces this game cannot show, so the player knows which piece mods to install.
    internal static class MissingPieces
    {
        public const int ShownNames = 4;

        // "piece_a ×3, piece_b and 2 more", most frequent first, then by name. Empty when nothing is missing.
        public static string Summary(IEnumerable<string> names, int shown = ShownNames)
        {
            var groups = Count(names);
            if (groups.Count == 0) return string.Empty;
            var listed = groups.Take(Math.Max(1, shown)).Select(Describe).ToList();
            int rest = groups.Count - listed.Count;
            return string.Join(", ", listed) + (rest > 0 ? $" and {rest} more" : "");
        }

        public static string Status(IEnumerable<string> names)
        {
            var list = names.ToList();
            if (list.Count == 0) return string.Empty;
            return $"{list.Count} {(list.Count == 1 ? "piece" : "pieces")} unavailable: {Summary(list)}. " +
                "Install their mods; the game log lists all.";
        }

        public static IReadOnlyList<KeyValuePair<string, int>> Count(IEnumerable<string> names) =>
            names.Where(name => !string.IsNullOrWhiteSpace(name))
                .GroupBy(name => name, StringComparer.Ordinal)
                .Select(group => new KeyValuePair<string, int>(group.Key, group.Count()))
                .OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal)
                .ToList();

        public static string Log(string blueprint, IEnumerable<string> names)
        {
            var counts = Count(names);
            if (counts.Count == 0) return string.Empty;
            string line = $"Blueprint '{blueprint}' has pieces this game cannot show: " +
                string.Join(", ", counts.Select(pair => $"{pair.Key} x{pair.Value}"));
            Jotunn.Logger.LogWarning(line);
            return line;
        }

        private static string Describe(KeyValuePair<string, int> pair) => pair.Value > 1 ? $"{pair.Key} ×{pair.Value}" : pair.Key;
    }
}

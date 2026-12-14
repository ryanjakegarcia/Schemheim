using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PlanBuild.Client
{
    // Plain-text material shopping list for a blueprint: totals, then the same totals split by the
    // crafting station each piece needs, so a list can be pasted into chat or a note.
    internal static class ShoppingList
    {
        public const string NoStation = "No station";

        // One unfinished piece: its crafting station token (null for none) and its material costs.
        public sealed class Piece
        {
            public Piece(string station, IReadOnlyList<KeyValuePair<string, int>> costs)
            {
                Station = string.IsNullOrEmpty(station) ? null : station;
                Costs = costs ?? Array.Empty<KeyValuePair<string, int>>();
            }

            public string Station { get; }
            public IReadOnlyList<KeyValuePair<string, int>> Costs { get; }
        }

        private sealed class Group
        {
            public int Pieces;
            public readonly Dictionary<string, long> Totals = new Dictionary<string, long>();

            public void Add(Piece piece)
            {
                Pieces++;
                foreach (var cost in piece.Costs)
                {
                    if (cost.Value <= 0 || string.IsNullOrEmpty(cost.Key)) continue;
                    Totals.TryGetValue(cost.Key, out long amount);
                    Totals[cost.Key] = amount + cost.Value;
                }
            }
        }

        public static string Text(string blueprint, bool shownLayers, IEnumerable<Piece> pieces, Func<string, string> localize)
        {
            localize ??= token => token;
            string Name(string token) => localize(token) ?? token;
            var total = new Group();
            var stations = new Dictionary<string, Group>();
            var none = new Group();
            foreach (var piece in pieces ?? Enumerable.Empty<Piece>())
            {
                if (piece == null) continue;
                total.Add(piece);
                if (piece.Station == null) { none.Add(piece); continue; }
                if (!stations.TryGetValue(piece.Station, out var group)) stations.Add(piece.Station, group = new Group());
                group.Add(piece);
            }

            string title = string.IsNullOrWhiteSpace(blueprint) ? "blueprint" : blueprint.Trim();
            var text = new StringBuilder($"Shopping list: {title} ({(shownLayers ? "shown layers" : "whole blueprint")})\n");
            if (total.Pieces == 0) return text.Append("Nothing left to build.\n").ToString();

            Section(text, "Total", total, Name);
            // PROPOSED: stations with the most pieces first (usually the workbench), ties by name.
            foreach (var station in stations
                .Select(pair => new { Name = Name(pair.Key), Group = pair.Value })
                .OrderByDescending(station => station.Group.Pieces)
                .ThenBy(station => station.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(station => station.Name, StringComparer.Ordinal))
                Section(text.Append('\n'), station.Name, station.Group, Name);
            if (none.Pieces > 0) Section(text.Append('\n'), NoStation, none, Name);
            return text.ToString();
        }

        private static void Section(StringBuilder text, string heading, Group group, Func<string, string> name)
        {
            text.Append(heading).Append(" (").Append(Count(group.Pieces)).Append(group.Pieces == 1 ? " piece)\n" : " pieces)\n");
            var lines = group.Totals
                .Select(pair => new { Name = name(pair.Key), Amount = pair.Value })
                .OrderByDescending(line => line.Amount)
                .ThenBy(line => line.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(line => line.Name, StringComparer.Ordinal)
                .ToList();
            if (lines.Count == 0) text.Append("  no materials\n");
            foreach (var line in lines) text.Append("  ").Append(Count(line.Amount)).Append(" x ").Append(line.Name).Append('\n');
        }

        private static string Count(long value) => value.ToString(CultureInfo.InvariantCulture);
    }
}

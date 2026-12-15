using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PlanBuild.Client
{
    // Plain-text material shopping list for a blueprint: totals, then the same totals split by the
    // crafting station each piece needs, then by build layer, so a list can be pasted into chat or a
    // note and a player can gather for the floor they build next.
    internal static class ShoppingList
    {
        public const string NoStation = "No station";

        public const string ByLayer = "By layer";

        // One unfinished piece: its crafting station token (null for none), its material costs and
        // its 1-based layer number as the Build tab counts it (BlueprintLayers.OrdinalOf; 0 for none).
        public sealed class Piece
        {
            public Piece(string station, IReadOnlyList<KeyValuePair<string, int>> costs, int layer = 0)
            {
                Station = string.IsNullOrEmpty(station) ? null : station;
                Costs = costs ?? Array.Empty<KeyValuePair<string, int>>();
                Layer = Math.Max(0, layer);
            }

            public string Station { get; }
            public IReadOnlyList<KeyValuePair<string, int>> Costs { get; }
            public int Layer { get; }
        }

        // The material totals of one layer that still has unfinished pieces.
        public sealed class LayerTotals
        {
            public LayerTotals(int layer, string range, int pieces, IReadOnlyList<KeyValuePair<string, long>> materials)
            {
                Layer = layer;
                Range = range;
                Pieces = pieces;
                Materials = materials;
            }

            public int Layer { get; }
            public string Range { get; }
            public int Pieces { get; }
            // Display names and amounts, most first, ties by name.
            public IReadOnlyList<KeyValuePair<string, long>> Materials { get; }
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

        // Layers bottom to top. Pieces without a layer number are left out; layers with no pieces are
        // never listed. rangeOf names a layer's height range (BlueprintLayers.RangeOf) and may be null.
        public static IReadOnlyList<LayerTotals> Layers(IEnumerable<Piece> pieces, Func<int, string> rangeOf, Func<string, string> localize)
        {
            Func<string, string> name = Localizer(localize);
            var layers = new SortedDictionary<int, Group>();
            foreach (var piece in pieces ?? Enumerable.Empty<Piece>())
            {
                if (piece == null || piece.Layer <= 0) continue;
                if (!layers.TryGetValue(piece.Layer, out var group)) layers.Add(piece.Layer, group = new Group());
                group.Add(piece);
            }
            return layers.Select(pair => new LayerTotals(pair.Key, rangeOf?.Invoke(pair.Key), pair.Value.Pieces, Lines(pair.Value, name)))
                .ToList();
        }

        // Without layer numbers, or when every piece is on one layer, the list has no layer part.
        public static string Text(string blueprint, bool shownLayers, IEnumerable<Piece> pieces, Func<string, string> localize,
            Func<int, string> rangeOf = null)
        {
            var name = Localizer(localize);
            pieces = (pieces ?? Enumerable.Empty<Piece>()).ToList();
            var total = new Group();
            var stations = new Dictionary<string, Group>();
            var none = new Group();
            foreach (var piece in pieces)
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

            Section(text, "Total", total, name);
            // PROPOSED: stations with the most pieces first (usually the workbench), ties by name.
            foreach (var station in stations
                .Select(pair => new { Name = name(pair.Key), Group = pair.Value })
                .OrderByDescending(station => station.Group.Pieces)
                .ThenBy(station => station.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(station => station.Name, StringComparer.Ordinal))
                Section(text.Append('\n'), station.Name, station.Group, name);
            if (none.Pieces > 0) Section(text.Append('\n'), NoStation, none, name);

            // PROPOSED: a "By layer" part after the stations, bottom to top, so a player can gather for
            // the floor they build next. Numbers and ranges match the Build tab's layers.
            var layers = Layers(pieces, rangeOf, localize);
            if (layers.Count > 1)
            {
                text.Append('\n').Append(ByLayer).Append('\n');
                foreach (var layer in layers)
                {
                    text.Append("Layer ").Append(Count(layer.Layer)).Append(" (");
                    if (!string.IsNullOrEmpty(layer.Range)) text.Append(layer.Range).Append(", ");
                    text.Append(Pieces(layer.Pieces)).Append(")\n");
                    Materials(text, layer.Materials);
                }
            }
            return text.ToString();
        }

        private static Func<string, string> Localizer(Func<string, string> localize) =>
            localize == null ? (Func<string, string>)(token => token) : token => localize(token) ?? token;

        private static void Section(StringBuilder text, string heading, Group group, Func<string, string> name)
        {
            text.Append(heading).Append(" (").Append(Pieces(group.Pieces)).Append(")\n");
            Materials(text, Lines(group, name));
        }

        private static IReadOnlyList<KeyValuePair<string, long>> Lines(Group group, Func<string, string> name) => group.Totals
            .Select(pair => new KeyValuePair<string, long>(name(pair.Key), pair.Value))
            .OrderByDescending(line => line.Value)
            .ThenBy(line => line.Key, StringComparer.OrdinalIgnoreCase)
            .ThenBy(line => line.Key, StringComparer.Ordinal)
            .ToList();

        private static void Materials(StringBuilder text, IReadOnlyList<KeyValuePair<string, long>> lines)
        {
            if (lines.Count == 0) text.Append("  no materials\n");
            foreach (var line in lines) text.Append("  ").Append(Count(line.Value)).Append(" x ").Append(line.Key).Append('\n');
        }

        private static string Pieces(int count) => Count(count) + (count == 1 ? " piece" : " pieces");

        private static string Count(long value) => value.ToString(CultureInfo.InvariantCulture);
    }
}

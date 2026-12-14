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

        // One line for the status bar. With total, says how many of the blueprint's pieces that is.
        public static string Status(IEnumerable<string> names, int total = 0)
        {
            var list = names.ToList();
            if (list.Count == 0) return string.Empty;
            string count = total > list.Count ? $"{list.Count} of {total} pieces" : $"{list.Count} {(list.Count == 1 ? "piece" : "pieces")}";
            return $"{count} unavailable: {Summary(list)}. Install their mods; the game log lists all.";
        }

        // The error when not one piece of a blueprint can be shown.
        public static string NoneShown(IEnumerable<string> names) =>
            "No pieces in this blueprint can be displayed. Missing: " + Summary(names) + ". Install the mods that add them.";

        // The blueprint's piece names that known rejects, in file order, for a check before anything is built
        // (known is, for example, a lookup in the game's prefab list).
        public static IReadOnlyList<string> Unknown(IEnumerable<string> pieceNames, Func<string, bool> known)
        {
            if (pieceNames == null) throw new ArgumentNullException(nameof(pieceNames));
            if (known == null) throw new ArgumentNullException(nameof(known));
            return pieceNames.Where(name => !string.IsNullOrWhiteSpace(name) && !known(name)).ToList();
        }

        // Unknown names with counts, most frequent first, and the line to show: empty when every piece is known,
        // the NoneShown error when none is, otherwise the Status warning.
        public static PieceCheck Check(IEnumerable<string> pieceNames, Func<string, bool> known)
        {
            var names = (pieceNames ?? throw new ArgumentNullException(nameof(pieceNames)))
                .Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
            var unknown = Unknown(names, known);
            string message = unknown.Count == 0 ? string.Empty
                : unknown.Count == names.Count ? NoneShown(unknown) : Status(unknown, names.Count);
            return new PieceCheck(Count(unknown), unknown.Count, names.Count, message);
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

    // The result of MissingPieces.Check.
    internal sealed class PieceCheck
    {
        public IReadOnlyList<KeyValuePair<string, int>> Unknown { get; }
        public int UnknownPieces { get; }
        public int TotalPieces { get; }
        public string Message { get; }
        public bool AllKnown => UnknownPieces == 0;
        public bool NoneKnown => TotalPieces > 0 && UnknownPieces == TotalPieces;

        public PieceCheck(IReadOnlyList<KeyValuePair<string, int>> unknown, int unknownPieces, int totalPieces, string message)
        {
            Unknown = unknown;
            UnknownPieces = unknownPieces;
            TotalPieces = totalPieces;
            Message = message;
        }
    }
}

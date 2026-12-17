using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PlanBuild.Client
{
    // Blueprint list filter: every word typed must appear somewhere in the name or in one of the tags,
    // in any order, ignoring case. A "tag:wood" word matches only tags that start with "wood"
    // (so it finds "wood" while typing but never "darkwood").
    // Words that need the blueprint read (its details) match nothing until it has been read:
    //   piece:stone   some piece type's name contains "stone" (stone_wall_2x1, stone_floor_2x2)
    //   pieces>100    more than 100 pieces; pieces<50 fewer than 50 (also >=, <=, =)
    //   by:ragnar     the #Creator starts with "ragnar"
    // A leading "-" turns any word around: "-tag:large" hides large blueprints, "-dock" hides names with "dock".
    // PROPOSED: this syntax, and that a word still being typed ("piece:", "pieces>", "-") narrows nothing.
    internal static class BlueprintFilter
    {
        public const string TagPrefix = "tag:";
        public const string PiecePrefix = "piece:";
        public const string PiecesPrefix = "pieces";
        public const string CreatorPrefix = "by:";

        private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;

        public static string[] Words(string query) =>
            (query ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

        public static bool Matches(string name, string query) => Matches(name, null, null, query);

        public static bool Matches(string name, IEnumerable<string> tags, string query) => Matches(name, tags, null, query);

        // details is null while the blueprint has not been read (and for parked placements).
        public static bool Matches(string name, IEnumerable<string> tags, BlueprintDetails details, string query)
        {
            var tagList = tags?.Where(tag => !string.IsNullOrEmpty(tag)).ToList() ?? new List<string>();
            foreach (string typed in Words(query))
            {
                bool negate = typed.Length > 1 && typed[0] == '-';
                string word = negate ? typed.Substring(1) : typed;
                bool? hit = Word(name ?? string.Empty, tagList, details, word);
                if (hit == null) continue;
                if (hit.Value == negate) return false;
            }
            return true;
        }

        // Whether one word matches; null for a word that narrows nothing (unfinished, or "-" alone).
        private static bool? Word(string name, List<string> tags, BlueprintDetails details, string word)
        {
            if (word == "-") return null;
            if (TryRest(word, TagPrefix, out string wanted))
            {
                // A bare "tag:" while typing narrows nothing.
                if (wanted.Length == 0) return null;
                return tags.Any(tag => Compare.IsPrefix(tag, wanted, CompareOptions.IgnoreCase));
            }
            if (TryRest(word, PiecePrefix, out wanted))
            {
                if (wanted.Length == 0) return null;
                return details != null && details.PieceTypes.Any(type => Contains(type.Key, wanted));
            }
            if (TryRest(word, CreatorPrefix, out wanted))
            {
                if (wanted.Length == 0) return null;
                return details != null && Compare.IsPrefix(details.Creator, wanted, CompareOptions.IgnoreCase);
            }
            if (TryCount(word, out bool complete, out Func<int, bool> test))
            {
                if (!complete) return null;
                return details != null && test(details.Pieces);
            }
            return Contains(name, word) || tags.Any(tag => Contains(tag, word));
        }

        private static bool Contains(string text, string word) => Compare.IndexOf(text ?? string.Empty, word, CompareOptions.IgnoreCase) >= 0;

        private static bool TryRest(string word, string prefix, out string rest)
        {
            bool ok = word.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            rest = ok ? word.Substring(prefix.Length) : null;
            return ok;
        }

        // "pieces" followed by >, <, >=, <= or = and a whole number. complete is false while the number is still
        // missing ("pieces>"); a word that is not a count at all ("piecesofeight") returns false and is a plain word.
        private static bool TryCount(string word, out bool complete, out Func<int, bool> test)
        {
            complete = false;
            test = null;
            if (!TryRest(word, PiecesPrefix, out string rest) || rest.Length == 0) return false;
            string op = rest.StartsWith(">=") || rest.StartsWith("<=") ? rest.Substring(0, 2)
                : rest[0] == '>' || rest[0] == '<' || rest[0] == '=' || rest[0] == ':' ? rest.Substring(0, 1) : null;
            if (op == null) return false;
            string number = rest.Substring(op.Length);
            if (number.Length == 0) return true;
            if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int limit)) return false;
            complete = true;
            switch (op)
            {
                case ">": test = count => count > limit; break;
                case "<": test = count => count < limit; break;
                case ">=": test = count => count >= limit; break;
                case "<=": test = count => count <= limit; break;
                default: test = count => count == limit; break;
            }
            return true;
        }

        public static IEnumerable<T> Apply<T>(IEnumerable<T> items, Func<T, string> name, string query) =>
            Apply(items, name, null, query);

        public static IEnumerable<T> Apply<T>(IEnumerable<T> items, Func<T, string> name, Func<T, IEnumerable<string>> tags, string query) =>
            Apply(items, name, tags, null, query);

        public static IEnumerable<T> Apply<T>(IEnumerable<T> items, Func<T, string> name, Func<T, IEnumerable<string>> tags,
            Func<T, BlueprintDetails> details, string query) =>
            Words(query).Length == 0 ? items : items.Where(item => Matches(name(item), tags?.Invoke(item), details?.Invoke(item), query));
    }
}

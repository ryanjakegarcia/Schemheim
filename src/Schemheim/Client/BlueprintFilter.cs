using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PlanBuild.Client
{
    // Blueprint list filter: every word typed must appear somewhere in the name or in one of the tags,
    // in any order, ignoring case. A "tag:wood" word matches only tags that start with "wood"
    // (so it finds "wood" while typing but never "darkwood").
    internal static class BlueprintFilter
    {
        public const string TagPrefix = "tag:";

        public static string[] Words(string query) =>
            (query ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

        public static bool Matches(string name, string query) => Matches(name, null, query);

        public static bool Matches(string name, IEnumerable<string> tags, string query)
        {
            var compare = CultureInfo.InvariantCulture.CompareInfo;
            var tagList = tags?.Where(tag => !string.IsNullOrEmpty(tag)).ToList() ?? new List<string>();
            foreach (string word in Words(query))
            {
                if (word.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    string wanted = word.Substring(TagPrefix.Length);
                    // A bare "tag:" while typing narrows nothing.
                    if (wanted.Length == 0) continue;
                    if (!tagList.Any(tag => compare.IsPrefix(tag, wanted, CompareOptions.IgnoreCase))) return false;
                    continue;
                }
                if (compare.IndexOf(name ?? string.Empty, word, CompareOptions.IgnoreCase) >= 0) continue;
                if (!tagList.Any(tag => compare.IndexOf(tag, word, CompareOptions.IgnoreCase) >= 0)) return false;
            }
            return true;
        }

        public static IEnumerable<T> Apply<T>(IEnumerable<T> items, Func<T, string> name, string query) =>
            Apply(items, name, null, query);

        public static IEnumerable<T> Apply<T>(IEnumerable<T> items, Func<T, string> name, Func<T, IEnumerable<string>> tags, string query) =>
            Words(query).Length == 0 ? items : items.Where(item => Matches(name(item), tags?.Invoke(item), query));
    }
}

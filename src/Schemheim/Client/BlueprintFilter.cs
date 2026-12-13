using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PlanBuild.Client
{
    // Blueprint list filter: every word typed must appear somewhere in the name, in any order, ignoring case.
    internal static class BlueprintFilter
    {
        public static string[] Words(string query) =>
            (query ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

        public static bool Matches(string name, string query)
        {
            var compare = CultureInfo.InvariantCulture.CompareInfo;
            return Words(query).All(word => compare.IndexOf(name ?? string.Empty, word, CompareOptions.IgnoreCase) >= 0);
        }

        public static IEnumerable<T> Apply<T>(IEnumerable<T> items, Func<T, string> name, string query) =>
            Words(query).Length == 0 ? items : items.Where(item => Matches(name(item), query));
    }
}

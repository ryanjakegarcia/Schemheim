using System;
using System.Collections.Generic;
using System.Linq;

namespace PlanBuild.Client
{
    // Favourite blueprints: the user tag "favourite" in the tag sidecar (BlueprintUserTags), so they need
    // no file of their own and the search token "tag:favourite" finds them.
    internal static class BlueprintFavourites
    {
        public const string Tag = "favourite";
        public const string FilterToken = BlueprintFilter.TagPrefix + Tag;

        public static bool IsFavourite(IEnumerable<string> userTags) =>
            userTags != null && userTags.Any(tag => string.Equals(tag, Tag, StringComparison.Ordinal));

        // The user tags with the favourite added or removed. It is added first so the cap on tags per
        // blueprint drops one of the player's own tags from the end instead of the favourite.
        public static IReadOnlyList<string> Toggled(IEnumerable<string> userTags)
        {
            var tags = (userTags ?? Enumerable.Empty<string>()).Where(tag => !string.IsNullOrEmpty(tag)).ToList();
            if (IsFavourite(tags)) return tags.Where(tag => !string.Equals(tag, Tag, StringComparison.Ordinal)).ToList();
            tags.Insert(0, Tag);
            return tags;
        }

        // Favourites first, each group in its existing order.
        public static IEnumerable<T> SortFirst<T>(IEnumerable<T> items, Func<T, bool> isFavourite)
        {
            var list = (items ?? Enumerable.Empty<T>()).ToList();
            return list.Where(isFavourite).Concat(list.Where(item => !isFavourite(item)));
        }

        public static bool Filtering(string query) =>
            BlueprintFilter.Words(query).Any(word => string.Equals(word, FilterToken, StringComparison.OrdinalIgnoreCase));

        // Adds the favourites token to the search, or removes every copy of it, keeping the other words.
        public static string ToggleFilter(string query)
        {
            var words = BlueprintFilter.Words(query);
            if (Filtering(query))
                return string.Join(" ", words.Where(word => !string.Equals(word, FilterToken, StringComparison.OrdinalIgnoreCase)));
            return string.Join(" ", words.Concat(new[] { FilterToken }));
        }
    }
}

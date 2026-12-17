using System;
using System.Collections.Generic;
using System.Linq;

namespace PlanBuild.Client
{
    // How the Blueprints tab orders its rows. One button steps through these; favourites still come first within
    // each order except Recent, which lists the recently loaded blueprints above them, as before.
    // PROPOSED: the button names the order in use ("Most pieces") rather than the next one, and the orders are
    // Usual (folder and name, as listed), Recent first, Most pieces, Largest (footprint area) and Newest file.
    internal enum LibraryOrder { Usual, Recent, MostPieces, Largest, Newest }

    internal static class LibraryOrders
    {
        public static LibraryOrder Next(LibraryOrder order) =>
            (LibraryOrder)(((int)order + 1) % Enum.GetValues(typeof(LibraryOrder)).Length);

        public static string Name(LibraryOrder order)
        {
            switch (order)
            {
                case LibraryOrder.Recent: return "Recent first";
                case LibraryOrder.MostPieces: return "Most pieces";
                case LibraryOrder.Largest: return "Largest";
                case LibraryOrder.Newest: return "Newest file";
                default: return "Usual order";
            }
        }

        // Sorts by the order's key, largest first. Usual and Recent leave the order as it is (Recent is applied
        // after the favourites by RecentBlueprints.SortFirst). Items whose key is not known yet (null: the file
        // has not been read or checked) go last, in their usual order; ties keep their usual order too.
        public static IEnumerable<T> Sort<T>(IEnumerable<T> items, LibraryOrder order, Func<T, BlueprintDetails> details,
            Func<T, long?> fileTicks)
        {
            var list = (items ?? Enumerable.Empty<T>()).ToList();
            Func<T, double?> key;
            switch (order)
            {
                case LibraryOrder.MostPieces:
                    key = item => details?.Invoke(item) is BlueprintDetails d ? d.Pieces : (double?)null;
                    break;
                case LibraryOrder.Largest:
                    key = item => details?.Invoke(item) is BlueprintDetails d ? (double)d.Width * d.Depth : (double?)null;
                    break;
                case LibraryOrder.Newest:
                    key = item => fileTicks?.Invoke(item) is long ticks && ticks >= 0 ? ticks : (double?)null;
                    break;
                default:
                    return list;
            }
            var keyed = list.Select((item, index) => (item, index, key: key(item))).ToList();
            return keyed.Where(entry => entry.key.HasValue)
                .OrderByDescending(entry => entry.key.Value).ThenBy(entry => entry.index)
                .Concat(keyed.Where(entry => !entry.key.HasValue))
                .Select(entry => entry.item);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using PlanBuild.Blueprints;

namespace PlanBuild.Client
{
    // "Save remaining": the pieces of a blueprint that are not built yet, so a half-finished build can be
    // shared or continued elsewhere. Built means a hologram piece the world already satisfies
    // (ProjectedPiece.Completed); wrong pieces, wrong rotations and pieces this game cannot show all count
    // as still to build.
    internal static class RemainingPieces
    {
        public enum Outcome { Partial, AllBuilt, NoneBuilt }

        public sealed class Result
        {
            public IReadOnlyList<PieceEntry> Pieces { get; }
            public int Built { get; }
            public int Total { get; }
            public Outcome Outcome => Pieces.Count == 0 ? Outcome.AllBuilt : Built == 0 ? Outcome.NoneBuilt : Outcome.Partial;
            public Result(IReadOnlyList<PieceEntry> pieces, int built, int total) { Pieces = pieces; Built = built; Total = total; }
        }

        // built holds the document's own entries (the hologram keeps the same instances), so two
        // identical pieces at one spot are told apart and only the built one is left out.
        public static Result Select(IReadOnlyList<PieceEntry> pieces, IEnumerable<PieceEntry> built)
        {
            var done = new HashSet<PieceEntry>(built ?? Enumerable.Empty<PieceEntry>(), Identity.Instance);
            var remaining = new List<PieceEntry>();
            int total = 0, builtCount = 0;
            foreach (var entry in pieces ?? (IReadOnlyList<PieceEntry>)new PieceEntry[0])
            {
                if (entry == null) continue;
                total++;
                if (done.Contains(entry)) builtCount++;
                else remaining.Add(entry);
            }
            return new Result(remaining, builtCount, total);
        }

        // The status line after a save; name is the written file, or null when nothing was written.
        public static string Describe(Result result, string blueprint, string name)
        {
            switch (result.Outcome)
            {
                case Outcome.AllBuilt:
                    return $"Every piece of {blueprint} is built; there is nothing left to save.";
                case Outcome.NoneBuilt:
                    return $"Saved {name}.blueprint: nothing is built yet, so it matches the original ({result.Total} pieces).";
                default:
                    return $"Saved {name}.blueprint: {result.Pieces.Count} of {result.Total} pieces still to build ({result.Built} built left out).";
            }
        }

        private sealed class Identity : IEqualityComparer<PieceEntry>
        {
            public static readonly Identity Instance = new Identity();
            public bool Equals(PieceEntry x, PieceEntry y) => ReferenceEquals(x, y);
            public int GetHashCode(PieceEntry entry) => RuntimeHelpers.GetHashCode(entry);
        }
    }
}

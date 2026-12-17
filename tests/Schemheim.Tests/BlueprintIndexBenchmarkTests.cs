using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;
using UnityEngine;
using State = PlanBuild.Client.BlueprintIndex.State;

namespace PlanBuildTest
{
    // The Blueprints tab's index on synthetic 1,000 and 5,000 blueprint libraries. Only functional facts are
    // asserted (every entry read, counts right); the timings are printed
    // (dotnet test --logger "console;verbosity=detailed" --filter BlueprintIndexBenchmark) to size DEBT.md item 2.
    [TestClass]
    public class BlueprintIndexBenchmarkTests
    {
        private static readonly string[] Folders =
        {
            "Houses", "Houses/Cabins", "Houses/Longhouses", "Towers", "Towers/Watch", "Walls", "Walls/Gates", "Bridges",
            "Docks", "Farms", "Halls", "Halls/Great", "Ships", "Portals", "Workshops", "Roofs", "Stairs", "Decor",
            "Mistlands", "Ashlands",
        };

        private static readonly string[] Kinds = { "cabin", "hall", "tower", "gate", "bridge", "dock", "barn", "shrine", "stair", "roof" };

        // Real piece names, grouped so each blueprint leans on one material like real builds do.
        private static readonly string[][] Palettes =
        {
            new[] { "wood_floor", "wood_floor_1x1", "woodwall", "wood_wall_half", "wood_pole2", "wood_beam", "wood_roof", "wood_stair", "wood_door" },
            new[] { "stone_wall_2x1", "stone_wall_1x1", "stone_wall_4x2", "stone_floor_2x2", "stone_pillar", "stone_arch", "stone_stair" },
            new[] { "darkwood_beam", "darkwood_pole", "darkwood_roof", "darkwood_roof_45", "darkwood_gate", "darkwood_beam4x4" },
            new[] { "woodiron_beam", "woodiron_pole", "iron_grate", "wood_floor", "woodwall" },
            new[] { "blackmarble_floor", "blackmarble_column_1", "blackmarble_2x2x2", "blackmarble_out_1", "blackmarble_stair" },
            new[] { "ashwood_wall_2x1", "ashwood_floor", "ashwood_beam", "piece_grausten_wall_2x1", "piece_grausten_floor_2x2" },
        };

        private static readonly string[] Furniture = { "piece_chest_wood", "bed", "fire_pit", "piece_workbench", "sign", "itemstand" };

        private const int Visible = 12;
        private const double BudgetMs = 3;

        private string directory;

        private sealed class Library
        {
            public string[] Files, Names;
            public readonly Dictionary<string, int> Pieces = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly HashSet<string> Favourites = new HashSet<string>(StringComparer.Ordinal);
            public long Bytes;
            public string Largest;
        }

        [TestInitialize]
        public void Setup()
        {
            directory = Path.Combine(Path.GetTempPath(), "schemheim-index-benchmark-" + Guid.NewGuid());
            Directory.CreateDirectory(directory);
        }

        [TestCleanup] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

        // Most blueprints have 20 to 300 pieces; one in 20 has 2,000 and one in 500 has 10,000 (the parser's cap).
        private static int PieceCount(int i, System.Random random) =>
            i % 500 == 7 ? BlueprintDocument.MaxPieces : i % 20 == 3 ? 2000 : random.Next(20, 301);

        private Library Generate(int count, int seed)
        {
            var random = new System.Random(seed);
            var library = new Library();
            var pieces = new Dictionary<string, int>(StringComparer.Ordinal);
            var tagNames = new List<string>();
            var tagValues = new List<string>();
            foreach (string folder in Folders) Directory.CreateDirectory(Path.Combine(directory, folder));
            for (int i = 0; i < count; i++)
            {
                string folder = Folders[i % Folders.Length];
                string kind = Kinds[random.Next(Kinds.Length)];
                string relative = $"{folder}/{kind}_{i:00000}";
                string path = Path.Combine(directory, folder, $"{kind}_{i:00000}.blueprint");
                int n = PieceCount(i, random);
                WriteBlueprint(path, kind, n, random, i % 3 == 0 ? 4 : 0);
                pieces[relative] = n;
                // One in ten is a favourite; one in five has tags of the player's own.
                if (i % 10 == 0 || i % 5 == 1)
                {
                    tagNames.Add(relative);
                    tagValues.Add(i % 10 == 0 ? "favourite keep" : "wip todo");
                }
                if (i % 10 == 0) library.Favourites.Add(relative);
            }
            var file = new BlueprintUserTags.TagFile { Version = 1, Names = tagNames.ToArray(), Tags = tagValues.ToArray() };
            File.WriteAllText(BlueprintUserTags.PathIn(directory), SimpleJson.SimpleJson.SerializeObject(file));

            // The list exactly as the planner builds it.
            Assert.IsTrue(BlueprintLibrary.TryList(directory, out library.Files, out var error), error);
            library.Names = library.Files.Select(path => BlueprintLibrary.DisplayName(directory, path)).ToArray();
            Assert.AreEqual(count, library.Files.Length);
            for (int i = 0; i < library.Files.Length; i++) library.Pieces[library.Files[i]] = pieces[library.Names[i]];
            library.Bytes = library.Files.Sum(path => new FileInfo(path).Length);
            library.Largest = library.Files.OrderByDescending(path => new FileInfo(path).Length).First();
            return library;
        }

        private static void WriteBlueprint(string path, string kind, int pieces, System.Random random, int snapPoints)
        {
            var palette = Palettes[random.Next(Palettes.Length)];
            var text = new StringBuilder(pieces * 64);
            text.Append("#Name:").Append(kind).Append('\n');
            if (random.Next(2) == 0) text.Append("#Creator:Ragnhild\n#Description:\"A ").Append(kind).Append(" for the Meadows.\"\n#Category:Building\n");
            if (snapPoints > 0)
            {
                text.Append("#SnapPoints\n");
                for (int s = 0; s < snapPoints; s++) text.Append(s % 2 * 4).Append(";0;").Append(s / 2 * 4).Append('\n');
            }
            text.Append("#Pieces\n");
            // A rough square footprint two metres a cell, stacked in levels of three metres.
            int side = Math.Max(1, (int)Math.Sqrt(pieces / 3.0));
            for (int p = 0; p < pieces; p++)
            {
                string name = random.Next(12) == 0 ? Furniture[random.Next(Furniture.Length)] : palette[random.Next(palette.Length)];
                int cell = p % (side * side), level = p / (side * side);
                float x = cell % side * 2f, y = level * 3f, z = cell / side * 2f;
                float turn = random.Next(4) * 0.7071068f;
                text.Append(name).Append(";Building;")
                    .Append(Number(x)).Append(';').Append(Number(y)).Append(';').Append(Number(z))
                    .Append(";0;").Append(Number(turn)).Append(";0;").Append(Number(1 - turn * 0.29f)).Append(";\"\";1;1;1\n");
            }
            File.WriteAllText(path, text.ToString());
        }

        private static string Number(float value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        private static double Percentile(List<double> values, double fraction)
        {
            if (values.Count == 0) return 0;
            var sorted = values.OrderBy(value => value).ToList();
            return sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(fraction * sorted.Count) - 1)];
        }

        // Every piece in the palettes is known except one furniture piece, so some rows show an unavailable badge.
        private static Func<string, bool> Known() => name => name != "itemstand";

        private void CheckAllReady(BlueprintIndex index, Library library)
        {
            foreach (string path in library.Files)
            {
                var entry = index.Get(path);
                Assert.AreEqual(State.Ready, entry.State, path);
                Assert.AreEqual(library.Pieces[path], entry.Pieces, path);
                Assert.AreEqual(library.Pieces[path], entry.Details.Pieces, path);
                Assert.IsNotNull(entry.Thumbnail, path);
                Assert.IsTrue(entry.Details.Checked, path);
            }
        }

        // Work() as the planner calls it each frame, timed per call, until the index is complete. With pace, the
        // loop sleeps 1 ms between calls (a frame is about 16 ms in game), so the worker runs alongside.
        private static (int calls, double total, double max, double p95, int over) Drain(BlueprintIndex index, Library library, int limit, bool pace = false)
        {
            var visible = library.Files.Take(Visible).ToList();
            var costs = new List<double>();
            var whole = Stopwatch.StartNew();
            var call = new Stopwatch();
            while (!index.Complete && costs.Count < limit)
            {
                call.Restart();
                index.Work(visible);
                costs.Add(Ms(call.ElapsedTicks));
                if (pace && !index.Complete) Thread.Sleep(1);
            }
            Assert.IsTrue(index.Complete, "indexing did not finish");
            return (costs.Count, Ms(whole.ElapsedTicks), costs.Max(), Percentile(costs, 0.95), costs.Count(cost => cost > BudgetMs));
        }

        private void Measure(int count, int seed)
        {
            var watch = Stopwatch.StartNew();
            var library = Generate(count, seed);
            System.Console.WriteLine($"[{count}] generated {library.Files.Length} files, {library.Pieces.Values.Sum():N0} pieces, " +
                $"{library.Bytes / (1024.0 * 1024):0.0} MB in {watch.ElapsedMilliseconds} ms");

            // 1. Synchronous worker: every parse runs inside Work() on this thread.
            long before = GC.GetTotalMemory(true);
            var synchronous = new BlueprintIndex(Known, job => job());
            watch.Restart();
            synchronous.Sync(directory, library.Files, library.Names);
            var sync = Drain(synchronous, library, 1_000_000);
            long after = GC.GetTotalMemory(true);
            CheckAllReady(synchronous, library);
            System.Console.WriteLine($"[{count}] synchronous worker: full index {sync.total:0} ms in {sync.calls} Work calls");
            System.Console.WriteLine($"[{count}] memory held by the index: {(after - before) / (1024.0 * 1024):0.0} MB, " +
                $"{(after - before) / (double)count / 1024:0.0} KB per entry (thumbnail alone {BlueprintThumbnail.DefaultSize * BlueprintThumbnail.DefaultSize} bytes)");
            GC.KeepAlive(synchronous);
            synchronous.Dispose();

            // 2. Real background worker: the main thread only stats files and applies results.
            using (var index = new BlueprintIndex(Known))
            {
                index.Sync(directory, library.Files, library.Names);
                var real = Drain(index, library, 1_000_000, pace: true);
                CheckAllReady(index, library);
                System.Console.WriteLine($"[{count}] background worker: complete in {real.total:0} ms, {real.calls} Work calls, " +
                    $"main thread per call max {real.max:0.00} ms, p95 {real.p95:0.000} ms, {real.over} calls over the {BudgetMs} ms budget");

                // 3. Refresh of an unchanged library: the planner lists the folder again and hands over new arrays.
                var revisions = library.Files.ToDictionary(path => path, path => index.Get(path).Revision, StringComparer.Ordinal);
                watch.Restart();
                index.Sync(directory, library.Files, library.Names);
                double same = Ms(watch.ElapsedTicks);
                string[] files = (string[])library.Files.Clone(), names = (string[])library.Names.Clone();
                watch.Restart();
                index.Sync(directory, files, names);
                double fresh = Ms(watch.ElapsedTicks);
                var restat = Drain(index, library, 1_000_000);
                foreach (string path in library.Files) Assert.AreEqual(revisions[path], index.Get(path).Revision, "an unchanged file was read again");
                System.Console.WriteLine($"[{count}] unchanged refresh: Sync same array {same:0.000} ms, new arrays {fresh:0.00} ms; " +
                    $"re-stat pass {restat.total:0} ms over {restat.calls} Work calls, max {restat.max:0.00} ms");

                // 4. Filter and sort the whole list as RefreshLibrary does every 0.5 s, signature string included.
                foreach (string query in new[] { "", "cabin", "stone tower", "tag:stone", "tag:favourite", "hall tag:large" })
                {
                    List<int> shown = null;
                    var costs = new List<double>();
                    for (int run = 0; run < 10; run++)
                    {
                        watch.Restart();
                        bool Favourite(int i) => BlueprintFavourites.IsFavourite(index.UserTags(names[i]));
                        shown = BlueprintFavourites.SortFirst(BlueprintFilter.Apply(Enumerable.Range(0, files.Length), i => names[i],
                            i => index.Tags(files[i]), query), Favourite).ToList();
                        string signature = string.Join("\n", shown.Select(i => files[i] + (Favourite(i) ? "*" : "")));
                        costs.Add(Ms(watch.ElapsedTicks));
                        // One line per row shown, as RefreshLibrary builds it.
                        Assert.AreEqual(Math.Max(0, shown.Count - 1), signature.Count(c => c == '\n'));
                    }
                    int favourites = shown.Count(i => library.Favourites.Contains(names[i]));
                    // Favourites come first.
                    Assert.IsTrue(shown.Take(favourites).All(i => library.Favourites.Contains(names[i])), query);
                    if (query.Length == 0) Assert.AreEqual(count, shown.Count);
                    if (query == BlueprintFavourites.FilterToken) Assert.AreEqual(library.Favourites.Count, shown.Count);
                    System.Console.WriteLine($"[{count}] filter+sort+signature \"{query}\": {shown.Count} shown, " +
                        $"mean {costs.Average():0.00} ms, max {costs.Max():0.00} ms");
                }
            }
        }

        [TestMethod, TestCategory("Benchmark")]
        public void IndexesAThousandBlueprints() => Measure(1000, 1);

        [TestMethod, TestCategory("Benchmark")]
        public void IndexesFiveThousandBlueprints() => Measure(BlueprintIndex.MaxIndexed, 5);

        [TestMethod]
        public void LargestFileParsesAndDrawsItsThumbnail()
        {
            string path = Path.Combine(directory, "Halls", "hall_huge.blueprint");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            WriteBlueprint(path, "hall", BlueprintDocument.MaxPieces, new System.Random(3), 4);
            // Warm up the parsers once so the timing below is not JIT.
            Assert.IsTrue(BlueprintLibrary.TryLoad(path, out _, out _));
            var watch = Stopwatch.StartNew();
            Assert.IsTrue(BlueprintLibrary.TryLoad(path, out var document, out var error), error);
            double parse = Ms(watch.ElapsedTicks);
            watch.Restart();
            var tags = BlueprintTags.Derive(document, "Halls/hall_huge");
            var details = BlueprintDetails.From(document, Known());
            double derive = Ms(watch.ElapsedTicks);
            watch.Restart();
            var positions = new List<Vector3>(document.Pieces.Count);
            foreach (var piece in document.Pieces) positions.Add(piece.GetPosition());
            var thumbnail = BlueprintThumbnail.From(positions);
            double draw = Ms(watch.ElapsedTicks);
            Assert.AreEqual(BlueprintDocument.MaxPieces, document.Pieces.Count);
            Assert.AreEqual(BlueprintDocument.MaxPieces, details.Pieces);
            Assert.IsTrue(thumbnail.Occupied > 0);
            CollectionAssert.Contains(tags.ToList(), BlueprintTags.Large);
            System.Console.WriteLine($"largest file: {new FileInfo(path).Length / 1024.0:0} KB, {document.Pieces.Count} pieces: " +
                $"parse {parse:0.0} ms, tags+details {derive:0.0} ms, thumbnail {draw:0.0} ms (all on the worker)");
        }
    }
}

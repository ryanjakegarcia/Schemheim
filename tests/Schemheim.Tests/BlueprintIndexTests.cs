using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;
using State = PlanBuild.Client.BlueprintIndex.State;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintIndexTests
    {
        private const string Floor = "wood_floor;Building;0;0;0;0;0;0;1;\"\";1;1;1";
        private const string Wall = "stone_wall_1x1;Building;4;0;2;0;0;0;1;\"\";1;1;1";
        private const string Mystery = "mystery_piece;Building;2;1;0;0;0;0;1;\"\";1;1;1";
        private string directory;
        private int parses;
        private readonly List<Action> deferred = new List<Action>();
        private Func<string, bool> known;

        [TestInitialize]
        public void Setup()
        {
            directory = Path.Combine(Path.GetTempPath(), "schemheim-index-test-" + Guid.NewGuid());
            Directory.CreateDirectory(directory);
        }

        [TestCleanup] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

        private string Write(string relative, params string[] lines)
        {
            string path = Path.Combine(directory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path, lines);
            return path;
        }

        // Runs each parse at once on the calling thread, counting them.
        private BlueprintIndex Synchronous() => new BlueprintIndex(() => known, job => { parses++; job(); });

        // Holds each parse until the test runs it.
        private BlueprintIndex Deferred() => new BlueprintIndex(() => known, job => { parses++; deferred.Add(job); });

        private static string[] Names(string[] files, string root) =>
            files.Select(file => Path.ChangeExtension(Path.GetRelativePath(root, file), null).Replace('\\', '/')).ToArray();

        private void Sync(BlueprintIndex index, params string[] files) => index.Sync(directory, files, Names(files, directory));

        private static void Drain(BlueprintIndex index, IEnumerable<string> visible = null)
        {
            for (int i = 0; i < 100000 && !index.Complete; i++) index.Work(visible);
            Assert.IsTrue(index.Complete, "indexing did not finish");
        }

        [TestMethod]
        public void ARenamedFileGetsItsFolderTagsAgain()
        {
            string a = Write("vikings/cabin.blueprint", Floor, Wall);
            var index = Synchronous();
            index.Sync(directory, new[] { a }, new[] { "old/vikings/cabin" });
            Drain(index);
            CollectionAssert.Contains(index.Get(a).AutoTags.ToList(), "old");
            index.Sync(directory, new[] { a }, new[] { "vikings/cabin" });
            Drain(index);
            var tags = index.Get(a).AutoTags.ToList();
            CollectionAssert.DoesNotContain(tags, "old");
            CollectionAssert.Contains(tags, "vikings");
            Assert.AreEqual(State.Ready, index.Get(a).State);
        }

        [TestMethod]
        public void SyncThenWorkReadsFilesAndBecomesReady()
        {
            string a = Write("houses/cabin.blueprint", Floor, Wall);
            string b = Write("tower.blueprint", Floor);
            var index = Synchronous();
            Sync(index, a, b);
            Assert.AreEqual(State.Pending, index.Get(a).State);
            Assert.IsFalse(index.Complete);
            Drain(index);
            var entry = index.Get(a);
            Assert.AreEqual(State.Ready, entry.State);
            Assert.AreEqual(2, entry.Pieces);
            Assert.IsNotNull(entry.Thumbnail);
            Assert.AreEqual(2, entry.Details.Pieces);
            Assert.AreEqual(new FileInfo(a).Length, entry.Length);
            CollectionAssert.Contains(entry.AutoTags.ToList(), "houses");
            Assert.AreEqual(State.Ready, index.Get(b).State);
            Assert.AreEqual(2, parses);
            Assert.IsNull(index.Get(Path.Combine(directory, "other.blueprint")));
        }

        [TestMethod]
        public void VisibleRowsAreReadFirst()
        {
            var files = Enumerable.Range(0, 40).Select(i => Write($"b{i:00}.blueprint", Floor)).ToArray();
            var index = Deferred();
            Sync(index, files);
            index.Work(new[] { files[39] });
            Assert.IsTrue(parses >= 1);
            deferred[0]();
            index.Work(null);
            Assert.AreEqual(State.Ready, index.Get(files[39]).State);
        }

        [TestMethod]
        public void ResyncSkipsUnchangedFilesAndRereadsChangedOnes()
        {
            // Different contents, so neither is tagged a duplicate of the other (that would redraw a when b changes).
            string a = Write("a.blueprint", Wall);
            string b = Write("b.blueprint", Floor);
            var index = Synchronous();
            Sync(index, a, b);
            Drain(index);
            Assert.AreEqual(2, parses);
            int revisionA = index.Get(a).Revision, revisionB = index.Get(b).Revision;

            // The planner hands over a new array on every refresh, even when nothing changed.
            Sync(index, a, b);
            Drain(index);
            Assert.AreEqual(2, parses);
            Assert.AreEqual(revisionA, index.Get(a).Revision);

            var time = File.GetLastWriteTimeUtc(b);
            File.WriteAllLines(b, new[] { Floor, Wall, Wall.Replace(";4;", ";8;") });
            File.SetLastWriteTimeUtc(b, time.AddSeconds(5));
            Sync(index, a, b);
            Drain(index);
            Assert.AreEqual(3, parses);
            Assert.AreEqual(revisionA, index.Get(a).Revision);
            Assert.AreNotEqual(revisionB, index.Get(b).Revision);
            Assert.AreEqual(3, index.Get(b).Pieces);
        }

        [TestMethod]
        public void SameArrayIsNotSyncedAgain()
        {
            string a = Write("a.blueprint", Floor);
            var index = Synchronous();
            var files = new[] { a };
            Sync(index, files);
            Drain(index);
            int tagsRevision = index.UserTagsRevision;
            index.Sync(directory, files, new[] { "a" });
            Assert.AreEqual(tagsRevision, index.UserTagsRevision);
        }

        [TestMethod]
        public void FilesPastTheCapAreSkippedUntilTheListShrinks()
        {
            string real = Write("last.blueprint", Floor);
            // Paths that do not exist are cheap filler: they only fail their stat.
            var files = Enumerable.Range(0, BlueprintIndex.MaxIndexed).Select(i => Path.Combine(directory, $"missing{i}.blueprint"))
                .Append(real).ToArray();
            var index = Synchronous();
            Sync(index, files);
            Assert.AreEqual(State.Skipped, index.Get(real).State);
            Drain(index);
            Assert.AreEqual(State.Skipped, index.Get(real).State);
            Assert.AreEqual(State.Failed, index.Get(files[0]).State);
            Assert.AreEqual(0, parses);

            Sync(index, files.Skip(1).ToArray());
            Drain(index);
            Assert.AreEqual(State.Ready, index.Get(real).State);
            Assert.AreEqual(1, parses);
        }

        [TestMethod]
        public void UnreadableAndTooLargeFilesKeepFolderTagsOnly()
        {
            string bad = Write("ruins/bad.blueprint", "this is not a blueprint");
            string large = Path.Combine(directory, "castles", "huge.blueprint");
            Directory.CreateDirectory(Path.GetDirectoryName(large));
            using (var stream = new FileStream(large, FileMode.Create)) stream.SetLength(BlueprintIndex.MaxThumbnailBytes + 1);
            var index = Synchronous();
            Sync(index, bad, large);
            Drain(index);

            var failed = index.Get(bad);
            Assert.AreEqual(State.Failed, failed.State);
            Assert.IsNull(failed.Thumbnail);
            Assert.IsNull(failed.Details);
            CollectionAssert.AreEqual(new[] { "ruins" }, failed.AutoTags.ToArray());

            var tooLarge = index.Get(large);
            Assert.AreEqual(State.TooLarge, tooLarge.State);
            Assert.IsNull(tooLarge.Thumbnail);
            CollectionAssert.AreEqual(new[] { "castles" }, tooLarge.AutoTags.ToArray());
            // Too large is decided from the size alone, without a parse.
            Assert.AreEqual(1, parses);
        }

        [TestMethod]
        public void ADeletedFileBecomesFailedAndDropsItsTags()
        {
            string a = Write("a.blueprint", Floor, Wall);
            var index = Synchronous();
            Sync(index, a);
            Drain(index);
            Assert.AreEqual(State.Ready, index.Get(a).State);
            Assert.IsTrue(index.Get(a).AutoTags.Count > 0);

            File.Delete(a);
            Sync(index, a);
            Drain(index);
            var entry = index.Get(a);
            Assert.AreEqual(State.Failed, entry.State);
            Assert.IsNull(entry.Details);
            Assert.AreEqual(0, entry.Pieces);
            Assert.AreEqual(0, entry.AutoTags.Count);
        }

        [TestMethod]
        public void UnavailablePiecesAreCountedOnceTheGamePieceListAppears()
        {
            string a = Write("a.blueprint", Floor, Mystery);
            var index = Synchronous();
            Sync(index, a);
            Drain(index);
            var entry = index.Get(a);
            Assert.IsFalse(entry.Details.Checked);
            index.Work(null);
            Assert.IsFalse(entry.Details.Checked);
            int revision = entry.Revision;

            known = name => name == "wood_floor";
            index.Work(null);
            Assert.IsTrue(entry.Details.Checked);
            Assert.AreEqual(1, entry.Details.UnavailablePieces);
            Assert.AreEqual(revision + 1, entry.Revision);
        }

        [TestMethod]
        public void TheGamePieceListIsUsedAtOnceWhenItExists()
        {
            string a = Write("a.blueprint", Floor, Mystery);
            known = name => name == "wood_floor";
            var index = Synchronous();
            Sync(index, a);
            Drain(index);
            Assert.IsTrue(index.Get(a).Details.Checked);
            Assert.AreEqual("1 unavailable", index.Get(a).Details.Badge);
        }

        [TestMethod]
        public void UserTagsFlowThroughTags()
        {
            string a = Write("houses/cabin.blueprint", Floor);
            var index = Synchronous();
            Assert.IsFalse(index.TrySetUserTags("houses/cabin", "cosy", out _));
            Sync(index, a);
            Drain(index);
            int revision = index.UserTagsRevision;
            Assert.IsTrue(index.TrySetUserTags("houses/cabin", "Cosy  favourite", out var error), error);
            Assert.AreEqual(revision + 1, index.UserTagsRevision);
            CollectionAssert.AreEqual(new[] { "cosy", "favourite" }, index.UserTags("houses/cabin").ToArray());
            var tags = index.Tags(a);
            CollectionAssert.Contains(tags.ToList(), "houses");
            CollectionAssert.Contains(tags.ToList(), "cosy");
            CollectionAssert.Contains(tags.ToList(), "favourite");
            Assert.AreEqual(0, index.Tags(Path.Combine(directory, "none.blueprint")).Count);

            // A fresh index reads them back from the tag file.
            var reread = Synchronous();
            Sync(reread, a);
            Assert.AreEqual(string.Empty, reread.UserTagsError);
            CollectionAssert.Contains(reread.Tags(a).ToList(), "favourite");
        }

        [TestMethod]
        public void AResultForAChangedFileIsDroppedAsStale()
        {
            string a = Write("a.blueprint", Floor);
            var index = Deferred();
            Sync(index, a);
            index.Work(null);
            Assert.AreEqual(1, deferred.Count);
            // Unchanged re-syncs keep the first parse, so the change below is what makes it stale.
            Sync(index, a);
            index.Work(null);
            Assert.AreEqual(1, deferred.Count);

            var time = File.GetLastWriteTimeUtc(a);
            File.WriteAllLines(a, new[] { Floor, Wall });
            File.SetLastWriteTimeUtc(a, time.AddSeconds(5));
            Sync(index, a);
            index.Work(null);
            Assert.AreEqual(2, deferred.Count);

            // The first parse finishes after the file changed: its result belongs to the old generation.
            deferred[0]();
            int revision = index.Get(a).Revision;
            index.Work(null);
            Assert.AreEqual(State.Pending, index.Get(a).State);
            Assert.AreEqual(revision, index.Get(a).Revision);
            Assert.IsFalse(index.Complete);

            deferred[1]();
            index.Work(null);
            Assert.AreEqual(State.Ready, index.Get(a).State);
            Assert.AreEqual(2, index.Get(a).Pieces);
            Assert.AreEqual(new FileInfo(a).Length, index.Get(a).Length);
            Assert.IsTrue(index.Complete);
        }

        [TestMethod]
        public void AResyncOfAnUnchangedFileKeepsTheParseUnderWay()
        {
            string a = Write("a.blueprint", Floor);
            var index = Deferred();
            // The planner refreshes every 0.5 s with a new array; a parse slower than that must still finish.
            for (int i = 0; i < 5; i++)
            {
                Sync(index, a);
                index.Work(null);
            }
            Assert.AreEqual(1, deferred.Count);
            Assert.AreEqual(1, parses);
            Assert.IsFalse(index.Complete);
            deferred[0]();
            index.Work(null);
            Assert.AreEqual(State.Ready, index.Get(a).State);
            Assert.AreEqual(1, index.Get(a).Pieces);
            Assert.IsTrue(index.Complete);
        }

        [TestMethod]
        public void AResultForARemovedEntryIsDropped()
        {
            string a = Write("a.blueprint", Floor);
            var index = Deferred();
            Sync(index, a);
            index.Work(null);
            var old = index.Get(a);
            Sync(index);
            Assert.IsNull(index.Get(a));
            Sync(index, a);
            Assert.AreSame(index.Get(a), index.Get(a));
            Assert.AreNotSame(old, index.Get(a));
            deferred[0]();
            index.Work(null);
            Assert.AreEqual(State.Pending, old.State);
            // The new entry was sent again and is read by its own parse.
            Assert.AreEqual(2, deferred.Count);
            deferred[1]();
            index.Work(null);
            Assert.AreEqual(State.Ready, index.Get(a).State);
        }

        [TestMethod]
        public void AFailingRunnerMarksTheFileFailed()
        {
            string a = Write("a.blueprint", Floor);
            var index = new BlueprintIndex(() => null, _ => throw new InvalidOperationException("no worker"));
            Sync(index, a);
            Drain(index);
            Assert.AreEqual(State.Failed, index.Get(a).State);
        }

        [TestMethod]
        public void DisposeIgnoresPendingWork()
        {
            string a = Write("a.blueprint", Floor);
            var index = Deferred();
            Sync(index, a);
            index.Work(null);
            index.Dispose();
            deferred[0]();
            index.Work(null);
            Assert.AreEqual(State.Pending, index.Get(a).State);
        }

        [TestMethod]
        public void TheBackgroundWorkerReadsTheLibrary()
        {
            var files = Enumerable.Range(0, 30).Select(i => Write($"b{i:00}.blueprint", Floor, Wall)).ToArray();
            using (var index = new BlueprintIndex(() => null))
            {
                Sync(index, files);
                var clock = Stopwatch.StartNew();
                while (!index.Complete && clock.Elapsed < TimeSpan.FromSeconds(20))
                {
                    index.Work(null);
                    Thread.Sleep(1);
                }
                Assert.IsTrue(index.Complete);
                Assert.IsTrue(files.All(file => index.Get(file).State == State.Ready));
            }
        }

        [TestMethod]
        public void TheSerialWorkerRunsJobsInOrderAndSurvivesAThrow()
        {
            var worker = new BlueprintIndex.SerialWorker();
            var seen = new List<int>();
            using (var done = new ManualResetEventSlim())
            {
                worker.Run(() => seen.Add(1));
                worker.Run(() => throw new InvalidOperationException("boom"));
                worker.Run(() => seen.Add(2));
                worker.Run(done.Set);
                Assert.IsTrue(done.Wait(TimeSpan.FromSeconds(10)));
            }
            CollectionAssert.AreEqual(new[] { 1, 2 }, seen);
        }
    }
}

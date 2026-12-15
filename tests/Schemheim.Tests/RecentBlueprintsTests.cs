using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class RecentBlueprintsTests
    {
        private static readonly DateTime Start = new DateTime(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);
        private string directory;

        [TestInitialize] public void Setup() { directory = Path.Combine(Path.GetTempPath(), "schemheim-recent-test-" + Guid.NewGuid()); Directory.CreateDirectory(directory); }
        [TestCleanup] public void Cleanup() => Directory.Delete(directory, true);

        private string FilePath => RecentBlueprints.PathIn(directory);

        private static string[] Names(System.Collections.Generic.IEnumerable<RecentBlueprints.Entry> entries) => entries.Select(entry => entry.Name).ToArray();

        [TestMethod]
        public void TouchAddsAtTheFront()
        {
            var list = RecentBlueprints.Touched(null, "Halls/Longhouse", Start);
            list = RecentBlueprints.Touched(list, "Tower", Start.AddMinutes(1));
            CollectionAssert.AreEqual(new[] { "Tower", "Halls/Longhouse" }, Names(list));
            Assert.AreEqual(Start, list[1].LoadedUtc);
        }

        [TestMethod]
        public void TouchMovesAnExistingNameToTheFrontOnce()
        {
            var list = RecentBlueprints.Touched(null, "A", Start);
            list = RecentBlueprints.Touched(list, "B", Start.AddMinutes(1));
            list = RecentBlueprints.Touched(list, "C", Start.AddMinutes(2));
            list = RecentBlueprints.Touched(list, "A", Start.AddMinutes(3));
            CollectionAssert.AreEqual(new[] { "A", "C", "B" }, Names(list));
            Assert.AreEqual(Start.AddMinutes(3), list[0].LoadedUtc);
        }

        [TestMethod]
        public void NamesAreCaseSensitiveLikeTheLibrary()
        {
            var list = RecentBlueprints.Touched(RecentBlueprints.Touched(null, "hall", Start), "Hall", Start.AddMinutes(1));
            CollectionAssert.AreEqual(new[] { "Hall", "hall" }, Names(list));
        }

        [TestMethod]
        public void TheListIsCappedDroppingTheOldest()
        {
            var list = RecentBlueprints.Touched(null, "b0", Start);
            for (int i = 1; i < RecentBlueprints.Cap + 5; i++) list = RecentBlueprints.Touched(list, "b" + i, Start.AddMinutes(i));
            Assert.AreEqual(RecentBlueprints.Cap, list.Count);
            Assert.AreEqual("b" + (RecentBlueprints.Cap + 4), list[0].Name);
            Assert.AreEqual("b5", list[list.Count - 1].Name);
        }

        [TestMethod]
        public void OrderedSortsNewestFirstAndKeepsTheNewestCopy()
        {
            var list = RecentBlueprints.Ordered(new[]
            {
                new RecentBlueprints.Entry("Old", Start),
                new RecentBlueprints.Entry("New", Start.AddHours(2)),
                new RecentBlueprints.Entry("Old", Start.AddHours(1)),
                new RecentBlueprints.Entry("", Start.AddHours(3)),
            });
            CollectionAssert.AreEqual(new[] { "New", "Old" }, Names(list));
            Assert.AreEqual(Start.AddHours(1), list[1].LoadedUtc);
        }

        [TestMethod]
        public void PresentLeavesOutNamesNotInTheLibraryWithoutReordering()
        {
            var list = RecentBlueprints.Touched(RecentBlueprints.Touched(RecentBlueprints.Touched(null, "A", Start), "Gone", Start.AddMinutes(1)), "B", Start.AddMinutes(2));
            var shown = RecentBlueprints.Present(list, new[] { "A", "B", "C" });
            CollectionAssert.AreEqual(new[] { "B", "A" }, Names(shown));
            Assert.AreEqual(3, list.Count, "The stored list keeps the missing name.");
        }

        [TestMethod]
        public void PruneOnDisplayNeverRewritesTheFile()
        {
            var store = RecentBlueprints.Load(directory);
            Assert.IsTrue(store.TryRecord("Gone", Start, out _));
            Assert.IsTrue(store.TryRecord("Kept", Start.AddMinutes(1), out _));
            RecentBlueprints.Present(store.Entries, new[] { "Kept" });
            CollectionAssert.AreEqual(new[] { "Kept", "Gone" }, Names(RecentBlueprints.Load(directory).Entries));
        }

        [TestMethod]
        public void SortFirstPutsRecentItemsFirstNewestFirst()
        {
            var recent = RecentBlueprints.Touched(RecentBlueprints.Touched(null, "c", Start), "a", Start.AddMinutes(1));
            var sorted = RecentBlueprints.SortFirst(new[] { "a", "b", "c", "d" }, name => name, recent).ToArray();
            CollectionAssert.AreEqual(new[] { "a", "c", "b", "d" }, sorted);
            CollectionAssert.AreEqual(new[] { "b", "d" }, RecentBlueprints.SortFirst(new[] { "b", "d" }, name => name, recent).ToArray());
        }

        [TestMethod]
        public void LoadedAtFindsTheTime()
        {
            var recent = RecentBlueprints.Touched(null, "a", Start);
            Assert.AreEqual(Start, RecentBlueprints.LoadedAt(recent, "a"));
            Assert.IsNull(RecentBlueprints.LoadedAt(recent, "b"));
        }

        [TestMethod]
        public void AMissingFileIsAnEmptyWritableList()
        {
            var store = RecentBlueprints.Load(Path.Combine(directory, "not-yet"));
            Assert.AreEqual(0, store.Entries.Count);
            Assert.IsFalse(store.ReadOnly);
            Assert.AreEqual(string.Empty, store.Error);
            Assert.IsTrue(store.TryRecord("Hall", Start, out var error), error);
            Assert.IsTrue(File.Exists(RecentBlueprints.PathIn(Path.Combine(directory, "not-yet"))));
        }

        [TestMethod]
        public void RecordsRoundTripThroughTheFile()
        {
            var store = RecentBlueprints.Load(directory);
            Assert.IsTrue(store.TryRecord("Vikings/Halls/Longhouse", Start, out var error), error);
            Assert.IsTrue(store.TryRecord("Tower", Start.AddMinutes(5), out error), error);
            Assert.IsTrue(store.TryRecord("Vikings/Halls/Longhouse", Start.AddMinutes(9), out error), error);
            var again = RecentBlueprints.Load(directory);
            CollectionAssert.AreEqual(new[] { "Vikings/Halls/Longhouse", "Tower" }, Names(again.Entries));
            Assert.AreEqual(Start.AddMinutes(9), again.Entries[0].LoadedUtc);
            Assert.AreEqual(DateTimeKind.Utc, again.Entries[0].LoadedUtc.Kind);
            Assert.IsFalse(File.Exists(FilePath + ".tmp"));
        }

        [TestMethod]
        public void RecordingMergesWithTheFileOnDisk()
        {
            var first = RecentBlueprints.Load(directory);
            var second = RecentBlueprints.Load(directory);
            Assert.IsTrue(first.TryRecord("A", Start, out _));
            Assert.IsTrue(second.TryRecord("B", Start.AddMinutes(1), out _));
            CollectionAssert.AreEqual(new[] { "B", "A" }, Names(RecentBlueprints.Load(directory).Entries));
        }

        [TestMethod]
        public void ACorruptFileIsReportedAndNeverOverwritten()
        {
            File.WriteAllText(FilePath, "{ not json");
            var store = RecentBlueprints.Load(directory);
            Assert.IsTrue(store.ReadOnly);
            StringAssert.Contains(store.Error, RecentBlueprints.FileName);
            Assert.AreEqual(0, store.Entries.Count);
            Assert.IsFalse(store.TryRecord("Hall", Start, out var error));
            Assert.IsTrue(error.Length > 0);
            Assert.AreEqual("{ not json", File.ReadAllText(FilePath));
            Assert.IsFalse(File.Exists(FilePath + ".tmp"));
        }

        [TestMethod]
        public void AnInvalidFileIsRefused()
        {
            foreach (string json in new[]
            {
                "{\"Version\":2,\"Names\":[\"a\"],\"Loaded\":[\"2026-12-14T10:00:00.0000000Z\"]}",
                "{\"Version\":1,\"Names\":[\"a\",\"b\"],\"Loaded\":[\"2026-12-14T10:00:00.0000000Z\"]}",
                "{\"Version\":1,\"Names\":[\"a\"],\"Loaded\":[\"yesterday\"]}",
                // Local or unzoned times are not accepted: the file stores UTC only.
                "{\"Version\":1,\"Names\":[\"a\"],\"Loaded\":[\"2026-12-14T10:00:00.0000000\"]}",
                "{\"Version\":1,\"Names\":[\"\"],\"Loaded\":[\"2026-12-14T10:00:00.0000000Z\"]}",
                "{\"Version\":1}",
                "null",
            })
            {
                File.WriteAllText(FilePath, json);
                var store = RecentBlueprints.Load(directory);
                Assert.IsTrue(store.ReadOnly, json);
                Assert.IsFalse(store.TryRecord("Hall", Start, out _), json);
                Assert.AreEqual(json, File.ReadAllText(FilePath), json);
            }
        }

        [TestMethod]
        public void AFixedFileIsWrittenAgain()
        {
            File.WriteAllText(FilePath, "garbage");
            var store = RecentBlueprints.Load(directory);
            Assert.IsFalse(store.TryRecord("Hall", Start, out _));
            File.Delete(FilePath);
            Assert.IsTrue(store.TryRecord("Hall", Start, out var error), error);
            Assert.IsFalse(store.ReadOnly);
            Assert.AreEqual(string.Empty, store.Error);
            CollectionAssert.AreEqual(new[] { "Hall" }, Names(RecentBlueprints.Load(directory).Entries));
        }

        [TestMethod]
        public void AnOversizeFileIsRefusedAndKept()
        {
            string big = "{\"Version\":1,\"Names\":[],\"Loaded\":[]}" + new string(' ', RecentBlueprints.MaxBytes);
            File.WriteAllText(FilePath, big);
            var store = RecentBlueprints.Load(directory);
            Assert.IsTrue(store.ReadOnly);
            StringAssert.Contains(store.Error, "64 KB");
            Assert.IsFalse(store.TryRecord("Hall", Start, out _));
            Assert.AreEqual(big.Length, new FileInfo(FilePath).Length);
        }

        [TestMethod]
        public void OverlongNamesAreNotRecorded()
        {
            var store = RecentBlueprints.Load(directory);
            Assert.IsFalse(store.TryRecord(new string('a', RecentBlueprints.MaxNameLength + 1), Start, out _));
            Assert.IsFalse(store.TryRecord("", Start, out _));
            Assert.IsFalse(File.Exists(FilePath));
        }

        [TestMethod]
        public void AFileOverTheCapIsTrimmedOnRead()
        {
            var names = Enumerable.Range(0, RecentBlueprints.Cap + 10).Select(i => "\"b" + i + "\"");
            var times = Enumerable.Range(0, RecentBlueprints.Cap + 10).Select(i => "\"" + RecentBlueprints.FormatTime(Start.AddMinutes(i)) + "\"");
            File.WriteAllText(FilePath, "{\"Version\":1,\"Names\":[" + string.Join(",", names) + "],\"Loaded\":[" + string.Join(",", times) + "]}");
            var store = RecentBlueprints.Load(directory);
            Assert.IsFalse(store.ReadOnly, store.Error);
            Assert.AreEqual(RecentBlueprints.Cap, store.Entries.Count);
            Assert.AreEqual("b" + (RecentBlueprints.Cap + 9), store.Entries[0].Name);
        }

        [TestMethod]
        public void TimesAreStoredTheSameInEveryCulture()
        {
            var saved = Thread.CurrentThread.CurrentCulture;
            try
            {
                var time = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc).AddTicks(1234567);
                string text = null;
                foreach (string culture in new[] { "en-US", "de-DE", "ar-SA", "th-TH", "fa-IR" })
                {
                    Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                    string formatted = RecentBlueprints.FormatTime(time);
                    text = text ?? formatted;
                    Assert.AreEqual(text, formatted, culture);
                    Assert.IsTrue(RecentBlueprints.TryParseTime(formatted, out var parsed), culture);
                    Assert.AreEqual(time, parsed, culture);
                    Assert.AreEqual(DateTimeKind.Utc, parsed.Kind);
                }
                Assert.AreEqual("2026-03-04T05:06:07.1234567Z", text);

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                var store = RecentBlueprints.Load(directory);
                Assert.IsTrue(store.TryRecord("Hall", time, out var error), error);
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
                Assert.AreEqual(time, RecentBlueprints.Load(directory).Entries[0].LoadedUtc);
                StringAssert.Contains(File.ReadAllText(FilePath), "2026-03-04T05:06:07.1234567Z");
            }
            finally { Thread.CurrentThread.CurrentCulture = saved; }
        }

        [TestMethod]
        public void LocalTimesAreStoredAsUtc()
        {
            var local = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Local);
            var list = RecentBlueprints.Touched(null, "a", local);
            Assert.AreEqual(DateTimeKind.Utc, list[0].LoadedUtc.Kind);
            Assert.AreEqual(local.ToUniversalTime(), list[0].LoadedUtc);
        }
    }
}

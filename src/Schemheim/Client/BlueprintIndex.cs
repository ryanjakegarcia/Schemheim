using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace PlanBuild.Client
{
    // Index behind the Blueprints tab: piece counts, tags, details and footprint thumbnails. Files are
    // parsed one at a time on a worker; the main thread checks file stamps and applies finished results
    // within a small per-frame budget, so neither a large library nor one large file hitches. No Unity
    // object is touched here (Vector3 is plain data), so this runs in tests; textures live in BlueprintBrowser.
    internal class BlueprintIndex : IDisposable
    {
        public const int MaxIndexed = 5000;
        public const long MaxThumbnailBytes = 8 * 1024 * 1024;
        private const double FrameBudgetMs = 3;
        // Parses handed to the worker and not yet applied; keeps rows on screen near the front of the line.
        private const int MaxOutstanding = 16;

        public enum State { Pending, Ready, TooLarge, Failed, Skipped }

        internal sealed class Entry
        {
            public string Path;
            public string Name;
            public long Ticks = -1, Length = -1;
            public bool Checked;
            public State State = State.Pending;
            public int Pieces;
            // Size, counts, metadata and unavailable pieces; null unless State is Ready.
            public BlueprintDetails Details;
            public IReadOnlyList<string> AutoTags = Array.Empty<string>();
            public BlueprintThumbnail Thumbnail;
            // Changes whenever anything shown for this entry changes.
            public int Revision;
            // Another read blueprint in the library has the same pieces (BlueprintDetails.Fingerprint).
            public bool Duplicate;
            // The parse on the worker for this entry, if any. Bumping Job makes a running parse stale.
            internal int Job;
            internal bool InFlight;
            internal long JobTicks, JobLength;
            public string TextureKey => $"{Path}|{Ticks}|{Length}";
        }

        // What the worker hands back. Built from immutable inputs only; never touches an Entry.
        private sealed class Result
        {
            public Entry Entry;
            public int Generation;
            public long Ticks, Length;
            public bool Ok;
            public int Pieces;
            public IReadOnlyList<string> AutoTags;
            public BlueprintDetails Details;
            public BlueprintThumbnail Thumbnail;
        }

        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly List<Entry> order = new List<Entry>();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly Func<Func<string, bool>> knownLookup;
        private readonly Action<Action> runWorker;
        private readonly ConcurrentQueue<Result> results = new ConcurrentQueue<Result>();
        private string[] syncedFiles;
        private string syncedDirectory;
        private int cursor;
        private int outstanding;
        private volatile bool disposed;
        // Entries whose unavailable count waits for the game's piece list (none at the main menu).
        private readonly List<Entry> awaitingKnown = new List<Entry>();
        private BlueprintUserTags userTags;

        public string UserTagsError { get; private set; } = string.Empty;
        // Bumped when user tags change, so rows can redraw their tag line.
        public int UserTagsRevision { get; private set; }
        public bool Complete => cursor >= order.Count && outstanding == 0;
        // The automatic tag on blueprints that have a copy elsewhere in the library.
        public const string DuplicateTag = "duplicate";
        private bool duplicatesStale;

        // knownLookup gives the game's piece lookup, or null while there is none; it is only called on the
        // main thread. runWorker runs one parse job; it must run jobs one at a time (the default is a
        // background queue; tests pass a synchronous or deferred runner).
        public BlueprintIndex(Func<Func<string, bool>> knownLookup, Action<Action> runWorker = null)
        {
            this.knownLookup = knownLookup ?? (() => null);
            this.runWorker = runWorker ?? new SerialWorker().Run;
        }

        // Cheap when nothing changed: the planner replaces its file array on every refresh.
        public void Sync(string directory, string[] files, string[] names)
        {
            if (ReferenceEquals(files, syncedFiles) && directory == syncedDirectory) return;
            if (files == null || names == null || names.Length != files.Length) return;
            syncedFiles = files;
            syncedDirectory = directory;
            var kept = new Dictionary<string, Entry>(StringComparer.Ordinal);
            order.Clear();
            for (int i = 0; i < files.Length; i++)
            {
                if (kept.ContainsKey(files[i])) continue;
                if (!entries.TryGetValue(files[i], out var entry))
                    entry = new Entry { Path = files[i], AutoTags = BlueprintTags.Distinct(BlueprintTags.FolderTags(names[i])) };
                else if (entry.Name != names[i])
                {
                    // Same file under a new name (the Directory setting moved): its folder tags come from
                    // the name, so read it again; the old tags stay on screen until then.
                    Cancel(entry);
                    entry.Ticks = -1;
                }
                entry.Name = names[i];
                // Files past the cap are listed by name only.
                entry.Checked = i >= MaxIndexed;
                if (entry.Checked && entry.State == State.Pending) entry.State = State.Skipped;
                kept[files[i]] = entry;
                order.Add(entry);
            }
            entries.Clear();
            foreach (var pair in kept) entries[pair.Key] = pair.Value;
            awaitingKnown.RemoveAll(entry => !entries.TryGetValue(entry.Path, out var current) || current != entry);
            cursor = 0;
            duplicatesStale = true;
            userTags = BlueprintUserTags.Load(directory ?? string.Empty, out var error);
            UserTagsError = error;
            UserTagsRevision++;
        }

        public Entry Get(string path) => path != null && entries.TryGetValue(path, out var entry) ? entry : null;

        public IReadOnlyList<string> UserTags(string name) => userTags?.For(name) ?? Array.Empty<string>();

        public IReadOnlyList<string> Tags(string path)
        {
            var entry = Get(path);
            if (entry == null) return Array.Empty<string>();
            var auto = entry.Duplicate ? entry.AutoTags.Concat(new[] { DuplicateTag }).ToList() : entry.AutoTags;
            return BlueprintTags.Combine(auto, UserTags(entry.Name));
        }

        public bool TrySetUserTags(string name, string typed, out string error)
        {
            if (userTags == null) { error = "Refresh the blueprint list first."; return false; }
            if (!userTags.TrySet(name, BlueprintTags.Parse(typed), out error)) return false;
            UserTagsRevision++;
            return true;
        }

        // Applies finished parses, then checks the rows on screen first and the rest of the library,
        // within a small time budget.
        public virtual void Work(IEnumerable<string> visible)
        {
            if (disposed) return;
            clock.Restart();
            RecheckUnavailable();
            ApplyResults();
            CheckSome(visible);
            // Picks up quick parses (and everything, with a synchronous runner) in the same frame.
            ApplyResults();
            if (duplicatesStale) MarkDuplicates();
        }

        // Tags every read blueprint that shares its fingerprint with another; a row whose tag changes redraws.
        // Linear in the library, and only after a read or a sync changed something.
        private void MarkDuplicates()
        {
            duplicatesStale = false;
            var counts = new Dictionary<ulong, int>();
            foreach (var entry in order)
            {
                ulong print = entry.Details?.Fingerprint ?? 0;
                if (print != 0) counts[print] = counts.TryGetValue(print, out int n) ? n + 1 : 1;
            }
            foreach (var entry in order)
            {
                ulong print = entry.Details?.Fingerprint ?? 0;
                bool duplicate = print != 0 && counts[print] > 1;
                if (duplicate == entry.Duplicate) continue;
                entry.Duplicate = duplicate;
                entry.Revision++;
            }
        }

        private void CheckSome(IEnumerable<string> visible)
        {
            bool any = false;
            if (visible != null)
                foreach (string path in visible)
                {
                    var entry = Get(path);
                    if (entry == null || entry.Checked) continue;
                    if (!CanCheck(any)) return;
                    Check(entry);
                    any = true;
                }
            while (cursor < order.Count)
            {
                if (order[cursor].Checked) { cursor++; continue; }
                if (!CanCheck(any)) return;
                Check(order[cursor++]);
                any = true;
            }
        }

        private bool CanCheck(bool any) =>
            outstanding < MaxOutstanding && (!any || clock.Elapsed.TotalMilliseconds <= FrameBudgetMs);

        private void Check(Entry entry)
        {
            entry.Checked = true;
            long ticks, length;
            try
            {
                var info = new FileInfo(entry.Path);
                if (!info.Exists) { Cancel(entry); Set(entry, State.Failed, -1, -1); return; }
                ticks = info.LastWriteTimeUtc.Ticks;
                length = info.Length;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Cancel(entry);
                Set(entry, State.Failed, -1, -1);
                return;
            }
            if (entry.InFlight)
            {
                // A re-sync of an unchanged file keeps the parse already under way; a changed file starts again.
                if (ticks == entry.JobTicks && length == entry.JobLength) return;
                Cancel(entry);
            }
            if (ticks == entry.Ticks && length == entry.Length && entry.State != State.Pending && entry.State != State.Skipped) return;
            if (length > MaxThumbnailBytes) { Set(entry, State.TooLarge, ticks, length); return; }
            Submit(entry, ticks, length);
        }

        private void Submit(Entry entry, long ticks, long length)
        {
            // Copies for the worker: it must not read the Entry, which the main thread keeps changing.
            string path = entry.Path, name = entry.Name;
            int jobGeneration = ++entry.Job;
            entry.InFlight = true;
            entry.JobTicks = ticks;
            entry.JobLength = length;
            outstanding++;
            void Job()
            {
                var result = new Result { Entry = entry, Generation = jobGeneration, Ticks = ticks, Length = length };
                try
                {
                    if (!disposed) Parse(path, name, result);
                }
                catch (Exception)
                {
                    // Any failure inside the parsers reads as an unreadable file, never an unobserved task fault.
                    result.Ok = false;
                }
                results.Enqueue(result);
            }
            try { runWorker(Job); }
            catch (Exception)
            {
                outstanding--;
                Cancel(entry);
                Set(entry, State.Failed, ticks, length);
            }
        }

        // Makes the entry's running parse, if any, stale: its result will be dropped.
        private static void Cancel(Entry entry)
        {
            if (!entry.InFlight) return;
            entry.Job++;
            entry.InFlight = false;
        }

        // Runs on the worker: file reading and pure parsing only.
        private static void Parse(string path, string name, Result result)
        {
            if (!BlueprintLibrary.TryLoad(path, out var document, out _)) return;
            var positions = new List<Vector3>(document.Pieces.Count);
            foreach (var piece in document.Pieces) positions.Add(piece.GetPosition());
            result.AutoTags = BlueprintTags.Derive(document, name);
            result.Details = BlueprintDetails.From(document);
            result.Thumbnail = BlueprintThumbnail.From(positions);
            result.Pieces = document.Pieces.Count;
            result.Ok = true;
        }

        private void ApplyResults()
        {
            while (results.TryDequeue(out var result))
            {
                outstanding--;
                var entry = result.Entry;
                // Dropped when the entry was removed, or its file changed and was sent again, since the job started.
                if (entry.InFlight && result.Generation == entry.Job && entries.TryGetValue(entry.Path, out var current) && current == entry)
                {
                    entry.InFlight = false;
                    if (!result.Ok) Set(entry, State.Failed, result.Ticks, result.Length);
                    else
                    {
                        Set(entry, State.Ready, result.Ticks, result.Length);
                        entry.AutoTags = result.AutoTags;
                        entry.Thumbnail = result.Thumbnail;
                        entry.Pieces = result.Pieces;
                        entry.Details = result.Details;
                        var known = knownLookup();
                        if (known != null) result.Details.Recheck(known);
                        else awaitingKnown.Add(entry);
                    }
                }
                if (clock.Elapsed.TotalMilliseconds > FrameBudgetMs) return;
            }
        }

        // Counts unavailable pieces for blueprints read before a world was loaded, within the frame budget.
        private void RecheckUnavailable()
        {
            if (awaitingKnown.Count == 0) return;
            var known = knownLookup();
            if (known == null) return;
            while (awaitingKnown.Count > 0 && clock.Elapsed.TotalMilliseconds <= FrameBudgetMs)
            {
                var entry = awaitingKnown[awaitingKnown.Count - 1];
                awaitingKnown.RemoveAt(awaitingKnown.Count - 1);
                if (entry.Details == null || entry.Details.Checked) continue;
                entry.Details.Recheck(known);
                entry.Revision++;
            }
        }

        private void Set(Entry entry, State state, long ticks, long length)
        {
            if (state != State.Ready) entry.AutoTags = BlueprintTags.Distinct(BlueprintTags.FolderTags(entry.Name));
            entry.State = state;
            entry.Thumbnail = null;
            entry.Pieces = 0;
            entry.Details = null;
            entry.Ticks = ticks;
            entry.Length = length;
            entry.Revision++;
            duplicatesStale = true;
        }

        // Pending jobs see the flag and skip their parse; results that still arrive are never applied.
        public virtual void Dispose()
        {
            disposed = true;
            while (results.TryDequeue(out _)) { }
        }

        // Runs jobs one after another on the thread pool. Each job is wrapped so a throw can never fault the chain.
        internal sealed class SerialWorker
        {
            private readonly object gate = new object();
            private Task tail = Task.CompletedTask;

            public void Run(Action job)
            {
                lock (gate)
                    tail = tail.ContinueWith(_ =>
                    {
                        try { job(); }
                        catch (Exception) { }
                    }, TaskScheduler.Default);
            }
        }
    }
}

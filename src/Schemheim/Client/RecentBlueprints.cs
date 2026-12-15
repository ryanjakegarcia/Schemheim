using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;

namespace PlanBuild.Client
{
    // Blueprints the player loaded lately, by library display name ("Vikings/Halls/Longhouse"), newest first.
    // Kept in the Schemheim data folder rather than the blueprint folder: it belongs to the player, not the library.
    internal sealed class RecentBlueprints
    {
        public const string FileName = "recent-blueprints.json";
        public const int Cap = 20;
        public const int MaxBytes = 64 * 1024;
        public const int MaxNameLength = 512;
        // A hand-edited file may list more than the cap; past this it is not a recent list at all.
        public const int MaxFileEntries = 1000;
        // Round-trip ISO 8601, read and written with the invariant culture, so the file means the same everywhere.
        private const string TimeFormat = "o";

        internal readonly struct Entry
        {
            public Entry(string name, DateTime loadedUtc)
            {
                Name = name;
                LoadedUtc = loadedUtc;
            }

            public string Name { get; }
            public DateTime LoadedUtc { get; }
        }

        private List<Entry> entries = new List<Entry>();

        public string Path { get; }
        // Set while the file on disk could not be read: it is never overwritten until it reads again.
        public bool ReadOnly { get; private set; }
        public string Error { get; private set; } = string.Empty;
        public IReadOnlyList<Entry> Entries => entries;

        private RecentBlueprints(string path) { Path = path; }

        public static string PathIn(string dataDirectory) => System.IO.Path.Combine(dataDirectory ?? string.Empty, FileName);

        // Always returns a store; a missing file is an empty list, an unreadable one leaves it empty and read-only.
        public static RecentBlueprints Load(string dataDirectory)
        {
            string path;
            try { path = PathIn(dataDirectory); }
            catch (ArgumentException ex)
            {
                return new RecentBlueprints(FileName) { ReadOnly = true, Error = $"Cannot use the data folder for recent blueprints: {ex.Message}" };
            }
            var store = new RecentBlueprints(path);
            if (TryRead(path, out var read, out var error)) store.entries = read;
            else { store.ReadOnly = true; store.Error = error; }
            return store;
        }

        // Moves name to the front with the given time and writes the file atomically. The file is read again first,
        // so another game writing it is merged rather than lost, and a broken file is refused rather than replaced.
        public bool TryRecord(string name, DateTime utcNow, out string error)
        {
            error = string.Empty;
            if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength) { error = "That blueprint name cannot be recorded as recent."; return false; }
            if (!TryRead(Path, out var current, out error))
            {
                ReadOnly = true;
                Error = error;
                return false;
            }
            var next = Touched(current, name, utcNow).ToList();
            var file = new RecentFile
            {
                Version = 1,
                Names = next.Select(entry => entry.Name).ToArray(),
                Loaded = next.Select(entry => FormatTime(entry.LoadedUtc)).ToArray(),
            };
            string pending = Path + ".tmp";
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(SimpleJson.SimpleJson.SerializeObject(file));
                if (bytes.Length > MaxBytes) { error = $"{FileName} would exceed 64 KB, so the recent list is not saved."; return false; }
                string folder = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                using (var stream = new FileStream(pending, FileMode.Create, FileAccess.Write))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(Path)) File.Replace(pending, Path, null);
                else File.Move(pending, Path);
            }
            catch (Exception ex) when (Expected(ex))
            {
                try { File.Delete(pending); }
                catch (Exception cleanup) when (Expected(cleanup)) { }
                error = $"Cannot save recent blueprints to {Path}: {ex.Message} The previous list is preserved.";
                return false;
            }
            entries = next;
            ReadOnly = false;
            Error = string.Empty;
            return true;
        }

        private static bool TryRead(string path, out List<Entry> read, out string error)
        {
            read = new List<Entry>();
            error = string.Empty;
            try
            {
                if (!File.Exists(path)) return true;
                if (new FileInfo(path).Length > MaxBytes)
                { error = $"{FileName} exceeds 64 KB, so recent blueprints are not read or saved. Remove it to start a new list."; return false; }
                var file = SimpleJson.SimpleJson.DeserializeObject<RecentFile>(File.ReadAllText(path));
                if (file == null || file.Version != 1 || file.Names == null || file.Loaded == null ||
                    file.Names.Length != file.Loaded.Length || file.Names.Length > MaxFileEntries)
                { error = Invalid; return false; }
                var parsed = new List<Entry>();
                for (int i = 0; i < file.Names.Length; i++)
                {
                    if (string.IsNullOrEmpty(file.Names[i]) || file.Names[i].Length > MaxNameLength || !TryParseTime(file.Loaded[i], out var loaded))
                    { error = Invalid; return false; }
                    parsed.Add(new Entry(file.Names[i], loaded));
                }
                read = Ordered(parsed).ToList();
                return true;
            }
            catch (Exception ex) when (Expected(ex))
            {
                error = $"Cannot read {FileName}: {ex.Message} Recent blueprints are not saved until it is fixed or removed.";
                return false;
            }
        }

        private const string Invalid = FileName + " is invalid, so recent blueprints are not saved until it is fixed or removed.";

        // The list with name at the front at the given time, any older entry for it removed, capped.
        public static IReadOnlyList<Entry> Touched(IEnumerable<Entry> list, string name, DateTime utcNow) =>
            Ordered(new[] { new Entry(name, ToUtc(utcNow)) }.Concat(list ?? Enumerable.Empty<Entry>()));

        // Newest first; each name once, at its newest time; at most Cap entries. Ties keep their order.
        public static IReadOnlyList<Entry> Ordered(IEnumerable<Entry> list)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return (list ?? Enumerable.Empty<Entry>())
                .Where(entry => !string.IsNullOrEmpty(entry.Name))
                .OrderByDescending(entry => entry.LoadedUtc)
                .Where(entry => seen.Add(entry.Name))
                .Take(Cap)
                .ToList();
        }

        // Only entries still in the library, for display: the file itself keeps the others, since a renamed or
        // moved folder may come back, and a different blueprint folder has its own names.
        public static IReadOnlyList<Entry> Present(IEnumerable<Entry> list, IEnumerable<string> libraryNames)
        {
            var names = new HashSet<string>(libraryNames ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            return (list ?? Enumerable.Empty<Entry>()).Where(entry => names.Contains(entry.Name)).ToList();
        }

        // Recent items first, newest first, then the rest in their existing order.
        public static IEnumerable<T> SortFirst<T>(IEnumerable<T> items, Func<T, string> name, IReadOnlyList<Entry> recent)
        {
            var rank = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < (recent?.Count ?? 0); i++)
                if (!rank.ContainsKey(recent[i].Name)) rank[recent[i].Name] = i;
            var list = (items ?? Enumerable.Empty<T>()).ToList();
            var first = list.Where(item => rank.ContainsKey(name(item) ?? string.Empty)).OrderBy(item => rank[name(item)]);
            return first.Concat(list.Where(item => !rank.ContainsKey(name(item) ?? string.Empty)));
        }

        public static DateTime? LoadedAt(IEnumerable<Entry> list, string name)
        {
            foreach (var entry in list ?? Enumerable.Empty<Entry>())
                if (string.Equals(entry.Name, name, StringComparison.Ordinal)) return entry.LoadedUtc;
            return null;
        }

        public static string FormatTime(DateTime utc) => ToUtc(utc).ToString(TimeFormat, CultureInfo.InvariantCulture);

        // Only round-trip UTC times ("2026-12-14T10:30:00.0000000Z") are accepted.
        public static bool TryParseTime(string text, out DateTime utc)
        {
            utc = default;
            if (string.IsNullOrEmpty(text)) return false;
            if (!DateTime.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ||
                parsed.Kind != DateTimeKind.Utc) return false;
            utc = parsed;
            return true;
        }

        private static DateTime ToUtc(DateTime time) =>
            time.Kind == DateTimeKind.Utc ? time : time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc);

        // Parallel arrays keep the JSON flat for Jotunn's SimpleJson: Loaded[i] is when Names[i] was loaded.
        internal sealed class RecentFile
        {
            public int Version { get; set; }
            public string[] Names { get; set; }
            public string[] Loaded { get; set; }
        }

        private static bool Expected(Exception ex) => ex is IOException || ex is UnauthorizedAccessException ||
            ex is ArgumentException || ex is SerializationException || ex is InvalidCastException || ex is FormatException ||
            ex is OverflowException || ex is NotSupportedException;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using PlanBuild.Blueprints;

namespace PlanBuild.Client
{
    // Tags for the Blueprints tab. Automatic tags come from piece data and the folder only;
    // user tags come from the sidecar file (BlueprintUserTags).
    internal static class BlueprintTags
    {
        public const string Small = "small", Medium = "medium", Large = "large", Snap = "snap";
        // Size class: fewer pieces than these, and no wider than the extents below.
        public const int SmallPieces = 40, MediumPieces = 250;
        public const float MediumExtent = 16, LargeExtent = 40;
        // The dominant material needs at least this share of all pieces to become a tag.
        public const int MaterialPercent = 20;
        public const int MaxTagLength = 24;

        // Piece name prefixes by material family, longest prefix first so "woodiron_" wins over "wood".
        public static readonly IReadOnlyList<KeyValuePair<string, string>> Materials = new[]
        {
            Pair("blackmarble_", "blackmarble"),
            Pair("piece_grausten", "grausten"),
            Pair("woodiron_", "iron"),
            Pair("darkwood_", "darkwood"),
            Pair("ashwood_", "ashwood"),
            Pair("crystal_", "crystal"),
            Pair("dvergr_", "dvergr"),
            Pair("stone_", "stone"),
            Pair("iron_", "iron"),
            Pair("woodwall", "wood"),
            Pair("wood_", "wood"),
        };

        private static KeyValuePair<string, string> Pair(string prefix, string family) => new KeyValuePair<string, string>(prefix, family);

        public static string MaterialFamily(string pieceName)
        {
            if (string.IsNullOrEmpty(pieceName)) return null;
            foreach (var pair in Materials)
                if (pieceName.StartsWith(pair.Key, StringComparison.OrdinalIgnoreCase)) return pair.Value;
            return null;
        }

        public static string DominantMaterial(IEnumerable<string> pieceNames)
        {
            int total = 0;
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string name in pieceNames ?? Enumerable.Empty<string>())
            {
                total++;
                string family = MaterialFamily(name);
                if (family == null) continue;
                counts.TryGetValue(family, out int count);
                counts[family] = count + 1;
            }
            if (counts.Count == 0) return null;
            // Ties go to the family listed first in the table, so the answer never depends on hash order.
            var families = Materials.Select(pair => pair.Value).Distinct().ToList();
            var best = counts.OrderByDescending(pair => pair.Value).ThenBy(pair => families.IndexOf(pair.Key)).First();
            return best.Value * 100L >= total * (long)MaterialPercent ? best.Key : null;
        }

        // Size class by piece count, raised by a wide footprint (metres on the longer horizontal side).
        public static string SizeClass(int pieces, float extent)
        {
            int byCount = pieces < SmallPieces ? 0 : pieces < MediumPieces ? 1 : 2;
            int byExtent = !Numbers.Finite(extent) || extent >= LargeExtent ? 2 : extent >= MediumExtent ? 1 : 0;
            int size = Math.Max(byCount, byExtent);
            return size == 0 ? Small : size == 1 ? Medium : Large;
        }

        public static float HorizontalExtent(IEnumerable<PieceEntry> pieces)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            bool any = false;
            foreach (var piece in pieces ?? Enumerable.Empty<PieceEntry>())
            {
                if (piece == null || !Numbers.Finite(piece.posX) || !Numbers.Finite(piece.posZ)) continue;
                any = true;
                minX = Math.Min(minX, piece.posX); maxX = Math.Max(maxX, piece.posX);
                minZ = Math.Min(minZ, piece.posZ); maxZ = Math.Max(maxZ, piece.posZ);
            }
            return any ? (float)Math.Max((double)maxX - minX, (double)maxZ - minZ) : 0;
        }

        // Folder segments of a display name such as "Vikings/Halls/Longhouse".
        public static IEnumerable<string> FolderTags(string displayName)
        {
            if (string.IsNullOrEmpty(displayName)) yield break;
            string[] parts = displayName.Split('/');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                string tag = Normalize(parts[i]);
                if (tag.Length > 0) yield return tag;
            }
        }

        // The PlanBuild #Category header, when a file has one, becomes a tag too.
        public static IReadOnlyList<string> Derive(IReadOnlyList<PieceEntry> pieces, int snapPoints, string displayName, string category = null)
        {
            var tags = new List<string>();
            if (pieces != null && pieces.Count > 0)
            {
                tags.Add(SizeClass(pieces.Count, HorizontalExtent(pieces)));
                string material = DominantMaterial(pieces.Where(piece => piece != null).Select(piece => piece.name));
                if (material != null) tags.Add(material);
            }
            if (snapPoints > 0) tags.Add(Snap);
            string categoryTag = Normalize(category);
            if (categoryTag.Length > 0) tags.Add(categoryTag);
            tags.AddRange(FolderTags(displayName));
            return Distinct(tags);
        }

        public static IReadOnlyList<string> Derive(BlueprintDocument document, string displayName) =>
            document == null ? Distinct(FolderTags(displayName)) : Derive(document.Pieces, document.SnapPoints.Count, displayName, document.Category);

        // Lower case; spaces become hyphens; only letters, digits, hyphens and underscores are kept.
        public static string Normalize(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return string.Empty;
            var builder = new StringBuilder();
            foreach (char c in tag.Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') builder.Append(c);
                else if (char.IsWhiteSpace(c) && builder.Length > 0 && builder[builder.Length - 1] != '-') builder.Append('-');
            }
            string result = builder.ToString().Trim('-');
            return result.Length > MaxTagLength ? result.Substring(0, MaxTagLength).TrimEnd('-') : result;
        }

        // Tags typed by the player: separated by spaces or commas.
        public static IReadOnlyList<string> Parse(string typed) =>
            Distinct((typed ?? string.Empty).Split(new[] { ' ', ',', ';', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Select(Normalize))
                .Take(BlueprintUserTags.MaxTagsPerBlueprint).ToList();

        public static IReadOnlyList<string> Distinct(IEnumerable<string> tags) =>
            tags.Where(tag => !string.IsNullOrEmpty(tag)).Distinct(StringComparer.Ordinal).ToList();

        public static IReadOnlyList<string> Combine(IEnumerable<string> automatic, IEnumerable<string> user) =>
            Distinct((automatic ?? Enumerable.Empty<string>()).Concat(user ?? Enumerable.Empty<string>()));
    }

    // Sidecar file in the blueprint folder: tags the player added, by display name.
    internal sealed class BlueprintUserTags
    {
        public const string FileName = ".schemheim-tags.json";
        public const int MaxTagsPerBlueprint = 12;
        public const int MaxEntries = 5000;
        public const int MaxBytes = 1024 * 1024;

        private readonly Dictionary<string, string[]> tags = new Dictionary<string, string[]>(StringComparer.Ordinal);

        public string Path { get; }
        // A file that could not be read is never overwritten: the player may still fix it by hand.
        public bool ReadOnly { get; private set; }
        public int Count => tags.Count;
        // The file as it was when read (or last written), so a hand edit made since is never overwritten.
        private (bool exists, long ticks, long length) stamp;

        private BlueprintUserTags(string path) { Path = path; }

        public static string PathIn(string directory) => System.IO.Path.Combine(directory, FileName);

        public IReadOnlyList<string> For(string displayName) =>
            displayName != null && tags.TryGetValue(displayName, out var found) ? found : Array.Empty<string>();

        // Always returns a store; on error it is empty, read-only and error says why.
        public static BlueprintUserTags Load(string directory, out string error)
        {
            error = string.Empty;
            string path;
            try { path = PathIn(directory ?? string.Empty); }
            catch (ArgumentException ex)
            {
                return new BlueprintUserTags(FileName).Fail($"Cannot use the blueprint folder for tags: {ex.Message}", out error);
            }
            var store = new BlueprintUserTags(path);
            try
            {
                store.stamp = Stamp(store.Path);
                if (!File.Exists(store.Path)) return store;
                if (new FileInfo(store.Path).Length > MaxBytes)
                    return store.Fail($"{FileName} exceeds 1 MB, so tags are not read or saved. Shorten it by hand.", out error);
                var file = SimpleJson.SimpleJson.DeserializeObject<TagFile>(File.ReadAllText(store.Path));
                if (file == null || file.Version != 1 || file.Names == null || file.Tags == null || file.Names.Length != file.Tags.Length ||
                    file.Names.Length > MaxEntries)
                    return store.Fail($"{FileName} is invalid, so your tags are not saved until it is fixed or removed.", out error);
                for (int i = 0; i < file.Names.Length; i++)
                {
                    if (string.IsNullOrEmpty(file.Names[i])) continue;
                    var parsed = BlueprintTags.Parse(file.Tags[i]);
                    if (parsed.Count > 0) store.tags[file.Names[i]] = parsed.ToArray();
                }
                return store;
            }
            catch (Exception ex) when (Expected(ex))
            {
                store.tags.Clear();
                return store.Fail($"Cannot read {FileName}: {ex.Message} Your tags are not saved until it is fixed or removed.", out error);
            }
        }

        private BlueprintUserTags Fail(string message, out string error)
        {
            ReadOnly = true;
            error = message;
            return this;
        }

        // Replaces one blueprint's tags and writes the whole file atomically. On failure nothing changes.
        public bool TrySet(string displayName, IEnumerable<string> newTags, out string error)
        {
            error = string.Empty;
            if (ReadOnly) { error = $"{FileName} could not be read, so it is not overwritten. Fix or remove it, then refresh."; return false; }
            if (string.IsNullOrEmpty(displayName)) { error = "Choose a blueprint first."; return false; }
            try
            {
                if (Stamp(Path) != stamp)
                { error = $"{FileName} changed on disk since it was read. Refresh the list, then save your tags again."; return false; }
            }
            catch (Exception ex) when (Expected(ex)) { error = $"Cannot check {FileName}: {ex.Message}"; return false; }
            var cleaned = BlueprintTags.Distinct((newTags ?? Enumerable.Empty<string>()).Select(BlueprintTags.Normalize))
                .Take(MaxTagsPerBlueprint).ToArray();
            var next = new Dictionary<string, string[]>(tags, StringComparer.Ordinal);
            if (cleaned.Length == 0) next.Remove(displayName);
            else next[displayName] = cleaned;
            if (next.Count > MaxEntries) { error = $"At most {MaxEntries} blueprints can have tags."; return false; }
            var ordered = next.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray();
            var file = new TagFile
            {
                Version = 1,
                Names = ordered.Select(pair => pair.Key).ToArray(),
                Tags = ordered.Select(pair => string.Join(" ", pair.Value)).ToArray(),
            };
            string pending = Path + ".tmp";
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(SimpleJson.SimpleJson.SerializeObject(file));
                if (bytes.Length > MaxBytes) { error = $"{FileName} would exceed 1 MB. Remove tags from other blueprints first."; return false; }
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                using (var stream = new FileStream(pending, FileMode.Create, FileAccess.Write))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(Path)) File.Replace(pending, Path, null);
                else File.Move(pending, Path);
                stamp = Stamp(Path);
            }
            catch (Exception ex) when (Expected(ex))
            {
                try { File.Delete(pending); }
                catch (Exception cleanup) when (Expected(cleanup)) { }
                error = $"Cannot save tags to {Path}: {ex.Message} The previous tags are preserved.";
                return false;
            }
            tags.Clear();
            foreach (var pair in next) tags[pair.Key] = pair.Value;
            return true;
        }

        // Parallel arrays keep the JSON flat for Jotunn's SimpleJson: Tags[i] is a space-separated list for Names[i].
        internal sealed class TagFile
        {
            public int Version { get; set; }
            public string[] Names { get; set; }
            public string[] Tags { get; set; }
        }

        private static (bool, long, long) Stamp(string path)
        {
            var info = new FileInfo(path);
            return info.Exists ? (true, info.LastWriteTimeUtc.Ticks, info.Length) : (false, 0L, 0L);
        }

        private static bool Expected(Exception ex) => ex is IOException || ex is UnauthorizedAccessException ||
            ex is ArgumentException || ex is SerializationException || ex is InvalidCastException || ex is FormatException ||
            ex is OverflowException || ex is NotSupportedException;
    }
}

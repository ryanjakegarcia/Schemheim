using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace PlanBuild.Client
{
    // Index behind the Blueprints tab: piece counts, tags and footprint thumbnails, read a few
    // files per frame so a large library never hitches. Thumbnail textures are made only for
    // rows on screen and live in a capped cache that destroys what it evicts.
    internal sealed class BlueprintBrowser : IDisposable
    {
        public const int MaxIndexed = 5000;
        public const int TextureCacheSize = 96;
        public const long MaxThumbnailBytes = 8 * 1024 * 1024;
        private const double FrameBudgetMs = 3;
        private const int TexturesPerFrame = 8;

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
            public string TextureKey => $"{Path}|{Ticks}|{Length}";
        }

        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly List<Entry> order = new List<Entry>();
        private readonly LruCache<string, Texture2D> textures;
        private readonly Stopwatch clock = new Stopwatch();
        private string[] syncedFiles;
        private string syncedDirectory;
        private int cursor;
        private int texturesMade;
        // Entries whose unavailable count waits for the game's piece list (none at the main menu).
        private readonly List<Entry> awaitingKnown = new List<Entry>();
        private BlueprintUserTags userTags;

        public string UserTagsError { get; private set; } = string.Empty;
        // Bumped when user tags change, so rows can redraw their tag line.
        public int UserTagsRevision { get; private set; }
        public bool Complete => cursor >= order.Count;

        public BlueprintBrowser()
        {
            textures = new LruCache<string, Texture2D>(TextureCacheSize, (_, texture) => { if (texture) UnityEngine.Object.Destroy(texture); });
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
            userTags = BlueprintUserTags.Load(directory ?? string.Empty, out var error);
            UserTagsError = error;
            UserTagsRevision++;
        }

        public Entry Get(string path) => path != null && entries.TryGetValue(path, out var entry) ? entry : null;

        public IReadOnlyList<string> UserTags(string name) => userTags?.For(name) ?? Array.Empty<string>();

        public IReadOnlyList<string> Tags(string path)
        {
            var entry = Get(path);
            return entry == null ? Array.Empty<string>() : BlueprintTags.Combine(entry.AutoTags, UserTags(entry.Name));
        }

        public bool TrySetUserTags(string name, string typed, out string error)
        {
            if (userTags == null) { error = "Refresh the blueprint list first."; return false; }
            if (!userTags.TrySet(name, BlueprintTags.Parse(typed), out error)) return false;
            UserTagsRevision++;
            return true;
        }

        // Reads the rows on screen first, then the rest of the library, within a small time budget.
        public void Work(IEnumerable<string> visible)
        {
            texturesMade = 0;
            clock.Restart();
            RecheckUnavailable();
            bool any = false;
            if (visible != null)
                foreach (string path in visible)
                {
                    var entry = Get(path);
                    if (entry == null || entry.Checked) continue;
                    if (any && clock.Elapsed.TotalMilliseconds > FrameBudgetMs) return;
                    Check(entry);
                    any = true;
                }
            while (cursor < order.Count)
            {
                if (order[cursor].Checked) { cursor++; continue; }
                if (any && clock.Elapsed.TotalMilliseconds > FrameBudgetMs) return;
                Check(order[cursor++]);
                any = true;
            }
        }

        private void Check(Entry entry)
        {
            entry.Checked = true;
            long ticks, length;
            try
            {
                var info = new FileInfo(entry.Path);
                if (!info.Exists) { Set(entry, State.Failed, null, 0, -1, -1); return; }
                ticks = info.LastWriteTimeUtc.Ticks;
                length = info.Length;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                Set(entry, State.Failed, null, 0, -1, -1);
                return;
            }
            if (ticks == entry.Ticks && length == entry.Length && entry.State != State.Pending && entry.State != State.Skipped) return;
            if (length > MaxThumbnailBytes) { Set(entry, State.TooLarge, null, 0, ticks, length); return; }
            if (!BlueprintLibrary.TryLoad(entry.Path, out var document, out _)) { Set(entry, State.Failed, null, 0, ticks, length); return; }
            var positions = new List<Vector3>(document.Pieces.Count);
            foreach (var piece in document.Pieces) positions.Add(piece.GetPosition());
            entry.AutoTags = BlueprintTags.Derive(document, entry.Name);
            var details = BlueprintDetails.From(document, Known());
            Set(entry, State.Ready, BlueprintThumbnail.From(positions), document.Pieces.Count, ticks, length);
            entry.Details = details;
            if (!details.Checked) awaitingKnown.Add(entry);
        }

        // The game's piece lookup, or null while there is no ZNetScene (the main menu).
        private static Func<string, bool> Known()
        {
            var scene = ZNetScene.instance;
            if (!scene) return null;
            return name => scene.GetPrefab(name);
        }

        // Counts unavailable pieces for blueprints read before a world was loaded, within the frame budget.
        private void RecheckUnavailable()
        {
            if (awaitingKnown.Count == 0) return;
            var known = Known();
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

        private void Set(Entry entry, State state, BlueprintThumbnail thumbnail, int pieces, long ticks, long length)
        {
            if (state != State.Ready) entry.AutoTags = BlueprintTags.Distinct(BlueprintTags.FolderTags(entry.Name));
            entry.State = state;
            entry.Thumbnail = thumbnail;
            entry.Pieces = pieces;
            entry.Details = null;
            entry.Ticks = ticks;
            entry.Length = length;
            entry.Revision++;
        }

        // The cached texture for a row on screen, made now if the per-frame allowance permits.
        public Texture2D Texture(Entry entry)
        {
            if (entry?.Thumbnail == null) return null;
            string key = entry.TextureKey;
            if (textures.TryGet(key, out var cached) && cached) return cached;
            if (texturesMade >= TexturesPerFrame) return null;
            texturesMade++;
            var texture = MakeTexture(entry.Thumbnail);
            textures.Add(key, texture);
            return texture;
        }

        private static readonly Color32 Empty = new Color32(0, 0, 0, 0);
        private static readonly Color32 Low = new Color32(110, 80, 45, 255);
        private static readonly Color32 High = new Color32(255, 214, 120, 255);

        private static Texture2D MakeTexture(BlueprintThumbnail thumbnail)
        {
            int size = thumbnail.Size;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Schemheim blueprint thumbnail",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                byte value = thumbnail.Cells[i];
                pixels[i] = value == 0 ? Empty : Color32.Lerp(Low, High, (value - BlueprintThumbnail.Lowest) / (255f - BlueprintThumbnail.Lowest));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        public void Dispose() => textures.Clear();
    }
}

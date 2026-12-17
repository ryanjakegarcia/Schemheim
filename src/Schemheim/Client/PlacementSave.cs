using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace PlanBuild.Client
{
    // Only local planning data is saved. Real pieces are always rediscovered from the world.
    internal sealed class PlacementSave
    {
        public int Version { get; set; }
        public string Name { get; set; }
        public string[] Blueprint { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public float Yaw { get; set; }
        public float LayerHeight { get; set; }
        public int? Layer { get; set; }
        // Absent in older saves, which read as Single with no range end.
        public int LayerMode { get; set; }
        public int? LayerEnd { get; set; }
        public bool PreviewOnly { get; set; }
        // Absent in older saves, which must stay enabled.
        public bool Disabled { get; set; }
        // Absent in older saves, which stay movable.
        public bool Locked { get; set; }
        // Absent in older saves. Only names copies: the saved blueprint is already the mirrored one.
        public bool Mirrored { get; set; }
        public string[] CheckedMaterials { get; set; }

        public bool IsValid() => Version == 1 && !string.IsNullOrWhiteSpace(Name) && Name.Length <= 512 &&
            Blueprint != null && Blueprint.Length > 0 &&
            Blueprint.Length <= BlueprintDocument.MaxSerializedLines &&
            Blueprint.All(line => line != null) && new[] { X, Y, Z, Yaw, LayerHeight }.All(Finite) &&
            LayerHeight >= 0.5f && LayerHeight <= 4f && LayerMode >= 0 && LayerMode <= 3 && CheckedMaterials != null && CheckedMaterials.Length <= 10000 &&
            CheckedMaterials.All(name => !string.IsNullOrWhiteSpace(name) && name.Length <= 512);

        private static bool Finite(float value) => Numbers.Finite(value);
    }

    internal static class PlacementStore
    {
        public const int MaxParked = 20;

        public static string PathFor(string directory, long world, long player) =>
            Path.Combine(directory, $"{world}-{player}.json");

        // Placements set aside by loading another blueprint: <world>-<player>-parked-<n>.json.
        public static string ParkedPath(string directory, long world, long player, int number) =>
            Path.Combine(directory, $"{world}-{player}-parked-{number}.json");

        // Newest first. Files that do not follow the naming pattern are ignored.
        public static string[] ParkedPaths(string directory, long world, long player)
        {
            try
            {
                if (!Directory.Exists(directory)) return Array.Empty<string>();
                return Directory.GetFiles(directory, $"{world}-{player}-parked-*.json")
                    .Select(path => (path, number: ParkedNumber(path, world, player)))
                    .Where(entry => entry.number > 0)
                    .OrderByDescending(entry => entry.number)
                    .Select(entry => entry.path)
                    .ToArray();
            }
            catch (Exception ex) when (Expected(ex)) { return Array.Empty<string>(); }
        }

        // Room for one more parked placement; freeing counts files about to be removed, such as the one being resumed.
        public static bool CanPark(string directory, long world, long player, int freeing, out string error)
        {
            error = string.Empty;
            if (ParkedPaths(directory, world, player).Length - freeing < MaxParked) return true;
            error = $"{MaxParked} placements are already parked in this world. Resume or delete one in Blueprints first.";
            return false;
        }

        public static string NextParkedPath(string directory, long world, long player)
        {
            int highest = ParkedPaths(directory, world, player).Select(path => ParkedNumber(path, world, player))
                .DefaultIfEmpty(0).Max();
            return ParkedPath(directory, world, player, highest + 1);
        }

        public static int ParkedNumber(string path, long world, long player)
        {
            string name = Path.GetFileName(path);
            string prefix = $"{world}-{player}-parked-";
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal)) return 0;
            string digits = name.Substring(prefix.Length, name.Length - prefix.Length - 5);
            return digits.Length > 0 && digits.Length <= 9 && digits.All(c => c >= '0' && c <= '9') &&
                int.TryParse(digits, out int number) ? number : 0;
        }

        public static bool TryRead(string path, out PlacementSave save, out string error)
        {
            save = null;
            error = string.Empty;
            try
            {
                if (!File.Exists(path)) return false;
                if (new FileInfo(path).Length > 8 * 1024 * 1024)
                { error = "Saved hologram exceeds 8 MB. Load a smaller blueprint manually; the save was preserved."; return false; }
                var parsed = SimpleJson.SimpleJson.DeserializeObject<PlacementSave>(File.ReadAllText(path));
                if (parsed == null || !parsed.IsValid() ||
                    !BlueprintDocument.TryParse(parsed.Name, parsed.Blueprint, false, out _, out _))
                { error = "Saved hologram is invalid or uses an unsupported format. Load a blueprint manually; the save was preserved."; return false; }
                save = parsed;
                return true;
            }
            catch (Exception ex) when (Expected(ex))
            {
                error = $"Cannot restore the hologram: {ex.Message} The save was preserved. Load a blueprint manually or check the placement file.";
                return false;
            }
        }

        public static bool TryWrite(string path, PlacementSave save, out string error)
        {
            error = string.Empty;
            if (!save.IsValid()) { error = "The hologram could not be saved because its planning data is invalid."; return false; }
            string pending = path + ".tmp";
            try
            {
                string json = SimpleJson.SimpleJson.SerializeObject(save);
                if (System.Text.Encoding.UTF8.GetByteCount(json) > 8 * 1024 * 1024)
                { error = "This hologram is too large to save. Reduce the blueprint size before leaving the world."; return false; }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var stream = new FileStream(pending, FileMode.Create, FileAccess.Write))
                {
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(json);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(pending, path, null);
                else File.Move(pending, path);
                return true;
            }
            catch (Exception ex) when (Expected(ex))
            {
                try { File.Delete(pending); }
                catch (Exception cleanup) when (Expected(cleanup)) { }
                error = $"Cannot save hologram to {path}: {ex.Message} The previous save is preserved. Check disk space and permissions before leaving.";
                return false;
            }
        }

        public static bool TryClear(string path, out string error)
        {
            error = string.Empty;
            try { File.Delete(path); return true; }
            catch (Exception ex) when (Expected(ex))
            { error = $"Cannot remove the saved hologram: {ex.Message} It may return when you reconnect. Check permissions for {path}."; return false; }
        }

        // A save that could not be restored is renamed out of the way, so the next placement does not
        // write over it: <world>-<player>-unrestored-<n>.json, which nothing reads back.
        public static bool TrySetAside(string path, out string movedTo, out string error)
        {
            movedTo = null;
            error = string.Empty;
            try
            {
                if (!File.Exists(path)) return true;
                string stem = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + "-unrestored");
                string candidate = stem + ".json";
                for (int n = 2; File.Exists(candidate); n++) candidate = $"{stem}-{n}.json";
                File.Move(path, candidate);
                movedTo = candidate;
                return true;
            }
            catch (Exception ex) when (Expected(ex))
            { error = $"Cannot set the unrestored hologram aside: {ex.Message} Loading another blueprint will replace it."; return false; }
        }

        private static bool Expected(Exception ex) => ex is IOException || ex is UnauthorizedAccessException ||
            ex is ArgumentException || ex is SerializationException || ex is InvalidCastException || ex is FormatException ||
            ex is OverflowException || ex is NotSupportedException;
    }
}

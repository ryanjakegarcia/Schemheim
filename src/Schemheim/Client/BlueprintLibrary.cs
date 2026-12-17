using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PlanBuild.Blueprints;

namespace PlanBuild.Client
{
    internal static class BlueprintLibrary
    {
        public static bool TryList(string directory, out string[] files, out string error)
        {
            files = Array.Empty<string>();
            error = string.Empty;
            try
            {
                Directory.CreateDirectory(directory);
                var found = new List<string>();
                int unreadable = 0;
                Collect(directory, 0, found, ref unreadable);
                files = found.Where(x => Path.GetExtension(x).Equals(".blueprint", StringComparison.OrdinalIgnoreCase) ||
                                         Path.GetExtension(x).Equals(".vbuild", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
                if (unreadable > 0)
                    error = $"{unreadable} {(unreadable == 1 ? "folder" : "folders")} in {directory} could not be read and {(unreadable == 1 ? "was" : "were")} skipped. Check their permissions.";
                return true;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                error = $"Cannot list blueprints in {directory}: {ex.Message} Check the directory setting and permissions.";
                return false;
            }
        }

        // Walks the folders itself: SearchOption.AllDirectories gives up on the first folder it cannot read,
        // which emptied the whole list. Unreadable subfolders are counted and skipped; the top folder's
        // own errors still fail the listing. The depth cap stops symlink loops.
        private const int MaxDepth = 32;

        private static void Collect(string folder, int depth, List<string> found, ref int unreadable)
        {
            string[] files, folders;
            try
            {
                files = Directory.GetFiles(folder);
                folders = Directory.GetDirectories(folder);
            }
            catch (Exception ex) when (depth > 0 && (IsFileError(ex) || ex is System.Security.SecurityException))
            {
                unreadable++;
                return;
            }
            found.AddRange(files);
            if (depth >= MaxDepth) return;
            foreach (string sub in folders) Collect(sub, depth + 1, found, ref unreadable);
        }

        public static bool TryLoad(string path, out BlueprintDocument document, out string error)
        {
            document = null;
            error = string.Empty;
            try
            {
                if (new FileInfo(path).Length > 8 * 1024 * 1024)
                {
                    error = "Blueprint exceeds 8 MB. Split it into smaller files before loading.";
                    return false;
                }
                return BlueprintDocument.TryParse(Path.GetFileNameWithoutExtension(path), File.ReadLines(path),
                    Path.GetExtension(path).Equals(".vbuild", StringComparison.OrdinalIgnoreCase), out document, out error);
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                error = $"Cannot load {Path.GetFileName(path)}: {ex.Message} Check the file and try again.";
                return false;
            }
        }

        // Checks a capture request before the world is scanned, so a bad name or box writes nothing.
        public static bool TryValidateCapture(string name, CaptureBounds bounds, out string trimmed, out string error)
        {
            error = string.Empty;
            trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length == 0 || trimmed.Length > 80 || trimmed.Any(c => !char.IsLetterOrDigit(c) && c != ' ' && c != '_' && c != '-'))
            {
                error = "Use a name of 1 to 80 letters, numbers, spaces, underscores or hyphens.";
                return false;
            }
            if (bounds == null || !bounds.HasVolume)
            {
                error = "Select two corners with width, height and depth. Use Alt + wheel to raise the upper corner.";
                return false;
            }
            return true;
        }

        public static bool TryWriteCapture(string directory, string name, IReadOnlyList<PieceEntry> pieces, out string error)
        {
            error = string.Empty;
            if (pieces.Count == 0 || pieces.Count > BlueprintDocument.MaxPieces)
            {
                error = $"Found {pieces.Count} pieces. Adjust the box to contain 1 to {BlueprintDocument.MaxPieces} loaded, player-built pieces.";
                return false;
            }
            try
            {
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, name + ".blueprint");
                // CreateNew preserves existing blueprints, including when names differ only by case on Windows.
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                    WriteOrRemove(stream, path, new BlueprintDocument(name, pieces).Serialize());
                return true;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                error = $"Cannot save {name}: {ex.Message} Existing files were not overwritten. Choose a new name or check directory permissions.";
                return false;
            }
        }

        // A listed file as the player knows it: its path under the blueprint folder, without the extension,
        // with "/" between folders, so files of the same name in different subfolders stay apart.
        public static string DisplayName(string directory, string file)
        {
            string plain = Path.GetFileNameWithoutExtension(file);
            if (plain.Length == 0) plain = Path.GetFileName(file);
            try
            {
                // Compare folders only: GetFullPath on Windows would drop trailing dots and spaces from the name.
                string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string parent = Path.GetFullPath(Path.GetDirectoryName(file) ?? string.Empty)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!parent.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return plain;
                string folders = parent.Substring(root.Length).Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');
                return folders + plain;
            }
            catch (Exception ex) when (IsFileError(ex)) { return plain; }
        }

        public const int MaxCopies = 99;

        // A file name built from a blueprint's own name: letters, digits, spaces, underscores and hyphens.
        public static string SafeName(string name)
        {
            var kept = new string((name ?? string.Empty).Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : ' ').ToArray());
            string collapsed = string.Join(" ", kept.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            if (collapsed.Length > 64) collapsed = collapsed.Substring(0, 64).TrimEnd();
            return collapsed.Length == 0 ? "Blueprint" : collapsed;
        }

        // Save the document as "<name> <suffix>.blueprint", numbering it when that name is taken. Never overwrites.
        public static bool TryWriteCopy(string directory, BlueprintDocument document, string suffix, out string name, out string error)
        {
            name = null;
            error = string.Empty;
            string stem = SafeName(document.Name) + " " + SafeName(suffix);
            try
            {
                Directory.CreateDirectory(directory);
                for (int number = 1; number <= MaxCopies; number++)
                {
                    string candidate = number == 1 ? stem : $"{stem} {number}";
                    string path = Path.Combine(directory, candidate + ".blueprint");
                    if (File.Exists(path)) continue;
                    FileStream stream;
                    // Another save took the name between the check and the create: try the next number.
                    try { stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write); }
                    catch (IOException) when (File.Exists(path)) { continue; }
                    using (stream) WriteOrRemove(stream, path, document.With(candidate, document.Pieces, document.SnapPoints).Serialize());
                    name = candidate;
                    return true;
                }
                error = $"{MaxCopies} copies named \"{stem}\" already exist. Rename or remove some in the blueprint folder.";
                return false;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                error = $"Cannot save a copy of {document.Name}: {ex.Message} Existing files were not overwritten. Check directory permissions.";
                return false;
            }
        }

        // StreamWriter's defaults (UTF-8 without a byte order mark, the platform's line end), as before.
        private static void WriteOrRemove(FileStream stream, string path, IEnumerable<string> lines) =>
            NewFile.WriteLinesOrRemove(stream, path, lines, new System.Text.UTF8Encoding(false), Environment.NewLine);

        private static bool IsFileError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException ||
            ex is ArgumentException || ex is NotSupportedException;
    }
}

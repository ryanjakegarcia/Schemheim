using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PlanBuild.Blueprints;

namespace PlanBuild.Client
{
    internal enum ExportFormat { BuildShare, InfinityHammer }

    // Writes a loaded blueprint in the formats other building mods read. Both formats are described in
    // Expand World Data's docs/blueprints.md (github.com/JereKuusela/valheim-expand_world_data):
    // .vbuild rows are "name rotX rotY rotZ rotW posX posY posZ [data chance]", and Infinity Hammer
    // .blueprint rows are "name;unused;posX;posY;posZ;rotX;rotY;rotZ;rotW;info;scaleX;scaleY;scaleZ;data;chance"
    // under #Name, #Creator, #Description, #Category, #Center, #SnapPoints and #Pieces headers.
    // Every file written here reads back through BlueprintDocument.TryParse.
    internal static class BlueprintExport
    {
        public sealed class Result
        {
            public IReadOnlyList<string> Lines { get; }
            // What the format cannot hold, as short phrases such as "3 snap points".
            public IReadOnlyList<string> Dropped { get; }
            public int Exported { get; }

            public Result(IReadOnlyList<string> lines, IReadOnlyList<string> dropped, int exported)
            {
                Lines = lines;
                Dropped = dropped;
                Exported = exported;
            }
        }

        public static string Extension(ExportFormat format) => format == ExportFormat.BuildShare ? ".vbuild" : ".blueprint";

        public static string Label(ExportFormat format) => format == ExportFormat.BuildShare ? "BuildShare .vbuild" : "Infinity Hammer .blueprint";

        public static ExportFormat Next(ExportFormat format) =>
            format == ExportFormat.BuildShare ? ExportFormat.InfinityHammer : ExportFormat.BuildShare;

        public static Result Serialize(BlueprintDocument document, ExportFormat format) =>
            format == ExportFormat.BuildShare ? VBuild(document) : InfinityHammer(document);

        // BuildShare keeps only names and transforms: no headers, snap points, scale or piece text.
        public static Result VBuild(BlueprintDocument document)
        {
            var lines = new List<string>();
            int skipped = 0, scaled = 0, withInfo = 0;
            foreach (var piece in document.Pieces)
            {
                // Spaces separate the fields, so a name with whitespace cannot be written.
                if (!WritableName(piece.name) || piece.name.Any(char.IsWhiteSpace)) { skipped++; continue; }
                if (piece.scaleX != 1 || piece.scaleY != 1 || piece.scaleZ != 1) scaled++;
                if (!string.IsNullOrEmpty(piece.additionalInfo)) withInfo++;
                lines.Add(string.Join(" ", piece.name,
                    Number(piece.rotX), Number(piece.rotY), Number(piece.rotZ), Number(piece.rotW),
                    Number(piece.posX), Number(piece.posY), Number(piece.posZ)));
            }
            var dropped = new List<string>();
            Count(dropped, document.SnapPoints.Count, "snap point");
            Count(dropped, scaled, "piece scale", "piece scales");
            Count(dropped, withInfo, "piece text (signs, items)", "piece texts (signs, items)");
            var metadata = new List<string>();
            if (document.Creator.Length > 0) metadata.Add("creator");
            if (document.Description.Length > 0) metadata.Add("description");
            if (document.Category.Length > 0) metadata.Add("category");
            if (metadata.Count > 0) dropped.Add(string.Join(", ", metadata));
            Common(document, dropped, skipped);
            return new Result(lines, dropped, lines.Count);
        }

        public static Result InfinityHammer(BlueprintDocument document)
        {
            var lines = new List<string> { "#Name:" + OneLine(document.Name) };
            var dropped = new List<string>();
            if (document.Creator.Length > 0) lines.Add("#Creator:" + document.Creator);
            if (document.Description.Length > 0)
            {
                // Infinity Hammer reads the description as one plain line.
                string description = OneLine(document.Description);
                if (description != document.Description) dropped.Add("line breaks in the description");
                // TryParse decodes a quote-wrapped description as JSON, so such text is written as JSON to read back as written.
                // PROPOSED: Schemheim's round trip wins; Infinity Hammer shows such a description with its escapes.
                if (description.Length >= 2 && description[0] == '"' && description[description.Length - 1] == '"')
                {
                    description = SimpleJson.SimpleJson.SerializeObject(description);
                    dropped.Add("plain quotes around the description (written escaped)");
                }
                lines.Add("#Description:" + description);
            }
            if (document.Category.Length > 0) lines.Add("#Category:" + document.Category);
            // The center piece marks the origin, so the building keeps its position relative to it.
            lines.Add("#Center:" + BlueprintDocument.CenterMarker);
            if (document.SnapPoints.Count > 0)
            {
                lines.Add("#SnapPoints");
                foreach (var point in document.SnapPoints)
                    lines.Add(string.Join(";", Number(point.Position.x), Number(point.Position.y), Number(point.Position.z)));
            }
            lines.Add("#Pieces");
            lines.Add(BlueprintDocument.CenterMarker + ";;0;0;0;0;0;0;1;;1;1;1;");
            int skipped = 0, exported = 0;
            foreach (var piece in document.Pieces)
            {
                if (!WritableName(piece.name) || piece.name.IndexOf(';') >= 0) { skipped++; continue; }
                string category = (piece.category ?? string.Empty).Replace(";", "").Replace("\r", "").Replace("\n", "");
                lines.Add(string.Join(";", piece.name, category,
                    Number(piece.posX), Number(piece.posY), Number(piece.posZ),
                    Number(piece.rotX), Number(piece.rotY), Number(piece.rotZ), Number(piece.rotW),
                    Info(piece.additionalInfo),
                    Number(piece.scaleX), Number(piece.scaleY), Number(piece.scaleZ)) + ";");
                exported++;
            }
            Common(document, dropped, skipped);
            return new Result(lines, dropped, exported);
        }

        // "Dock.vbuild", then "Dock 2.vbuild" and so on, like BlueprintLibrary.TryWriteCopy. Never overwrites.
        public static bool TryWrite(string directory, string blueprintName, ExportFormat format, IEnumerable<string> lines,
            out string path, out string error)
        {
            path = null;
            error = string.Empty;
            string stem = BlueprintLibrary.SafeName(blueprintName), extension = Extension(format);
            try
            {
                Directory.CreateDirectory(directory);
                for (int number = 1; number <= BlueprintLibrary.MaxCopies; number++)
                {
                    string candidate = Path.Combine(directory, (number == 1 ? stem : $"{stem} {number}") + extension);
                    if (File.Exists(candidate)) continue;
                    FileStream stream;
                    // Another export took the name between the check and the create: try the next number.
                    try { stream = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write); }
                    catch (IOException) when (File.Exists(candidate)) { continue; }
                    using (stream) WriteOrRemove(stream, candidate, lines);
                    path = candidate;
                    return true;
                }
                error = $"{BlueprintLibrary.MaxCopies} exports named \"{stem}{extension}\" already exist. Remove old files from {directory}.";
                return false;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException)
            {
                error = $"Cannot export {blueprintName} to {directory}: {ex.Message} Existing files were not overwritten. Check disk space and permissions.";
                return false;
            }
        }

        // One status line: where the file went and what the format left out.
        public static string Describe(Result result, ExportFormat format, string path)
        {
            string text = $"Exported {result.Exported} pieces as {Label(format)} to {path}.";
            return result.Dropped.Count == 0 ? text : text + " Not in this format: " + string.Join("; ", result.Dropped) + ".";
        }

        private static void Common(BlueprintDocument document, List<string> dropped, int skipped)
        {
            Count(dropped, skipped, "piece with a name the format cannot hold", "pieces with names the format cannot hold");
            if (document.TerrainRows > 0) dropped.Add("the terrain section");
        }

        private static void Count(List<string> dropped, int count, string one, string many = null)
        {
            if (count > 0) dropped.Add(count == 1 ? "1 " + one : $"{count} {many ?? one + "s"}");
        }

        // A row starting with '#' would read as a header, and line breaks would split the row.
        private static bool WritableName(string name) =>
            !string.IsNullOrWhiteSpace(name) && name[0] != '#' && !name.Any(char.IsControl);

        // Plain text, as Infinity Hammer writes it. Text that would not read back as written (line breaks,
        // a leading quote, or "null") is written as a JSON string, which TryParse decodes.
        private static string Info(string info)
        {
            if (string.IsNullOrEmpty(info)) return string.Empty;
            info = info.Replace(";", "");
            bool plain = info[0] != '"' && info != "null" && !info.Any(char.IsControl) && info.Trim() == info;
            return plain ? info : SimpleJson.SimpleJson.SerializeObject(info);
        }

        private static string OneLine(string text) =>
            string.Join(" ", (text ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim())).Trim();

        // Shortest text that reads back to the same float, in invariant notation.
        internal static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static void WriteOrRemove(FileStream stream, string path, IEnumerable<string> lines)
        {
            try
            {
                // UTF-8 without a byte order mark and with "\n" line ends, as the other mods write them.
                var writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\n" };
                foreach (string line in lines) writer.WriteLine(line);
                writer.Flush();
            }
            catch
            {
                stream.Dispose();
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                throw;
            }
        }
    }
}

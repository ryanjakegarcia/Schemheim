using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PlanBuild.Client
{
    // Writes the Materials tab as a CSV file, like Litematica's material list export, so a shopping
    // list can be shared or kept beside the game. Display names are localized by the caller.
    internal static class MaterialExport
    {
        public const string Header = "Material,Need,Bag,Chests,Gather,Checked";

        public static string Csv(IEnumerable<KeyValuePair<string, MaterialChecklist.Row>> rows)
        {
            var text = new StringBuilder(Header).Append('\n');
            foreach (var pair in rows)
            {
                var row = pair.Value;
                text.Append(Field(pair.Key)).Append(',')
                    .Append(Number(row.Required)).Append(',')
                    .Append(Number(row.Carried)).Append(',')
                    .Append(Number(row.Stored)).Append(',')
                    .Append(Number(row.Missing)).Append(',')
                    .Append(row.Checked ? "yes" : "no").Append('\n');
            }
            return text.ToString();
        }

        // PROPOSED: a separate per-layer CSV, one row per layer and material, rather than a Layer column
        // in the main export: bag and chest counts are shared by every layer, so only Need splits.
        public const string LayerHeader = "Layer,Range,Pieces,Material,Need";

        public static string LayerCsv(IEnumerable<ShoppingList.LayerTotals> layers)
        {
            var text = new StringBuilder(LayerHeader).Append('\n');
            foreach (var layer in layers ?? Enumerable.Empty<ShoppingList.LayerTotals>())
            {
                if (layer == null) continue;
                string prefix = Number(layer.Layer) + "," + Field(layer.Range) + "," + Number(layer.Pieces) + ",";
                if (layer.Materials.Count == 0) text.Append(prefix).Append(",0\n");
                foreach (var material in layer.Materials)
                    text.Append(prefix).Append(Field(material.Key)).Append(',').Append(Number(material.Value)).Append('\n');
            }
            return text.ToString();
        }

        // RFC 4180 quoting, plus a leading apostrophe on text a spreadsheet would run as a formula.
        public static string Field(string value)
        {
            value ??= string.Empty;
            if (value.Length > 0 && "=+-@\t\r".IndexOf(value[0]) >= 0) value = "'" + value;
            return value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
        }

        private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

        public static string FileName(string blueprint, bool selectedLayer, DateTime time, bool byLayer = false)
        {
            var invalid = new HashSet<char>(Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }));
            string safe = new string((blueprint ?? string.Empty).Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim(' ', '.');
            if (safe.Length == 0) safe = "blueprint";
            if (safe.Length > 80) safe = safe.Substring(0, 80);
            string kind = byLayer ? (selectedLayer ? "shown-by-layer" : "by-layer") : (selectedLayer ? "layer" : "materials");
            return $"{safe}-{kind}-{time.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.csv";
        }

        // Never overwrites: a second export in the same second gets a numbered name.
        public static bool TryWrite(string directory, string fileName, string content, out string path, out string error)
        {
            path = null;
            error = string.Empty;
            try
            {
                Directory.CreateDirectory(directory);
                string stem = Path.GetFileNameWithoutExtension(fileName), extension = Path.GetExtension(fileName);
                string candidate = Path.Combine(directory, fileName);
                for (int copy = 2; File.Exists(candidate); copy++)
                {
                    if (copy > 999) { error = "Too many exports with this name. Remove old files from the exports folder."; return false; }
                    candidate = Path.Combine(directory, $"{stem}-{copy}{extension}");
                }
                byte[] bytes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(content)).ToArray();
                using (var stream = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write))
                    NewFile.WriteOrRemove(stream, s => s.Write(bytes, 0, bytes.Length), () => File.Delete(candidate));
                path = candidate;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is NotSupportedException || ex is System.Security.SecurityException)
            {
                error = $"Cannot export materials to {directory}: {ex.Message} Check disk space and permissions.";
                return false;
            }
        }
    }
}

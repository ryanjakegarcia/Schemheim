using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PlanBuild.Client
{
    // What the Blueprints tab says about one blueprint: its size, piece and snap point counts, piece types,
    // header metadata and how many pieces this game cannot show. Pure, so it runs in tests and off the game.
    internal sealed class BlueprintDetails
    {
        // Longest display line; longer text ends in "...".
        public const int DefaultLineLength = 96;
        private const string Ellipsis = "...";

        // Width (x), depth (z) and height (y) in metres. Piece sizes are not known outside the game, so each axis
        // is the spread of piece positions plus 1 m, roughly one piece: a single piece reads as 1 x 1 x 1 m.
        // Axis-aligned in blueprint space. Zero for a blueprint with no pieces at finite positions.
        public float Width { get; }
        public float Depth { get; }
        public float Height { get; }
        public int Pieces { get; }
        public int SnapPoints { get; }
        // Distinct piece names with their counts, most frequent first, then by name.
        public IReadOnlyList<KeyValuePair<string, int>> PieceTypes { get; }
        public string Creator { get; }
        public string Description { get; }
        public string Category { get; }
        // Same for two blueprints with the same pieces in the same places, whatever their order in the file, where
        // the blueprint sits in the world or what the file is called; 0 for a blueprint with no pieces.
        public ulong Fingerprint { get; private set; }
        // Whether the unavailable count below has been worked out (false until the game's piece list exists).
        public bool Checked { get; private set; }
        public int UnavailablePieces { get; private set; }
        public int UnavailableTypes { get; private set; }
        public string UnavailableSummary { get; private set; } = string.Empty;

        private BlueprintDetails(float width, float depth, float height, int pieces, int snapPoints,
            IReadOnlyList<KeyValuePair<string, int>> types, string creator, string description, string category)
        {
            Width = width;
            Depth = depth;
            Height = height;
            Pieces = pieces;
            SnapPoints = snapPoints;
            PieceTypes = types;
            Creator = creator ?? string.Empty;
            Description = description ?? string.Empty;
            Category = category ?? string.Empty;
        }

        // known says whether the game has a piece; null when that cannot be asked yet (the main menu).
        public static BlueprintDetails From(BlueprintDocument document, Func<string, bool> known = null)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            var pieces = document.Pieces ?? Array.Empty<PlanBuild.Blueprints.PieceEntry>();
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            bool any = false;
            foreach (var piece in pieces)
            {
                if (piece == null || !Numbers.Finite(piece.posX) || !Numbers.Finite(piece.posY) || !Numbers.Finite(piece.posZ)) continue;
                any = true;
                minX = Math.Min(minX, piece.posX); maxX = Math.Max(maxX, piece.posX);
                minY = Math.Min(minY, piece.posY); maxY = Math.Max(maxY, piece.posY);
                minZ = Math.Min(minZ, piece.posZ); maxZ = Math.Max(maxZ, piece.posZ);
            }
            float Extent(float min, float max) => any ? max - min + 1f : 0f;
            var details = new BlueprintDetails(Extent(minX, maxX), Extent(minZ, maxZ), Extent(minY, maxY),
                pieces.Count(piece => piece != null), document.SnapPoints?.Count ?? 0,
                MissingPieces.Count(pieces.Where(piece => piece != null).Select(piece => piece.name)),
                document.Creator, document.Description, document.Category);
            details.Fingerprint = FingerprintOf(pieces);
            details.Recheck(known);
            return details;
        }

        // Each piece as name, position from the lowest corner in centimetres and rotation in thousandths (q and -q
        // are the same rotation, so the sign is fixed first), sorted, then hashed with 64-bit FNV-1a.
        // Scale, the info text and the category are left out: copies made by other tools change them freely.
        internal static ulong FingerprintOf(IEnumerable<PlanBuild.Blueprints.PieceEntry> pieces)
        {
            var list = (pieces ?? Enumerable.Empty<PlanBuild.Blueprints.PieceEntry>())
                .Where(piece => piece != null && Numbers.Finite(piece.posX) && Numbers.Finite(piece.posY) && Numbers.Finite(piece.posZ))
                .ToList();
            if (list.Count == 0) return 0;
            float minX = list.Min(piece => piece.posX), minY = list.Min(piece => piece.posY), minZ = list.Min(piece => piece.posZ);
            long Cm(float value) => (long)Math.Round(value * 100.0);
            long Milli(float value) => Numbers.Finite(value) ? (long)Math.Round(value * 1000.0) : 0;
            var lines = new List<string>(list.Count);
            foreach (var piece in list)
            {
                float x = piece.rotX, y = piece.rotY, z = piece.rotZ, w = piece.rotW;
                float first = w != 0 ? w : z != 0 ? z : y != 0 ? y : x;
                if (first < 0) { x = -x; y = -y; z = -z; w = -w; }
                lines.Add(string.Join("|", piece.name ?? string.Empty,
                    Cm(piece.posX - minX), Cm(piece.posY - minY), Cm(piece.posZ - minZ),
                    Milli(x), Milli(y), Milli(z), Milli(w)));
            }
            lines.Sort(StringComparer.Ordinal);
            ulong hash = 14695981039346656037UL;
            foreach (string line in lines)
            {
                foreach (char c in line + "\n")
                {
                    hash ^= c;
                    hash *= 1099511628211UL;
                }
            }
            return hash == 0 ? 1 : hash;
        }

        // Works the unavailable count out again, for example once the game's piece list has loaded.
        // A null known leaves it unchecked.
        public void Recheck(Func<string, bool> known)
        {
            if (known == null)
            {
                Checked = false;
                UnavailablePieces = UnavailableTypes = 0;
                UnavailableSummary = string.Empty;
                return;
            }
            var check = MissingPieces.Check(PieceTypes.SelectMany(type => Enumerable.Repeat(type.Key, type.Value)), known);
            Checked = true;
            UnavailablePieces = check.UnknownPieces;
            UnavailableTypes = check.Unknown.Count;
            UnavailableSummary = MissingPieces.Summary(check.Unknown.SelectMany(type => Enumerable.Repeat(type.Key, type.Value)));
        }

        // "12.5 x 8 x 4 m".
        public string Size => string.Format(CultureInfo.InvariantCulture, "{0:0.#} x {1:0.#} x {2:0.#} m", Width, Depth, Height);

        // The short line under a row's name: "12.5 x 8 x 4 m, 240 pieces".
        public string RowLine => Pieces == 0 ? "No pieces" : $"{Size}, {Plural(Pieces, "piece")}";

        // The row badge: "3 unavailable", empty when every piece is known or the check has not run.
        public string Badge => Checked && UnavailablePieces > 0
            ? UnavailablePieces.ToString(CultureInfo.InvariantCulture) + " unavailable" : string.Empty;

        // Display lines, each at most maxLength characters: the size and counts, then creator, category and
        // description when the file has them, then the unavailable pieces when there are any.
        public IReadOnlyList<string> Lines(int maxLength = DefaultLineLength)
        {
            maxLength = Math.Max(Ellipsis.Length + 1, maxLength);
            var lines = new List<string>();
            string counts = Pieces == 0 ? "No pieces"
                : $"{Size} | {Plural(Pieces, "piece")}, {Plural(PieceTypes.Count, "type")}";
            if (SnapPoints > 0) counts += $" | {Plural(SnapPoints, "snap point")}";
            lines.Add(Truncate(counts, maxLength));
            var about = new List<string>();
            if (Creator.Length > 0) about.Add("By " + Creator);
            if (Category.Length > 0) about.Add("Category: " + Category);
            string description = OneLine(Description);
            if (description.Length > 0) about.Add(description);
            if (about.Count > 0) lines.Add(Truncate(string.Join(" | ", about), maxLength));
            if (Checked && UnavailablePieces > 0)
                lines.Add(Truncate($"{Plural(UnavailablePieces, "piece")} unavailable: {UnavailableSummary}", maxLength));
            return lines;
        }

        // Whitespace runs, line breaks included, become single spaces.
        internal static string OneLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            var builder = new StringBuilder(text.Length);
            bool space = false;
            foreach (char c in text.Trim())
            {
                if (char.IsWhiteSpace(c)) { space = true; continue; }
                if (space) builder.Append(' ');
                space = false;
                builder.Append(c);
            }
            return builder.ToString();
        }

        internal static string Truncate(string text, int maxLength)
        {
            if (text == null) return string.Empty;
            if (text.Length <= maxLength) return text;
            int cut = Math.Max(0, maxLength - Ellipsis.Length);
            // Do not split a surrogate pair.
            if (cut > 0 && char.IsHighSurrogate(text[cut - 1])) cut--;
            return text.Substring(0, cut).TrimEnd() + Ellipsis;
        }

        private static string Plural(int count, string noun) =>
            count.ToString(CultureInfo.InvariantCulture) + " " + noun + (count == 1 ? "" : "s");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using PlanBuild.Blueprints;

namespace PlanBuild.Client
{
    // A blueprint file in memory. Reads PlanBuild .blueprint files (both piece line versions, with the
    // Infinity Hammer / Expand World extensions) and BuildShare .vbuild files; writes the PlanBuild format.
    internal sealed class BlueprintDocument
    {
        public const int MaxPieces = 10000;
        public const int MaxSnapPoints = 10000;
        // Raw terrain sections kept for copies, headers included. A file with more is still loaded, but its
        // terrain is not kept, so copies and saved placements leave it out (TerrainKept is false).
        public const int MaxTerrainLines = 10000;
        public const int MaxTerrainChars = 1024 * 1024;
        // Raw sections under unknown headers, kept for copies on the same terms as terrain.
        public const int MaxUnknownLines = 10000;
        public const int MaxUnknownChars = 1024 * 1024;
        // Serialize writes at most #Name, #Creator, #Description, #Category, #SnapPoints and #Pieces besides the rows
        // and the kept terrain lines.
        public const int MaxHeaderLines = 6;
        public const int MaxSerializedLines = MaxPieces + MaxSnapPoints + MaxHeaderLines + MaxTerrainLines + MaxUnknownLines;
        // PlanBuild's center marker. It marks the origin and is never built, so it is not loaded as a piece.
        public const string CenterMarker = "piece_bpcenterpoint";

        public string Name { get; }
        // Header metadata from PlanBuild files; empty when the file has none.
        public string Creator { get; }
        public string Description { get; }
        public string Category { get; }
        public IReadOnlyList<PieceEntry> Pieces { get; }
        public IReadOnlyList<SnapPointEntry> SnapPoints { get; }
        // Rows of terrain sections (#Terrain, #TerrainHeight, #TerrainPaint). Read but not applied.
        public int TerrainRows { get; }
        // Those sections as read, header lines included and in file order, written back after #Pieces.
        // Empty when the file has none, when they exceed the limits above, or after a mirror.
        public IReadOnlyList<string> TerrainLines { get; }
        // False when the file has terrain rows that copies and saved placements leave out.
        public bool TerrainKept => TerrainRows == 0 || TerrainLines.Count > 0;
        // Rows under headers Schemheim does not know (for example "#Floor2"). Skipped, and reported on load.
        public int SkippedRows { get; }
        // Those sections as read, each from its unknown header line, written back after the terrain so
        // copies round-trip sections newer than Schemheim (Infinity Hammer adds them). Empty when the file has
        // none, when they exceed the limits above, after a mirror, or when a skipped row has no header of its
        // own to keep it under (rows after metadata that ended a terrain block).
        public IReadOnlyList<string> UnknownLines { get; }
        // False when the file has skipped rows that copies and saved placements leave out.
        public bool UnknownKept => SkippedRows == 0 || UnknownLines.Count > 0;

        public BlueprintDocument(string name, IReadOnlyList<PieceEntry> pieces,
            IReadOnlyList<SnapPointEntry> snapPoints = null, string creator = null, string description = null,
            string category = null, int terrainRows = 0, int skippedRows = 0, IReadOnlyList<string> terrainLines = null,
            IReadOnlyList<string> unknownLines = null)
        {
            Name = name;
            Pieces = pieces;
            SnapPoints = snapPoints ?? Array.Empty<SnapPointEntry>();
            Creator = OneLine(creator);
            Description = (description ?? string.Empty).Trim();
            Category = OneLine(category);
            TerrainRows = Math.Max(0, terrainRows);
            TerrainLines = terrainLines ?? Array.Empty<string>();
            SkippedRows = Math.Max(0, skippedRows);
            UnknownLines = unknownLines ?? Array.Empty<string>();
        }

        // The same blueprint under another name or with changed pieces, keeping its metadata.
        public BlueprintDocument With(string name, IReadOnlyList<PieceEntry> pieces, IReadOnlyList<SnapPointEntry> snapPoints) =>
            new BlueprintDocument(name, pieces, snapPoints, Creator, Description, Category, TerrainRows, SkippedRows, TerrainLines,
                UnknownLines);

        // The same blueprint without its terrain lines or unknown sections. TerrainRows and SkippedRows still count
        // them, so TerrainKept and UnknownKept are false.
        public BlueprintDocument WithoutTerrain() =>
            new BlueprintDocument(Name, Pieces, SnapPoints, Creator, Description, Category, TerrainRows, SkippedRows);

        public static bool TryParse(string name, IEnumerable<string> lines, bool vbuild,
            out BlueprintDocument document, out string error)
        {
            document = null;
            error = string.Empty;
            var pieces = new List<PieceEntry>();
            var snapPoints = new List<SnapPointEntry>();
            var description = new List<string>();
            string creator = string.Empty, category = string.Empty;
            int terrainRows = 0, skippedRows = 0, terrainChars = 0;
            var terrain = new List<string>();
            bool terrainFits = true;
            var unknown = new List<string>();
            int unknownChars = 0;
            bool unknownFits = true, inUnknown = false;
            Section section = Section.Pieces;
            int lineNumber = 0;
            try
            {
                foreach (string raw in lines)
                {
                    lineNumber++;
                    string line = (raw ?? string.Empty).Trim().TrimStart('﻿').Trim();
                    if (line.Length == 0) continue;
                    if (line[0] == '#')
                    {
                        if (IsComment(line)) continue;
                        int colon = line.IndexOf(':');
                        string header = (colon < 0 ? line : line.Substring(0, colon)).Trim().ToLowerInvariant();
                        string value = colon < 0 ? string.Empty : line.Substring(colon + 1).Trim();
                        // Inside a plain description block, a line such as "#2 walls" is text, not a header;
                        // a known header or any "#Key:value" line ends the block.
                        if (section == Section.Description && !KnownHeaders.Contains(header) && !IsKeyValue(header, colon))
                        { description.Add(line); continue; }
                        section = ReadHeader(header, colon >= 0, value, section, ref name, ref creator, ref category, description);
                        if (section == Section.Terrain) KeepTerrain(raw ?? string.Empty, terrain, ref terrainChars, ref terrainFits);
                        // An unknown header opens a block kept from its header line; metadata inside it leaves it open.
                        if (section == Section.Skip && !KnownHeaders.Contains(header))
                        {
                            inUnknown = true;
                            Keep(raw ?? string.Empty, unknown, MaxUnknownLines, MaxUnknownChars, ref unknownChars, ref unknownFits);
                        }
                        else if (section != Section.Skip) inUnknown = false;
                        continue;
                    }
                    switch (section)
                    {
                        case Section.Skip:
                            skippedRows++;
                            if (inUnknown) Keep(raw ?? string.Empty, unknown, MaxUnknownLines, MaxUnknownChars, ref unknownChars, ref unknownFits);
                            else unknownFits = false;
                            continue;
                        case Section.Terrain:
                            terrainRows++;
                            KeepTerrain(raw ?? string.Empty, terrain, ref terrainChars, ref terrainFits);
                            continue;
                        case Section.Description:
                            description.Add(line);
                            continue;
                        case Section.SnapPoints:
                            if (!SnapPointEntry.TryParse(line, out var snapPoint))
                            {
                                error = $"Invalid snap point on line {lineNumber}: expected x;y;z. Fix the file and reload it.";
                                return false;
                            }
                            snapPoints.Add(snapPoint);
                            if (snapPoints.Count > MaxSnapPoints)
                            {
                                error = $"Blueprint exceeds the {MaxSnapPoints} snap point limit. Remove extra snap points and reload it.";
                                return false;
                            }
                            continue;
                    }

                    var entry = vbuild ? PieceEntry.FromVBuild(line) : PieceEntry.FromBlueprint(line);
                    if (string.IsNullOrWhiteSpace(entry.name) || !ValidTransform(entry))
                    {
                        error = $"Invalid piece transform on line {lineNumber}. Fix the file and reload it.";
                        return false;
                    }
                    if (entry.name.Equals(CenterMarker, StringComparison.OrdinalIgnoreCase)) continue;
                    pieces.Add(entry);
                    if (pieces.Count > MaxPieces)
                    {
                        error = $"Blueprint exceeds the {MaxPieces} piece limit. Split it into smaller blueprints.";
                        return false;
                    }
                }
            }
            catch (Exception ex) when (ex is FormatException || ex is IndexOutOfRangeException || ex is OverflowException)
            {
                error = $"Cannot read piece on line {lineNumber}: {ex.Message} Fix the file and reload it.";
                return false;
            }
            if (pieces.Count == 0)
            {
                error = skippedRows > 0
                    ? $"This file has no building pieces Schemheim can read: {skippedRows} {(skippedRows == 1 ? "row" : "rows")} under unknown # headers were skipped. Add a #Pieces header above the pieces, or choose another blueprint."
                    : "This file contains no building pieces. Choose another blueprint.";
                return false;
            }
            document = new BlueprintDocument(name, pieces, snapPoints, creator, string.Join("\n", description),
                category, terrainRows, skippedRows, terrainFits ? terrain : null, unknownFits ? unknown : null);
            return true;
        }

        // Terrain lines are kept exactly as read. Past either limit none are kept, since part of a
        // terrain section would change the ground differently from the whole.
        private static void KeepTerrain(string raw, List<string> terrain, ref int chars, ref bool fits) =>
            Keep(raw, terrain, MaxTerrainLines, MaxTerrainChars, ref chars, ref fits);

        // Unknown sections follow the same rule: all of them or none.
        private static void Keep(string raw, List<string> kept, int maxLines, int maxChars, ref int chars, ref bool fits)
        {
            if (!fits) return;
            chars += raw.Length + 1;
            if (kept.Count >= maxLines || chars > maxChars)
            {
                fits = false;
                kept.Clear();
                kept.TrimExcess();
                return;
            }
            kept.Add(raw);
        }

        private enum Section { Pieces, SnapPoints, Terrain, Description, Skip }

        private static readonly HashSet<string> KnownHeaders = new HashSet<string>(StringComparer.Ordinal)
        {
            "#pieces", "#snappoints", "#terrain", "#terrainheight", "#terrainpaint", "#name", "#creator", "#category",
            "#description", "#center", "#coordinates", "#rotation",
        };

        // "#Version:2": a single-word header with a value, as metadata lines are written.
        private static bool IsKeyValue(string header, int colon) =>
            colon > 1 && header.Skip(1).All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-');

        // "#" alone or followed by a space is a comment, as in the Expand World blueprint format.
        private static bool IsComment(string line) => line.Length == 1 || char.IsWhiteSpace(line[1]);

        // Headers are matched without case. Metadata keeps the current section, so files whose pieces
        // come without a #Pieces header still load; after a terrain or description block it ends that block.
        // Unknown headers skip their rows until the next header; the rows are counted and reported.
        private static Section ReadHeader(string header, bool hasValue, string value, Section current,
            ref string name, ref string creator, ref string category, List<string> description)
        {
            Section afterMetadata = current == Section.Pieces || current == Section.SnapPoints ? current : Section.Skip;
            switch (header)
            {
                case "#pieces": return Section.Pieces;
                case "#snappoints": return Section.SnapPoints;
                // PlanBuild terrain modifiers and Infinity Hammer terrain snapshots.
                case "#terrain":
                case "#terrainheight":
                case "#terrainpaint":
                    return Section.Terrain;
                case "#name":
                    if (value.Length > 0) name = value;
                    return afterMetadata;
                case "#creator":
                    creator = value;
                    return afterMetadata;
                case "#category":
                    category = value;
                    return afterMetadata;
                case "#description":
                    description.Clear();
                    // "#Description" on its own starts a block of plain text lines.
                    if (!hasValue) return Section.Description;
                    description.Add(DecodeDescription(value));
                    return afterMetadata;
                // Infinity Hammer placement metadata: Schemheim places from the file's own origin.
                case "#center":
                case "#coordinates":
                case "#rotation":
                    return afterMetadata;
                default:
                    // Unknown headers may start sections with their own rows (Infinity Hammer adds new ones
                    // with values, like the terrain headers), so their rows are skipped, counted in SkippedRows,
                    // and reported on load rather than read as pieces.
                    return Section.Skip;
            }
        }

        // PlanBuild writes the description as a JSON string so it can hold line breaks; older files hold plain text.
        internal static string DecodeDescription(string value)
        {
            return PlanBuild.Blueprints.JsonText.TryDecodeString(value, out var decoded) ? decoded : value;
        }

        private static string OneLine(string text) =>
            string.Join(" ", (text ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();

        private static bool ValidTransform(PieceEntry entry)
        {
            float[] values = { entry.posX, entry.posY, entry.posZ, entry.rotX, entry.rotY,
                entry.rotZ, entry.rotW, entry.scaleX, entry.scaleY, entry.scaleZ };
            return values.All(Numbers.Finite) &&
                entry.scaleX > 0 && entry.scaleY > 0 && entry.scaleZ > 0;
        }

        // PlanBuild format. Metadata lines are written only when set, so files without them stay as they were.
        // Kept terrain sections follow the pieces, then the kept unknown sections, as read.
        public IEnumerable<string> Serialize()
        {
            yield return "#Name:" + Name;
            if (Creator.Length > 0) yield return "#Creator:" + Creator;
            if (Description.Length > 0) yield return "#Description:" + SimpleJson.SimpleJson.SerializeObject(Description);
            if (Category.Length > 0) yield return "#Category:" + Category;
            if (SnapPoints.Count > 0)
            {
                yield return "#SnapPoints";
                foreach (var point in SnapPoints) yield return point.Line;
            }
            yield return "#Pieces";
            foreach (var piece in Pieces) yield return piece.line;
            foreach (string line in TerrainLines) yield return line;
            foreach (string line in UnknownLines) yield return line;
        }
    }
}

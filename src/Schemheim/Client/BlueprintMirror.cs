using System.Linq;
using PlanBuild.Blueprints;
using UnityEngine;

namespace PlanBuild.Client
{
    // Left-right flip of a blueprint across its local X axis. Positions negate X; rotations are
    // conjugated by the reflection, which places pieces that are symmetric across their own
    // X axis (walls, floors, beams, stairs) exactly. Applying it twice restores the original.
    internal static class BlueprintMirror
    {
        public static BlueprintDocument Apply(BlueprintDocument document) =>
            new BlueprintDocument(document.Name, document.Pieces.Select(Piece).ToList(),
                document.SnapPoints.Select(SnapPoint).ToList());

        public static PieceEntry Piece(PieceEntry entry) =>
            new PieceEntry(entry.name, entry.category, new Vector3(-entry.posX, entry.posY, entry.posZ),
                new Quaternion(entry.rotX, -entry.rotY, -entry.rotZ, entry.rotW), entry.additionalInfo, entry.GetScale());

        public static SnapPointEntry SnapPoint(SnapPointEntry point) =>
            SnapPointEntry.At(new Vector3(-point.Position.x, point.Position.y, point.Position.z));

        // Local X shift of the hologram origin that keeps the blueprint's footprint in place after
        // mirroring: the middle of its X range maps to itself.
        public static float OriginShift(BlueprintDocument document)
        {
            if (document.Pieces.Count == 0) return 0;
            float min = document.Pieces.Min(piece => piece.posX);
            float max = document.Pieces.Max(piece => piece.posX);
            return min + max;
        }
    }
}

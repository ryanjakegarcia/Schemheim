using System.Collections.Generic;
using PlanBuild.Blueprints;
using UnityEngine;

namespace PlanBuild.Client
{
    // The part of capturing that reads the live world. Checks and file writing live in
    // BlueprintLibrary, where tests can reach them.
    internal static class BlueprintCapture
    {
        public static List<PieceEntry> Pieces(CaptureBounds bounds, Vector3 origin)
        {
            var pieces = new List<PieceEntry>();
            foreach (var piece in Piece.s_allPieces)
            {
                if (!piece || !piece.IsPlacedByPlayer()) continue;
                var position = piece.transform.position;
                if (!bounds.Contains(position.x, position.y, position.z)) continue;
                var view = piece.GetComponent<ZNetView>();
                if (!view || !view.IsValid()) continue;
                var prefab = ZNetScene.instance.GetPrefab(view.GetZDO().GetPrefab());
                if (!prefab || !prefab.GetComponent<Piece>()) continue;
                pieces.Add(new PieceEntry(prefab.name, "Building", position - origin,
                    piece.transform.rotation, string.Empty, piece.transform.lossyScale));
            }
            return pieces;
        }

        public static bool TryCapture(string directory, string name, CaptureBounds bounds, Vector3 origin, out string error) =>
            BlueprintLibrary.TryValidateCapture(name, bounds, out string trimmed, out error) &&
            BlueprintLibrary.TryWriteCapture(directory, trimmed, Pieces(bounds, origin), out error);
    }
}

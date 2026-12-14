using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PlanBuild.Client
{
    internal static class ProjectionProgress
    {
        private const float ExtraMargin = 0.25f;

        // Index loaded, real pieces so a large blueprint does not scan the world once per entry.
        public static void Refresh(BlueprintProjection projection)
        {
            var cells = new Dictionary<Vector3Int, List<int>>();
            var actual = new List<PieceVerification.Pose>();
            var actualPieces = new List<Piece>();
            foreach (var piece in Piece.s_allPieces)
            {
                if (!piece || !piece.IsPlacedByPlayer()) continue;
                var view = piece.GetComponent<ZNetView>();
                if (!view || !view.IsValid()) continue;
                var cell = Vector3Int.FloorToInt(piece.transform.position);
                if (!cells.TryGetValue(cell, out var bucket)) cells[cell] = bucket = new List<int>();
                bucket.Add(actual.Count);
                actual.Add(new PieceVerification.Pose(view.GetZDO().GetPrefab(), piece.transform.position,
                    piece.transform.rotation, piece.transform.lossyScale));
                actualPieces.Add(piece);
            }
            var planned = new List<PieceVerification.Pose>(projection.Pieces.Count);
            foreach (var piece in projection.Pieces)
                planned.Add(new PieceVerification.Pose(piece.PrefabHash, projection.PiecePosition(piece),
                    projection.PieceRotation(piece), piece.Entry.GetScale()));

            IEnumerable<int> Nearby(int index)
            {
                var center = Vector3Int.FloorToInt(planned[index].Position);
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                        for (int z = -1; z <= 1; z++)
                        {
                            if (!cells.TryGetValue(center + new Vector3Int(x, y, z), out var bucket)) continue;
                            foreach (int candidate in bucket) yield return candidate;
                        }
            }

            var result = PieceVerification.Verify(planned, actual, Nearby);
            for (int i = 0; i < projection.Pieces.Count; i++)
            {
                projection.Pieces[i].State = result.States[i];
                projection.Pieces[i].Actual = result.Matched[i] >= 0 ? actualPieces[result.Matched[i]] : null;
            }

            var bounds = projection.WorldBounds();
            bounds.Expand(ExtraMargin * 2);
            var extras = new List<Piece>();
            for (int i = 0; i < actualPieces.Count; i++)
                if (!result.ActualClaimed[i] && bounds.Contains(actual[i].Position)) extras.Add(actualPieces[i]);
            projection.SetExtras(extras);
        }

        // Estimate whether each planned piece would stand once built, from the blueprint's own pieces,
        // the terrain, and the support the game reports for pieces already built.
        public static void EstimateSupport(BlueprintProjection projection)
        {
            int count = projection.Pieces.Count;
            var nodes = new List<SupportEstimate.Node>(count);
            var boxes = new List<Bounds>(count);
            var structural = new bool[count];
            for (int i = 0; i < count; i++)
            {
                var piece = projection.Pieces[i];
                var position = projection.PiecePosition(piece);
                var box = WorldBox(piece.LocalBounds, projection.PieceMatrix(piece));
                boxes.Add(box);
                var wear = piece.Wear;
                if (!wear)
                {
                    nodes.Add(new SupportEstimate.Node(box.center, position, SupportEstimate.For(-1), false, false));
                    continue;
                }
                structural[i] = true;
                var com = position + projection.PieceRotation(piece) * wear.m_comOffset;
                bool grounded = ZoneSystem.instance && ZoneSystem.instance.GetGroundHeight(box.center, out float ground) &&
                    box.min.y <= ground + 0.05f;
                float? known = null;
                if (piece.Completed && piece.Actual && piece.Actual.GetComponent<WearNTear>() is WearNTear real) known = real.GetSupport();
                nodes.Add(new SupportEstimate.Node(com, position, SupportEstimate.For((int)wear.m_materialType), grounded, wear.m_supports, known));
            }
            AddWorldSupports(projection, nodes, boxes);
            var neighbours = SupportEstimate.Neighbours(boxes);
            var support = SupportEstimate.Solve(nodes, neighbours);
            // Again with unbuilt pieces carrying nothing: would each missing piece hold if built right now?
            var now = new List<SupportEstimate.Node>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                bool unbuilt = i < count && !projection.Pieces[i].Completed;
                now.Add(unbuilt ? new SupportEstimate.Node(node.Com, node.Position, node.Strength, node.Grounded, false, node.Known) : node);
            }
            var supportNow = SupportEstimate.Solve(now, neighbours);
            int unsupported = 0;
            for (int i = 0; i < count; i++)
            {
                var piece = projection.Pieces[i];
                piece.Support = structural[i] ? support[i] : float.NaN;
                piece.Unsupported = structural[i] && !SupportEstimate.Holds(nodes[i], support[i]);
                piece.ReadyNow = !structural[i] || piece.Completed || SupportEstimate.Holds(now[i], supportNow[i]);
                if (piece.Unsupported && !piece.Completed) unsupported++;
            }
            projection.UnsupportedCount = unsupported;
        }

        public static void ClearSupport(BlueprintProjection projection)
        {
            foreach (var piece in projection.Pieces)
            {
                piece.Support = float.NaN;
                piece.Unsupported = false;
                piece.ReadyNow = true;
            }
            projection.UnsupportedCount = 0;
        }

        private const float WorldMargin = 1f;

        // Real pieces around the blueprint that no planned piece stands for, such as the house an
        // extension attaches to. They carry the support the game reports, so they act as fixed supports.
        private static void AddWorldSupports(BlueprintProjection projection, List<SupportEstimate.Node> nodes, List<Bounds> boxes)
        {
            var area = projection.WorldBounds();
            area.Expand(WorldMargin * 2);
            var claimed = new HashSet<Piece>();
            foreach (var planned in projection.Pieces) if (planned.Actual) claimed.Add(planned.Actual);
            foreach (var piece in Piece.s_allPieces)
            {
                if (!piece || claimed.Contains(piece) || !area.Contains(piece.transform.position)) continue;
                // The hammer's placement ghost is a Piece too, but its view is invalid and it would
                // report full support wherever the player aims.
                var view = piece.GetComponent<ZNetView>();
                if (!view || !view.IsValid()) continue;
                var wear = piece.GetComponent<WearNTear>();
                if (!wear || !wear.m_supports) continue;
                if (!TryColliderBox(piece, out var box)) continue;
                var position = piece.transform.position;
                var com = position + piece.transform.rotation * wear.m_comOffset;
                nodes.Add(new SupportEstimate.Node(com, position, SupportEstimate.For((int)wear.m_materialType), false, true, wear.GetSupport()));
                boxes.Add(box);
            }
        }

        private static bool TryColliderBox(Piece piece, out Bounds box)
        {
            box = default;
            bool any = false;
            foreach (var collider in piece.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger) continue;
                if (any) box.Encapsulate(collider.bounds);
                else { box = collider.bounds; any = true; }
            }
            return any;
        }

        private static Bounds WorldBox(Bounds local, Matrix4x4 matrix)
        {
            var box = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                var offset = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                box.Encapsulate(matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, offset)));
            }
            return box;
        }

        // Terrain under the bottom layer, from loaded terrain only. Ignores pieces, so foundations
        // already built do not hide a slope.
        public static GroundCheck.Result Ground(BlueprintProjection projection) => GroundCheck.Measure(GroundSamples(projection, true));

        // Bottom-layer origin heights with the terrain under each, every stride-th piece when sparse.
        public static List<(float bottom, float ground)> GroundSamples(BlueprintProjection projection, bool sparse)
        {
            var samples = new List<(float, float)>();
            if (!ZoneSystem.instance) return samples;
            var bottom = projection.Pieces.Where(piece => GroundCheck.InBottomBand(piece.Entry.posY, projection.LowestOrigin)).ToList();
            int stride = sparse ? GroundCheck.Stride(bottom.Count) : 1;
            for (int i = 0; i < bottom.Count; i += stride)
            {
                var position = projection.PiecePosition(bottom[i]);
                if (ZoneSystem.instance.GetGroundHeight(position, out float height)) samples.Add((position.y, height));
            }
            return samples;
        }
    }
}

using System.Linq;
using UnityEngine;

namespace PlanBuild.Client
{
    internal sealed class AutoBuilder
    {
        private readonly AutoBuildQueue queue = new AutoBuildQueue();
        private BlueprintProjection orderedFor;

        public HammerTarget Find(BlueprintProjection projection, Player player)
        {
            if (orderedFor != projection)
            {
                orderedFor = projection;
                queue.SetOrder(AutoBuildOrder.Compute(projection.Pieces.Select(piece => piece.Entry.GetPosition()).ToList(),
                    projection.Layers.OrdinalOf));
            }
            // Report how the last attempt went: a placement marks its piece Built straight away.
            if (queue.Attempted is int attempted)
            {
                if (attempted < projection.Pieces.Count && projection.Pieces[attempted].Completed) queue.Placed(Time.time);
                else queue.Missed(Time.time);
            }
            HammerTarget selected = null;
            string scanReason = null;
            bool scanned = false;
            queue.Next(projection.Pieces.Count, Time.time, index =>
            {
                scanned = true;
                var candidate = HammerTarget.FromPiece(projection, projection.Pieces[index], player);
                if (candidate == null) return false;
                string reason = !candidate.RecipeKnown || !player.IsPieceAvailable(candidate.Piece) ? candidate.RecipeError() ?? "recipe unavailable."
                    : !candidate.HasInventoryResources() ? Name(candidate) + ": missing materials in your inventory."
                    : HammerAssistance.FreeBuild(candidate.Piece) ? Name(candidate) + ": disable the world's free-build setting to use hammer assistance."
                    : !candidate.RequirementsMet ? Name(candidate) + ": check the required crafting station and recipe requirements."
                    : null;
                if (reason != null) { scanReason = scanReason ?? reason; return false; }
                selected = candidate;
                return true;
            }, index => projection.Pieces[index].ReadyNow);
            // Only a scan that found nothing says why; between scans the last reason stays.
            if (selected != null) IdleReason = null;
            else if (scanned) IdleReason = scanReason;
            return selected;
        }

        public bool TryAttempt(Player player)
        {
            var tool = player.GetRightItem();
            return tool != null && (!tool.m_shared.m_useDurability || tool.m_durability > 0) &&
                player.HaveStamina(tool.m_shared.m_attack.m_attackStamina) &&
                Time.time - player.m_lastToolUseTime > player.m_placeDelay && queue.TryAttempt(Time.time);
        }

        public int GaveUp => queue.GaveUp;

        // Why the last scan found nothing to build, for the first nearby piece it turned down; null when
        // nothing was in reach at all.
        public string IdleReason { get; private set; }

        private static string Name(HammerTarget target) => Localization.instance.Localize(target.Piece.m_name);

        public void Reset() { queue.Reset(); orderedFor = null; IdleReason = null; }
    }
}

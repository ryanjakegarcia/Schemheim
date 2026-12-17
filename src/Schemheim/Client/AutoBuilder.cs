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
            queue.Next(projection.Pieces.Count, Time.time, index =>
            {
                var candidate = HammerTarget.FromPiece(projection, projection.Pieces[index], player);
                if (candidate == null || !candidate.RecipeKnown ||
                    !player.IsPieceAvailable(candidate.Piece) || !candidate.HasInventoryResources() ||
                    HammerAssistance.FreeBuild(candidate.Piece) ||
                    !candidate.RequirementsMet) return false;
                selected = candidate;
                return true;
            }, index => projection.Pieces[index].ReadyNow);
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

        public void Reset() { queue.Reset(); orderedFor = null; }
    }
}

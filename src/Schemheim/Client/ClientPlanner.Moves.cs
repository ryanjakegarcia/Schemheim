using System;
using System.Linq;
using UnityEngine;

namespace PlanBuild.Client
{
    // Commands that move the hologram as a whole: lock, undo, to my feet, fit to ground, snap.
    internal sealed partial class ClientPlanner
    {
        private readonly PoseHistory poses = new PoseHistory();
        private BlueprintProjection posesFor;

        public void ToggleLock()
        {
            if (Projection == null) return;
            Projection.Locked = !Projection.Locked;
            Status = Projection.Locked
                ? "Position locked: the positioning keys, Move to my feet, Fit to ground, Snap to target, Mirror and Undo move leave the hologram alone."
                : "Position unlocked. Hold the positioning keys and use the wheel to move it.";
            SaveSession();
        }

        public bool CanUndoMove => Projection != null && Projection == posesFor && poses.CanUndo;

        // A new hologram, including a mirrored copy, starts with no earlier poses.
        private void ObservePose()
        {
            if (Projection != posesFor) { poses.Reset(); posesFor = Projection; }
            if (Projection != null) poses.Observe(new PoseHistory.Pose(Projection.Position, Projection.Yaw), Time.time);
        }

        public void UndoMove()
        {
            if (Projection == null || RefuseLocked()) return;
            if (!CanUndoMove)
            {
                Status = "Nothing to undo: the hologram has not moved since it was loaded.";
                return;
            }
            var pose = poses.Undo();
            Projection.Position = pose.Position;
            Projection.Yaw = pose.Yaw;
            ProjectionProgress.Refresh(Projection);
            SaveSession();
            Status = poses.CanUndo ? $"Moved the hologram back. {poses.Count} earlier moves can be undone." : "Moved the hologram back to where it started.";
        }

        private bool RefuseLocked()
        {
            if (Projection == null || !Projection.Locked) return false;
            Status = "The hologram's position is locked. Click Locked in Build to unlock it first.";
            return true;
        }

        public void MoveToFeet()
        {
            if (Projection == null || RefuseLocked()) return;
            poses.Break();
            Projection.DropAt(Player.m_localPlayer.transform.position);
            ProjectionProgress.Refresh(Projection);
            SaveSession();
        }

        // A fit smaller than this is reported as already resting on the ground.
        private const float RestingTolerance = 0.05f;

        public void FitToGround()
        {
            if (Projection == null || RefuseLocked()) return;
            var lift = GroundCheck.FitLift(ProjectionProgress.GroundSamples(Projection, false));
            if (!lift.HasValue)
            {
                Status = "No loaded terrain under the hologram. Walk closer and try again.";
                return;
            }
            poses.Break();
            Projection.Position += Vector3.up * lift.Value;
            ProjectionProgress.Refresh(Projection);
            SaveSession();
            Status = Math.Abs(lift.Value) < RestingTolerance ? "The bottom layer already rests on the ground."
                : $"Moved the hologram {(lift.Value > 0 ? "up" : "down")} {Math.Abs(lift.Value):0.0} m so its bottom layer rests on the ground.";
        }

        public void SnapToTarget()
        {
            if (Projection == null || RefuseLocked()) return;
            if (Projection.SnapPoints.Count == 0)
            {
                Status = "This blueprint has no snap points. Its position is unchanged; use manual positioning.";
                return;
            }
            if (!TryFindTargetSnapPoint(out var target, out var error))
            {
                Status = error;
                return;
            }
            poses.Break();
            Projection.SnapTo(target);
            ProjectionProgress.Refresh(Projection);
            Status = "Blueprint snapped to the aimed building point.";
            SaveSession();
        }

        private static bool TryFindTargetSnapPoint(out Vector3 position, out string error)
        {
            position = Vector3.zero;
            error = "Aim at a building snap point before opening the planner, then try again.";
            if (!Player.m_localPlayer || !GameCamera.instance) return false;
            var camera = GameCamera.instance.GetComponent<Camera>();
            if (!camera) return false;
            if (!Physics.Raycast(camera.ViewportPointToRay(new Vector3(0.5f, 0.5f)), out var hit, 100f,
                Player.m_localPlayer.m_placeRayMask, QueryTriggerInteraction.Ignore)) return false;
            var piece = hit.collider.GetComponentInParent<Piece>();
            if (!piece)
            {
                error = "Aim at a building with snap points, then try again.";
                return false;
            }
            var point = piece.GetComponentsInChildren<Transform>(true)
                .Where(transform => transform.CompareTag("snappoint"))
                .OrderBy(transform => (transform.position - hit.point).sqrMagnitude)
                .FirstOrDefault();
            if (!point)
            {
                error = "The aimed building has no snap points. Aim at another building or use manual positioning.";
                return false;
            }
            position = point.position;
            return true;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace PlanBuild.Client
{
    // Earlier hologram poses for Undo move. Changes less than Settle seconds apart, such as wheel steps
    // while holding the positioning keys, count as one move, so one undo returns to where they started.
    internal sealed class PoseHistory
    {
        public readonly struct Pose
        {
            public Vector3 Position { get; }
            public float Yaw { get; }
            public Pose(Vector3 position, float yaw) { Position = position; Yaw = yaw; }
            public bool Same(Pose other) => Position == other.Position && Mathf.Approximately(Yaw, other.Yaw);
        }

        public const int Max = 20;
        public const float Settle = 1f;

        private readonly List<Pose> earlier = new List<Pose>();
        private Pose? current;
        private float changedAt = float.NegativeInfinity;

        public int Count => earlier.Count;
        public bool CanUndo => earlier.Count > 0;

        // Call every frame with the hologram's pose.
        public void Observe(Pose pose, float now)
        {
            if (!current.HasValue) { current = pose; return; }
            if (pose.Same(current.Value)) return;
            if (now - changedAt >= Settle)
            {
                earlier.Add(current.Value);
                if (earlier.Count > Max) earlier.RemoveAt(0);
            }
            current = pose;
            changedAt = now;
        }

        // The pose to go back to. The next change after it starts a new move.
        public Pose Undo()
        {
            var pose = earlier[earlier.Count - 1];
            earlier.RemoveAt(earlier.Count - 1);
            current = pose;
            changedAt = float.NegativeInfinity;
            return pose;
        }

        // The next change starts its own move even if it comes quickly, as for a button click.
        public void Break() => changedAt = float.NegativeInfinity;

        public void Reset()
        {
            earlier.Clear();
            current = null;
            changedAt = float.NegativeInfinity;
        }
    }
}

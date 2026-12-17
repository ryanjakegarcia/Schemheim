using System;
using System.Collections.Generic;

namespace PlanBuild.Client
{
    internal sealed class AutoBuildQueue
    {
        // How long a piece whose attempt did not place it is skipped before it is tried again.
        public const float RetryDelay = 3f;
        // A piece that keeps coming back unbuilt after it was placed (it collapses: not enough support)
        // waits longer after each placement, and is left alone after this many.
        public const int MaxPlacements = 3;

        private int nextPosition;
        private int? selectedIndex;
        private int? attemptedIndex;
        private float nextAttempt;
        private float nextScan;
        private int[] order;
        private readonly Dictionary<int, float> deferredUntil = new Dictionary<int, float>();
        private readonly Dictionary<int, int> placements = new Dictionary<int, int>();

        // Pieces left alone because they kept collapsing, for the status line.
        public int GaveUp { get; private set; }

        // The scan order (piece indices, best first; see AutoBuildOrder). Without one, pieces are
        // tried in file order.
        public void SetOrder(int[] value)
        {
            order = value;
            Reset();
        }

        // The piece the last attempt was for, until the caller reports what happened to it.
        public int? Attempted => attemptedIndex;

        // The attempt built its piece: start again from the best piece, so one that only became
        // reachable now is not left for the next lap, after the walls that would hide it.
        public void Placed(float now = 0f)
        {
            if (attemptedIndex is int index)
            {
                placements.TryGetValue(index, out int times);
                placements[index] = ++times;
                // Normally it stays built and is never eligible again; if it falls, it waits before
                // the next try, longer each time, instead of eating materials once a second.
                if (times >= MaxPlacements) GaveUp++;
                deferredUntil[index] = times >= MaxPlacements ? float.PositiveInfinity : now + RetryDelay * times;
            }
            attemptedIndex = null;
            nextPosition = 0;
        }

        // The attempt did not build its piece (for example, nothing reachable touches it yet):
        // skip it for a while instead of retrying it before every other piece.
        public void Missed(float now)
        {
            if (attemptedIndex.HasValue) deferredUntil[attemptedIndex.Value] = now + RetryDelay;
            attemptedIndex = null;
        }

        // Keep the upcoming piece visible between attempts, but recheck eligibility every frame.
        // Preferred pieces (for example ones that would hold if built now) come first; an eligible
        // piece that is not preferred is chosen only when a scan finds no preferred one, so nothing
        // stalls. The choice is kept until its attempt: rescanning every frame would test every piece.
        public int? Next(int count, float now, Func<int, bool> eligible, Func<int, bool> preferred = null)
        {
            if (selectedIndex.HasValue && selectedIndex.Value < count && eligible(selectedIndex.Value))
                return selectedIndex;
            selectedIndex = null;
            if (count <= 0 || now < nextScan) return null;
            if (order != null && order.Length != count) order = null;
            int? fallback = null;
            int fallbackPosition = 0;
            int start = nextPosition % count;
            for (int scanned = 0; scanned < count; scanned++)
            {
                int position = (start + scanned) % count;
                int index = order?[position] ?? position;
                if (deferredUntil.TryGetValue(index, out float until))
                {
                    if (now < until) continue;
                    deferredUntil.Remove(index);
                }
                // The preference is cheap and eligibility is not: test non-preferred pieces only until a fallback is found.
                if (preferred != null && !preferred(index))
                {
                    if (!fallback.HasValue && eligible(index)) { fallback = index; fallbackPosition = position; }
                    continue;
                }
                if (!eligible(index)) continue;
                return Select(index, position, count, now);
            }
            if (fallback.HasValue) return Select(fallback.Value, fallbackPosition, count, now);
            nextPosition = start;
            nextScan = now + 0.5f;
            return null;
        }

        private int Select(int index, int position, int count, float now)
        {
            nextPosition = (position + 1) % count;
            selectedIndex = index;
            nextAttempt = now + 0.5f;
            return index;
        }

        public bool TryAttempt(float now)
        {
            if (!selectedIndex.HasValue || now < nextAttempt) return false;
            attemptedIndex = selectedIndex;
            selectedIndex = null;
            return true;
        }

        public void Reset()
        {
            nextPosition = 0; selectedIndex = null; attemptedIndex = null; nextAttempt = 0; nextScan = 0;
            deferredUntil.Clear();
            placements.Clear();
            GaveUp = 0;
        }
    }
}

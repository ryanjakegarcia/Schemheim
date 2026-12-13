using System;

namespace PlanBuild.Client
{
    internal sealed class AutoBuildQueue
    {
        private int nextIndex;
        private int? selectedIndex;
        private float nextAttempt;
        private float nextScan;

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
            int? fallback = null;
            int start = nextIndex % count;
            for (int scanned = 0; scanned < count; scanned++)
            {
                int index = (start + scanned) % count;
                // The preference is cheap and eligibility is not: test non-preferred pieces only until a fallback is found.
                if (preferred != null && !preferred(index))
                {
                    if (!fallback.HasValue && eligible(index)) fallback = index;
                    continue;
                }
                if (!eligible(index)) continue;
                return Select(index, count, now);
            }
            if (fallback.HasValue) return Select(fallback.Value, count, now);
            nextIndex = start;
            nextScan = now + 0.5f;
            return null;
        }

        private int Select(int index, int count, float now)
        {
            nextIndex = (index + 1) % count;
            selectedIndex = index;
            nextAttempt = now + 0.5f;
            return index;
        }


        public bool TryAttempt(float now)
        {
            if (!selectedIndex.HasValue || now < nextAttempt) return false;
            selectedIndex = null;
            return true;
        }

        public void Reset() { nextIndex = 0; selectedIndex = null; nextAttempt = 0; nextScan = 0; }
    }
}

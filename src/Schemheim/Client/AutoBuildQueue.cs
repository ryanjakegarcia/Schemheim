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
        // piece that is not preferred is chosen only when no preferred one is left, so nothing stalls.
        public int? Next(int count, float now, Func<int, bool> eligible, Func<int, bool> preferred = null)
        {
            if (selectedIndex.HasValue && selectedIndex.Value < count && eligible(selectedIndex.Value) &&
                (preferred == null || preferred(selectedIndex.Value) || !AnyPreferred(count, eligible, preferred)))
                return selectedIndex;
            selectedIndex = null;
            if (count <= 0 || now < nextScan) return null;
            int? fallback = null;
            int start = nextIndex % count;
            for (int scanned = 0; scanned < count; scanned++)
            {
                int index = (start + scanned) % count;
                if (!eligible(index)) continue;
                if (preferred != null && !preferred(index)) { fallback ??= index; continue; }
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

        private static bool AnyPreferred(int count, Func<int, bool> eligible, Func<int, bool> preferred)
        {
            for (int i = 0; i < count; i++) if (eligible(i) && preferred(i)) return true;
            return false;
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

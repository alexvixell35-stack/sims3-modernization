using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of TreehouseSlot.cs (docs/2150). Self-check: tools/selftest/treehouseslot.
    public static class TreehouseSlotCore
    {
        // EA's free list is right when it and the held slots together are exactly 0..n-1, each once.
        public static bool Consistent(List<int> free, List<int> held, int n)
        {
            if (free == null) return false;
            bool[] seen = new bool[n];
            int count = 0;
            foreach (List<int> part in new List<int>[] { free, held })
            {
                foreach (int s in part)
                {
                    if (s < 0 || s >= n || seen[s]) return false;
                    seen[s] = true; count++;
                }
            }
            return count == n;
        }

        // The free list rebuilt: 0..n-1 without the slots held by live occupants, ascending (EA's OnCreation order). A held slot
        // outside 0..n-1 or held twice is simply not free.
        public static List<int> Rebuild(List<int> held, int n)
        {
            List<int> free = new List<int>();
            for (int i = 0; i < n; i++) if (held == null || !held.Contains(i)) free.Add(i);
            return free;
        }
    }
}

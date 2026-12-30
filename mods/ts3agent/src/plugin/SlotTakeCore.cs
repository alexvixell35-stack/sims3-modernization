using System;
using System.Collections.Generic;

namespace Ts3Agent
{
    // Game-independent part of slot_take (tools/selftest/slottake checks it): which lots are tried, in which order, and how many
    // forced collisions one venue lot has seen. Run-time candidates first (vacant, not the venue lot, not in the second-pass feed or the
    // ep-venue queue), the repro's own lots only as fallback; no duplicates.
    public static class SlotTakeCore
    {
        public static List<ulong> Order(IEnumerable<ulong> vacant, ICollection<ulong> excluded, IEnumerable<ulong> fallback)
        {
            List<ulong> r = new List<ulong>(), v = new List<ulong>(vacant ?? new ulong[0]);
            v.Sort();
            foreach (ulong id in v) if (excluded == null || !excluded.Contains(id)) if (!r.Contains(id)) r.Add(id);
            if (fallback != null) foreach (ulong id in fallback) if (!r.Contains(id) && (excluded == null || !excluded.Contains(id))) r.Add(id);
            return r;
        }

        // most held takes for one venue lot (held = the taken job still owned the slot a tick later, so the owner could not read its answer)
        public static int SameMax(IList<ulong> venueOfHeldTake)
        {
            Dictionary<ulong, int> c = new Dictionary<ulong, int>();
            int best = 0;
            foreach (ulong v in venueOfHeldTake) { int n; c.TryGetValue(v, out n); c[v] = ++n; if (n > best) best = n; }
            return best;
        }

        // why the run cannot reach want held takes for one venue lot ("" = not (yet) failed)
        public static string Fail(int candidates, int tried, int held, int sameMax, int want, bool timedOut)
        {
            if (sameMax >= want) return "";
            if (candidates == 0) return "no lot qualifies (none vacant outside the feed, none in the fallback list)";
            if (tried >= candidates && held == 0) return "every candidate refused or freed the slot at once (" + tried + " tried, 0 held)";
            if (timedOut) return "held " + held + " takes, most for one venue lot " + sameMax + ", want " + want;
            return "";
        }
    }
}

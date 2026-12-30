using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent part of buffstate (BuffSharedState.cs). Self-check: tools/selftest/buffstate.
    public static class BuffSharedStateCore
    {
        // The per-Sim tables are keyed by the Sim object. A Sim removed with the buff still on (clouding, a far take, a
        // death, a move out) never runs OnRemoval, so its entry kept the removed Sim's body alive until the next world load.
        // Drops every entry whose key is gone; returns how many. A key the test cannot read stays (a live Sim is never dropped).
        public static int DropGone<K, V>(Dictionary<K, V> table, Predicate<K> gone)
        {
            if (table == null || gone == null || table.Count == 0) return 0;
            List<K> dead = null;
            foreach (K k in table.Keys)
            {
                bool g;
                try { g = gone(k); } catch (Exception) { g = false; }
                if (g) { if (dead == null) dead = new List<K>(); dead.Add(k); }
            }
            if (dead == null) return 0;
            foreach (K k in dead) table.Remove(k);
            return dead.Count;
        }
    }
}
// mutants for gate-check --run-mutants (check: node tools/selftest/buffstate/run.ts)
// mutant: ["buffstate: gone entry kept","if (g) { if (dead == null)","if (false) { if (dead == null)"]
// mutant: ["buffstate: live entry dropped","g = gone(k);","g = !gone(k);"]
// mutant: ["buffstate: unreadable key dropped","catch (Exception) { g = false; }","catch (Exception) { g = true; }"]
// mutant: ["buffstate: null table not guarded","if (table == null || gone == null || table.Count == 0) return 0;","if (gone == null) return 0;"]
// mutant: ["buffstate: wrong count","return dead.Count;","return table.Count;"]
// mutant: ["buffstate: found but not removed","foreach (K k in dead) table.Remove(k);",""]

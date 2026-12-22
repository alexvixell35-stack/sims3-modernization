using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // enemiescount harness check (docs/2198). Read-only: the MiniRelationships it makes are never added to a Sim.
    public static partial class Fixes
    {
        // EnemiesCountCheck run: the count rule. Rows: Enemy and OldEnemies count, Friend and Stranger do not (EA's rule);
        //   a list of MiniRelationships (what EA's cast cannot take) is counted and every entry is reported as one; a null
        //   entry is skipped; a null list counts 0.
        //   result  one line "enemiescount result (switch on|off): would 29624=, wish 29625=, challenge 29626=, errors 29627="
        //           (also to ts3native.log for the queue's logRequire)
        public static object EnemiesCountCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("enemiescount");
            if (what == "result")
            {
                string line = "enemiescount result (switch " + (on ? "on" : "off") + "): would 29624=" + c[kEcWould] + ", wish 29625=" + c[kEcFixedDnp]
                    + ", challenge 29626=" + c[kEcFixedCh] + ", errors 29627=" + c[kEcErrors] + ", hooks " + (EpSwapCount(typeof(EnCntHook)) == 2 ? "in" : "REFUSED");
                DiagLine(line);
                return line;
            }
            if (what != "run") return "enemiescount <run|result>";
            List<IMiniRelationship> l = new List<IMiniRelationship>();
            foreach (LongTermRelationshipTypes t in new LongTermRelationshipTypes[] { LongTermRelationshipTypes.Enemy, LongTermRelationshipTypes.Friend,
                LongTermRelationshipTypes.OldEnemies, LongTermRelationshipTypes.Stranger })
            {
                MiniRelationship m = new MiniRelationship();
                m.CurrentLtr = t;
                l.Add(m);
            }
            l.Add(null);
            int minis, minis0;
            int n = EcCount(l, out minis);
            bool rows = n == 2 && minis == 4 && EcCount(null, out minis0) == 0 && minis0 == 0
                && EcIsEnemy(LongTermRelationshipTypes.Enemy) && EcIsEnemy(LongTermRelationshipTypes.OldEnemies)
                && !EcIsEnemy(LongTermRelationshipTypes.Friend) && !EcIsEnemy(LongTermRelationshipTypes.Disliked);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "enemiescount check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; would 29624=" + c[kEcWould]
                + ", wish 29625=" + c[kEcFixedDnp] + ", challenge 29626=" + c[kEcFixedCh] + ", errors 29627=" + c[kEcErrors];
        }
    }
}

using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // nectarcredit harness check (docs/4814). Read-only: nothing in the world changes (no skill, career or money is touched).
    public static partial class Fixes
    {
        // NectarCreditCheck run     the credit rule on fixed rows and the EA member handle
        //   probe   pure check (repro nectarcredit-force): the active household sells a bottle made by an NPC; every Sim is
        //           taken to have the Nectar skill (constructed); EA's credit set and the fixed one are computed and logged
        //   result  counters 42540 would, 42541 fixed, 42542 errors; also written to ts3native.log
        static SimDescription NbcBlank() { return (SimDescription)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(SimDescription)); }

        public static object NectarCreditCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("nectarcredit");
            if (what == "result")
            {
                string line = "nectarcredit result (switch " + (on ? "on" : "off") + "): would " + kNbcWould + "=" + c[kNbcWould]
                    + ", fixed " + kNbcFixed + "=" + c[kNbcFixed] + ", errors " + kNbcErrors + "=" + c[kNbcErrors];
                DiagLine(line);
                return line;
            }
            System.Predicate<SimDescription> all = delegate (SimDescription sd) { return true; };
            if (what == "probe")
            {
                Household h = Household.ActiveHousehold;
                List<SimDescription> hh = new List<SimDescription>();
                if (h != null) foreach (Sim s in h.Sims) hh.Add(s.SimDescription);
                SimDescription maker = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.SimDescription != null && s.Household != h && s.SimDescription.TeenOrAbove && s.IsHuman) { maker = s.SimDescription; break; }
                if (hh.Count == 0 || maker == null) return "nectarcredit probe (switch " + (on ? "on" : "off") + "): household " + hh.Count + ", NPC maker " + (maker != null) + "; verdict: UNEXPECTED";
                List<SimDescription> ea = NbcCredited(hh, maker, all, false), fx = NbcCredited(hh, maker, all, true);
                bool bug = !NbcSame(ea, fx) && fx.Count == 1 && fx[0] == maker && !ea.Contains(maker);
                if (bug) c[on ? kNbcFixed : kNbcWould]++;
                return "nectarcredit probe (switch " + (on ? "on" : "off") + "): household of " + hh.Count + " sells a bottle made by an NPC; EA credits " + ea.Count
                    + " household Sims (maker " + ea.Contains(maker) + "), fixed credits " + fx.Count + " (maker " + fx.Contains(maker) + "); verdict: " + (!bug ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
            }
            if (what != "run") return "nectarcredit <run|probe|result>";
            SimDescription a = NbcBlank(), b = NbcBlank(), m = NbcBlank();
            System.Predicate<SimDescription> notB = delegate (SimDescription sd) { return sd != b; };
            List<SimDescription> two = new List<SimDescription>(new SimDescription[] { a, b });
            bool rows = NbcCredited(two, null, all, true).Count == 2 && NbcCredited(two, a, all, true).Count == 1 && NbcCredited(two, a, all, false).Count == 2
                && NbcCredited(two, m, all, true)[0] == m && NbcCredited(two, b, notB, true).Count == 0 && NbcCredited(two, null, notB, false).Count == 1;
            bool handles = sNbcHasFlags != null;
            return "nectarcredit check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", handles=" + handles + "; verdict: " + (!rows || !handles ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would=" + c[kNbcWould] + ", fixed=" + c[kNbcFixed] + ", errors=" + c[kNbcErrors];
        }
    }
}

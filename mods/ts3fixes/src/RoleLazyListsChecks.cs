using System.Collections.Generic;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // rolelazylists harness check (docs/3007). Read-only except the verify flag.
    public static partial class Fixes
    {
        // RoleLazyListsCheck run: rule rows (which counter a closed pass adds to; list compare) and, live, EA's two builders
        //   called twice now give the same lists (the lazy fill calls the same builders, so a late list equals the early one
        //   when no household changed in between; the repro's verify mode compares the real pass-top lists).
        //   "verify on|off" sets RoleLazyVerify (EA's lists also built at each pass top and compared at the first fill).
        //   result  one line "rolelazylists result (switch on|off): would 31648=, fixed 31649=, errors 31650=, late 31651=,
        //           compares 31652=, mismatches 31653=, passes 31654=" (also to ts3native.log for the queue's logRequire)
        public static object RoleLazyListsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rolelazylists");
            string counters = "would 31648=" + c[kRllWould] + ", fixed 31649=" + c[kRllFixed] + ", errors 31650=" + c[kRllErrors] + ", late 31651=" + c[kRllLate]
                + ", compares 31652=" + c[kRllCmp] + ", mismatches 31653=" + c[kRllMismatch] + ", passes 31654=" + c[kRllPasses];
            if (what == "verify on" || what == "verify off") { RoleLazyVerify = what == "verify on"; return "rolelazylists verify " + (RoleLazyVerify ? "on" : "off"); }
            if (what == "result")
            {
                string line = "rolelazylists result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "rolelazylists <run|result|verify on|verify off>";
            List<SimDescription> one = new List<SimDescription>(), two = new List<SimDescription>(new SimDescription[] { null });
            bool rows = RllPassSlot(false, false) == kRllWould && RllPassSlot(true, false) == kRllFixed && RllPassSlot(true, true) == kRllLate
                && RllPassSlot(false, true) == 0 && RllSame(one, new List<SimDescription>()) && !RllSame(one, two) && !RllSame(null, one);
            List<SimDescription> r1 = Household.AllSimsLivingInWorld(), r2 = Household.AllSimsLivingInWorld();
            List<SimDescription> t1 = Household.AllTownieSimDescriptions(), t2 = Household.AllTownieSimDescriptions();
            bool same = RllSame(r1, r2) && RllSame(t1, t2);
            string verdict = !rows || !same ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "rolelazylists check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: residents " + r1.Count + ", townies " + t1.Count
                + ", builders repeat the same lists " + same + "; verdict: " + verdict + "; " + counters;
        }
    }
}

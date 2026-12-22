using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects.Gardening;

namespace Ts3Fixes
{
    // omnifedleak harness check (docs/2115). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // OmniFedLeakCheck run: decision rows of the two sites, plus a census of the Omni Plants in the world.
        //   result  one line "omnifedleak result (switch on|off): would 27412=, fixed refeed 27413=, fixed dispose 27414=,
        //           errors 27415=" (also to ts3native.log for the queue's logRequire)
        public static object OmniFedLeakCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("omnifedleak");
            string counters = "would 27412=" + c[kOflWould] + ", fixed refeed 27413=" + c[kOflRefeed] + ", fixed dispose 27414=" + c[kOflDispose]
                + ", errors 27415=" + c[kOflErrors];
            if (what == "result")
            {
                string line = "omnifedleak result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "omnifedleak <run|result>";
            bool rows = OflOrphan(true, false, false, false) && !OflOrphan(false, false, false, false) && !OflOrphan(true, true, false, false)
                && !OflOrphan(true, false, true, false) && !OflOrphan(true, false, false, true)
                && OflRefeedAction(true, true, true) == 2 && OflRefeedAction(false, true, true) == 1 && OflRefeedAction(true, false, true) == 0
                && OflRefeedAction(true, true, false) == 0
                && OflDisposeAction(true, true, true) == 2 && OflDisposeAction(false, true, true) == 1 && OflDisposeAction(true, false, true) == 0
                && OflDisposeAction(true, true, false) == 0;
            int plants = 0, fed = 0, gone = 0;
            foreach (OmniPlant p in Sims3.Gameplay.Queries.GetObjects<OmniPlant>())
            {
                if (p == null || p.HasBeenDestroyed) continue;
                plants++;
                GameObject g = p.FedObject as GameObject;
                if (g == null) continue;
                fed++;
                if (g.HasBeenDestroyed) gone++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "omnifedleak check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + plants + " Omni Plants, " + fed
                + " fed, " + gone + " with a destroyed fed item; verdict: " + verdict + "; " + counters;
        }
    }
}

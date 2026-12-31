using System;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // promgrown (docs/12632), ON by default (EA bug). No tuning change, nothing new in a save.
    // A teen asks for a prom date days before the prom. PromSituation.GetPromDate only checks that the date is alive. A date who has grown up since
    // still counts: he is brought to the house, does not go to the prom (teens only), and "Seal the Deal" can make the teen and him a couple.
    // Here: one of the two is no longer a teen = no prom date. The teen can ask somebody else, and at the prom he counts as having come alone.
    public static partial class Fixes
    {
        const int kPgrWould = 121130;  // grown-up dates counted (off) / not counted (on) / errors

        static void ApplyPromGrown()
        {
            Patch(typeof(PromSituation), "GetPromDate", new Type[] { typeof(SimDescription) }, typeof(PgrHook), "GetPromDateHook", "GetPromDateOrig");
        }

        static SimDescription PgrDate(SimDescription sim, SimDescription date)
        {
            try
            {
                if (date == null || sim == null || (sim.Teen && date.Teen)) return date;
                bool on = ShortcutOn("promgrown");
                PatchCounters()[on ? kPgrWould + 1 : kPgrWould]++;
                return on ? null : date;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPgrWould + 2]++; return date; }
        }

        public class PgrHook
        {
            public static SimDescription GetPromDateHook(SimDescription sim) { return PgrDate(sim, GetPromDateOrig(sim)); }
            public static SimDescription GetPromDateOrig(SimDescription sim) { return null; } // PromSituation.GetPromDate(SimDescription)
        }
    }
}

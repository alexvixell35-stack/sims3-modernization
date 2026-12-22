using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // stcbeautyside harness check (docs/3006). Pure: nothing in the world changes.
    public static partial class Fixes
    {
        // StcBeautySideCheck run: the rule rows: with multiplier m, EA's step (x m when the perceiving Sim has the Beauty
        //   wish) applied to SbsAmount(...) must give x m exactly when the perceived Sim has it, for all four trait cases.
        //   result  one line "stcbeautyside result (switch on|off): would 31644=, fixed 31645=, errors 31646=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object StcBeautySideCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("stcbeautyside");
            string counters = "would 31644=" + c[kSbsWould] + ", fixed 31645=" + c[kSbsFixed] + ", errors 31646=" + c[kSbsErrors];
            if (what == "result")
            {
                string line = "stcbeautyside result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "stcbeautyside <run|result>";
            float m = OccultGenie.kStcUpdateMultiplerForAmorousContextsFromWishForBeauty;
            bool rows = true;
            for (int i = 0; i < 4; i++)
            {
                bool perceivedHas = (i & 1) != 0, perceivingHas = (i & 2) != 0;
                float ea = SbsAmount(10f, perceivedHas, perceivingHas, m) * (perceivingHas ? m : 1f);  // what EA's body ends at
                float want = 10f * (perceivedHas ? m : 1f);
                if (System.Math.Abs(ea - want) > 1E-04f) rows = false;
            }
            rows = rows && SbsAmount(10f, true, false, 0f) == 10f && SbsAmount(10f, false, true, 0f) == 10f;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "stcbeautyside check (switch " + (on ? "on" : "off") + "): multiplier " + m + ", rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}

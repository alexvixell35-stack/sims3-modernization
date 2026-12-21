using System.Reflection;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // hypnotizerrel harness check (docs/2603). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HypnoRelCheck run: success adds kLTRIncreaseOnSuccess, failure subtracts kLTRDecreaseOnFail; EA's values as loaded.
        //   result  counters 13730-13732 and 14350 (would), also written to ts3native.log
        public static object HypnoRelCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("hypnotizerrel");
            string counters = "would 14350=" + c[14350] + ", fixed up 13730=" + c[13730] + ", fixed down 13731=" + c[13731] + ", errors 13732=" + c[13732];
            if (what == "result")
            {
                string line = "hypnotizerrel result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "hypnotizerrel <run|result>";
            bool rows = HrDelta(true, 2f, 3f) == 2f && HrDelta(false, 2f, 3f) == -3f;
            const BindingFlags f = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo inc = typeof(Hypnotizer.PerformTrick).GetField("kLTRIncreaseOnSuccess", f), dec = typeof(Hypnotizer.PerformTrick).GetField("kLTRDecreaseOnFail", f);
            string vals = inc == null || dec == null ? "unreadable" : "+" + inc.GetValue(null) + " / -" + dec.GetValue(null);
            string verdict = !rows || inc == null || dec == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "hypnotizerrel check (switch " + (on ? "on" : "off") + ", liking " + vals + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}

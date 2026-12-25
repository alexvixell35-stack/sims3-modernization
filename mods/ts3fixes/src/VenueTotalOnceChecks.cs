using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // venuetotalonce harness check (docs/3022). Rebuilds the town's desired-population curve twice (EA's method, then the
    // hook's body) and compares the 24 hourly values; both write the same curve, nothing else changes.
    public static partial class Fixes
    {
        // VenueTotalOnceCheck run: EA's curve against the hook's, value by value (a difference adds to mismatches 31783).
        //   Refused inside the sunrise or sunset hour (EA's method would send its day / night event again).
        //   result  one line "venuetotalonce result (switch on|off): would 31780=, fixed 31781=, errors 31782=, mismatches 31783="
        //           (also to ts3native.log for the queue's logRequire)
        public static object VenueTotalOnceCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("venuetotalonce");
            string counters = "would 31780=" + c[kVtoWould] + ", fixed 31781=" + c[kVtoFixed] + ", errors 31782=" + c[kVtoErrors] + ", mismatches 31783=" + c[kVtoMismatch];
            if (what == "result")
            {
                string line = "venuetotalonce result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "venuetotalonce <run|result>";
            if (sVtoCurve == null) return "venuetotalonce check: not patched (switch off at load)";
            if (VtoEventHour()) return "venuetotalonce check: sunrise or sunset hour, not run; verdict: SKIP";
            float[] ea = new float[24], mine = new float[24];
            VtoHook.CalcOrig();
            for (int i = 0; i < 24; i++) ea[i] = MetaAutonomyManager.GetTotalSimsRequired(i);
            VtoCurve();
            int diff = 0;
            string first = "";
            for (int i = 0; i < 24; i++)
            {
                mine[i] = MetaAutonomyManager.GetTotalSimsRequired(i);
                if (mine[i] != ea[i]) { diff++; if (first.Length == 0) first = " (first at hour " + i + ": EA " + ea[i] + ", hook " + mine[i] + ")"; }
            }
            c[kVtoMismatch] += diff;
            return "venuetotalonce compared (switch " + (on ? "on" : "off") + "): 24 hourly totals, EA's at 10h " + ea[10] + ", " + diff + " differ" + first
                + "; comparison: " + (diff > 0 ? "MISMATCH" : "SAME") + "; " + counters;
        }
    }
}

namespace Ts3Fixes
{
    // pialarmstale harness check (docs/4813).
    public static partial class Fixes
    {
        // PiAlarmStaleCheck run     the EA member handles (read-only)
        //   probe   pure check on a constructed Private Eye career with a dead alarm handle (repro pialarmstale-force)
        //   result  counters 42530 would, 42531 fixed, 42532 errors; also written to ts3native.log
        public static object PiAlarmStaleCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("pialarmstale");
            if (what == "result")
            {
                string line = "pialarmstale result (switch " + (on ? "on" : "off") + "): would " + kPiaWould + "=" + c[kPiaWould]
                    + ", fixed " + kPiaFixed + "=" + c[kPiaFixed] + ", errors " + kPiaErrors + "=" + c[kPiaErrors];
                DiagLine(line);
                return line;
            }
            bool handles = sPiaHandle != null && sPiaTimers != null;
            if (what == "probe")
            {
                if (!handles) return "pialarmstale probe: PrivateEye / AlarmManager fields missing; verdict: UNEXPECTED";
                try { return PiaProbe(on); }
                catch (System.Exception e) { c[kPiaErrors]++; return "pialarmstale probe: " + e.GetType().Name + "; verdict: UNEXPECTED"; }
            }
            if (what != "run") return "pialarmstale <run|probe|result>";
            return "pialarmstale check (switch " + (on ? "on" : "off") + "): handles=" + handles + "; verdict: " + (!handles ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would=" + c[kPiaWould] + ", fixed=" + c[kPiaFixed] + ", errors=" + c[kPiaErrors];
        }
    }
}

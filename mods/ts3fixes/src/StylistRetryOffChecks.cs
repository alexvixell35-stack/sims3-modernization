namespace Ts3Fixes
{
    // stylistretryoff harness check (docs/4812).
    public static partial class Fixes
    {
        // StylistRetryOffCheck run     the EA member handles (read-only)
        //   probe   pure check on a constructed Stylist on vacation (repro stylistretryoff-force): EA result vs fixed result
        //   result  counters 42520 would, 42521 fixed, 42522 errors, 42523 runs; also written to ts3native.log
        public static object StylistRetryOffCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("stylistretryoff");
            if (what == "result")
            {
                string line = "stylistretryoff result (switch " + (on ? "on" : "off") + "): would " + kSroWould + "=" + c[kSroWould]
                    + ", fixed " + kSroFixed + "=" + c[kSroFixed] + ", errors " + kSroErrors + "=" + c[kSroErrors] + ", runs " + kSroRuns + "=" + c[kSroRuns];
                DiagLine(line);
                return line;
            }
            bool handles = sSroValid != null && sSroStart != null && sSroDaysOff != null;
            if (what == "probe")
            {
                if (!handles) return "stylistretryoff probe: Stylist members missing; verdict: UNEXPECTED";
                try { return SroProbe(on); }
                catch (System.Exception e) { c[kSroErrors]++; return "stylistretryoff probe: " + e.GetType().Name + "; verdict: UNEXPECTED"; }
            }
            if (what != "run") return "stylistretryoff <run|probe|result>";
            return "stylistretryoff check (switch " + (on ? "on" : "off") + "): handles=" + handles + "; verdict: " + (!handles ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would=" + c[kSroWould] + ", fixed=" + c[kSroFixed] + ", errors=" + c[kSroErrors];
        }
    }
}

namespace Ts3Fixes
{
    // renolistenend harness check (docs/4811).
    public static partial class Fixes
    {
        // RenoListenEndCheck run     the EA member handle (read-only)
        //   probe   pure check on a constructed renovation (repro renolistenend-force): EA result vs fixed result; its two
        //           temporary listeners are always removed
        //   result  counters 42510 would, 42511 fixed, 42512 errors, 42513 removed; also written to ts3native.log
        public static object RenoListenEndCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("renolistenend");
            if (what == "result")
            {
                string line = "renolistenend result (switch " + (on ? "on" : "off") + "): would " + kRnlWould + "=" + c[kRnlWould]
                    + ", fixed " + kRnlFixed + "=" + c[kRnlFixed] + ", errors " + kRnlErrors + "=" + c[kRnlErrors] + ", removed " + kRnlRemoved + "=" + c[kRnlRemoved];
                DiagLine(line);
                return line;
            }
            if (what == "probe")
            {
                if (sRnlListeners == null) return "renolistenend probe: Renovation.mEventListeners missing; verdict: UNEXPECTED";
                try { return RnlProbe(on); }
                catch (System.Exception e) { c[kRnlErrors]++; return "renolistenend probe: " + e.GetType().Name + "; verdict: UNEXPECTED"; }
            }
            if (what != "run") return "renolistenend <run|probe|result>";
            return "renolistenend check (switch " + (on ? "on" : "off") + "): handles=" + (sRnlListeners != null) + "; verdict: " + (sRnlListeners == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN")
                + "; would=" + c[kRnlWould] + ", fixed=" + c[kRnlFixed] + ", errors=" + c[kRnlErrors];
        }
    }
}

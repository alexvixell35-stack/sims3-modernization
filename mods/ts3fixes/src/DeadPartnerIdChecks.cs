namespace Ts3Fixes
{
    // deadpartnerid harness check (docs/2545). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DeadPartnerIdCheck run: decision rows, then the live count of stale mini partner ids the census would zero now
        //   (both Sims in this world, SimDescription.Partner differs); result: counters 13443-13448.
        public static object DeadPartnerIdCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "deadpartnerid: death npc 13443=" + c[kDpiDeathNpc] + ", death hh 13444=" + c[kDpiDeathHh] + ", census npc 13445=" + c[kDpiCensusNpc]
                + ", census hh 13446=" + c[kDpiCensusHh] + ", hh left 13447=" + c[kDpiHhLeft] + ", errors 13448=" + c[kDpiErrors];
            if (what == "result") return counters;
            if (what != "run") return "deadpartnerid <run|result>";
            bool on = ShortcutOn("deadpartnerid");
            bool rows = DpiNeedsCleanup(false, true, false) && DpiNeedsCleanup(false, false, true) && !DpiNeedsCleanup(true, true, false) && !DpiNeedsCleanup(false, false, false)
                && DpiCensusZero(5, true, true, false) && !DpiCensusZero(5, true, true, true) && !DpiCensusZero(5, true, false, false)
                && !DpiCensusZero(5, false, true, false) && !DpiCensusZero(0, true, true, false);
            int stale = sDpiMinis != null ? DpiCensus(false) : -1;
            string verdict = !rows || sDpiBreakUpCleanUp == null || sDpiMinis == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "deadpartnerid check (switch " + (on ? "on" : "off") + ", hh " + (ShortcutOn("deadpartneridhh") ? "on" : "off") + "): rows=" + rows
                + "; live stale mini partner ids: " + stale + "; verdict: " + verdict + "; " + counters;
        }
    }
}

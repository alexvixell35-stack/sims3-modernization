namespace Ts3Fixes
{
    // streetparkseed / streetparkfull harness check (docs/2741). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // StreetParkSeedCheck run: the rule rows (stale holder, free run, bad pair start) and the live state (lent spots).
        //   result  one line "streetparkseed result (seed on|off, full on|off): seed would 29911=<n>, seed fixed 29910=<n>,
        //           full would 29914=<n>, full fixed 29913=<n>, spot0 29915=<n>, pairs 29916=<n>, lent freed 29917=<n>,
        //           errors 29912=<n>", also to ts3native.log
        public static object StreetParkSeedCheck(string what)
        {
            int[] c = PatchCounters();
            bool seed = ShortcutOn("streetparkseed"), full = ShortcutOn("streetparkfull");
            string sw = "seed " + (seed ? "on" : "off") + ", full " + (full ? "on" : "off");
            if (what == "result")
            {
                string line = "streetparkseed result (" + sw + "): seed would 29911=" + c[kSksSeedWould] + ", seed fixed 29910=" + c[kSksCleared] + ", full would 29914=" + c[kSksFullWould]
                    + ", full fixed 29913=" + c[kSksLent] + ", spot0 29915=" + c[kSksSpot0] + ", pairs 29916=" + c[kSksPairs] + ", lent freed 29917=" + c[kSksLentFreed] + ", errors 29912=" + c[kSksErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "streetparkseed <run|result>";
            bool[] none = new bool[10], all = new bool[10], odd = new bool[10];
            for (int i = 0; i < 10; i++) { all[i] = true; odd[i] = i % 2 == 1; }
            bool[] last = (bool[])all.Clone(); last[8] = false; last[9] = false;
            bool rows = SksStale(false, true, false, false, 0f) && SksStale(false, false, false, false, 0f)       // gone: always
                && !SksStale(true, true, false, false, 9999f) && !SksStale(true, true, true, true, 9999f)          // granted: never
                && !SksStale(true, false, false, true, kSksSeedRadius2) && SksStale(true, false, false, true, kSksSeedRadius2 + 0.01f)
                && SksStale(true, false, false, false, 0f) && SksStale(true, false, true, true, 0f)
                && SksFreeRun(none, 1) == 0 && SksFreeRun(none, 2) == 0 && SksFreeRun(all, 1) == -1 && SksFreeRun(all, 2) == -1
                && SksFreeRun(odd, 1) == 0 && SksFreeRun(odd, 2) == -1 && SksFreeRun(last, 2) == 8 && SksFreeRun(last, 1) == 8 && SksFreeRun(null, 1) == -1
                && SksBadStart(odd, 2, 0) && !SksBadStart(odd, 1, 0) && !SksBadStart(none, 2, 0) && !SksBadStart(all, 2, 0) && !SksBadStart(odd, 2, 1) && !SksBadStart(last, 2, 8);
            string verdict = !rows || !sSksReady || sSksLending ? "UNEXPECTED" : seed && full ? "FIXED" : "BROKEN";
            return "streetparkseed check (" + sw + "): rows=" + rows + "; live: ready " + sSksReady + ", lent spots " + sSksLentTo.Count + "; verdict: " + verdict
                + "; seed fixed 29910=" + c[kSksCleared] + ", seed would 29911=" + c[kSksSeedWould] + ", errors 29912=" + c[kSksErrors] + ", full fixed 29913=" + c[kSksLent]
                + ", full would 29914=" + c[kSksFullWould] + ", spot0 29915=" + c[kSksSpot0] + ", pairs 29916=" + c[kSksPairs] + ", lent freed 29917=" + c[kSksLentFreed];
        }
    }
}

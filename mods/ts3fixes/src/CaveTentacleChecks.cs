namespace Ts3Fixes
{
    // cavetentacle harness check (docs/2153). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CaveTentacleCheck run: the decisions with controls. off BROKEN = a failed acquire or a declined tunnel stops the
        //   tentacle for good; on FIXED = alarm added again / actor dropped. Controls: a normal update (new handle),
        //   an accepted tunnel, an actor not listed -> nothing.
        //   result  counters 10910-10913
        public static object CaveTentacleCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "cavetentacle: alarms added again 10910=" + c[10910] + ", actors dropped 10911=" + c[10911] + ", left to EA 10912=" + c[10912] + ", errors 10913=" + c[10913];
            if (what == "result") return counters;
            if (what != "run") return "cavetentacle <run|result>";
            string missing = CtMissing();
            if (missing.Length > 0) return "cavetentacle check: members missing (" + missing + "); " + counters;
            bool on = ShortcutOn("cavetentacle");
            bool rearm = CtRearm(on, true, true) == 1;
            bool drop = CtDrop(on, CtDeclined(true, true), true) == 1;
            bool control = CtRearm(on, false, true) != 0 || CtRearm(on, true, false) != 0 || CtDeclined(true, false) || CtDeclined(false, true)
                || CtDrop(on, true, false) != 0 || CtDrop(false, true, true) == 1 || CtRearm(false, true, true) == 1;
            string verdict = control ? "UNEXPECTED" : (rearm && drop ? "FIXED" : (!rearm && !drop ? "BROKEN" : "UNEXPECTED"));
            return "cavetentacle check (switch " + (on ? "on" : "off") + "): alarm added again=" + rearm + ", declined actor dropped=" + drop
                + ", controls=" + control + "; live: " + EpJoin(EpLive(typeof(CtWaveHook), 1, "sCtnAlarm", sCtnAlarm, null), EpLive(typeof(CtWarpHook), 1, "sCtnDest", sCtnDest, null))
                + "; verdict: " + verdict + "; " + counters;
        }
    }
}

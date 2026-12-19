namespace Ts3Fixes
{
    // cavesurfaceshow harness check (docs/2152). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CaveSurfaceShowCheck run: the decision with controls. off BROKEN = an NPC surfacing from a cave tunnel stays
        //   hidden; on FIXED = shown. Controls: cave-to-cave or visible Sim -> nothing, other flags -> left alone,
        //   household Sim without the hh switch -> EA.
        //   result  counters 10900-10903
        public static object CaveSurfaceShowCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "cavesurfaceshow: shown 10900=" + c[10900] + ", left to EA 10901=" + c[10901] + ", other flags 10902=" + c[10902] + ", errors 10903=" + c[10903];
            if (what == "result") return counters;
            if (what != "run") return "cavesurfaceshow <run|result>";
            string missing = CssMissing();
            if (missing.Length > 0) return "cavesurfaceshow check: members missing (" + missing + "); " + counters;
            bool on = ShortcutOn("cavesurfaceshow"), hh = ShortcutOn("cavesurfaceshowhh");
            bool shown = CssDecide(on, hh, false, true, true, true) == 1;
            bool control = CssDecide(on, hh, false, false, true, true) != 0 || CssDecide(on, hh, false, true, false, false) != 0
                || CssDecide(on, hh, false, true, false, true) != 3 || CssDecide(on, false, true, true, true, true) == 1
                || CssDecide(false, true, false, true, true, true) == 1;
            string verdict = control ? "UNEXPECTED" : (shown ? "FIXED" : "BROKEN");
            return "cavesurfaceshow check (switch " + (on ? "on" : "off") + ", hh " + (hh ? "on" : "off") + "): NPC shown after a surface warp=" + shown
                + ", controls=" + control + "; live: " + EpLive(typeof(CssHook), 1, "sCssDest", sCssDest, null) + "; verdict: " + verdict + "; " + counters;
        }
    }
}

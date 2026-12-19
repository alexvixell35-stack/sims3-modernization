namespace Ts3Fixes
{
    // sandsoncancel harness check (docs/2106). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SandsOnCancelCheck run: the decision with controls. off BROKEN = cancelled inspect keeps the Sands spent;
        //   on FIXED = put back. Controls: a full inspect spends them (EA), no Sands -> nothing.
        //   result  counters 10107-10110
        public static object SandsOnCancelCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "sandsoncancel: put back 10107=" + c[10107] + ", spent on success 10108=" + c[10108] + ", left to EA 10109=" + c[10109] + ", errors 10110=" + c[10110];
            if (what == "result") return counters;
            if (what != "run") return "sandsoncancel <run|result>";
            string missing = SocMissing();
            if (missing.Length > 0) return "sandsoncancel check: members missing (" + missing + "); " + counters;
            bool on = ShortcutOn("sandsoncancel");
            bool back = SocDecide(on, true, true, false, true) == 1;
            bool control = SocDecide(on, true, true, true, true) != 2 || SocDecide(on, false, false, false, true) != 0
                || SocDecide(on, true, false, false, true) != 0 || SocDecide(false, true, true, false, true) == 1;
            string verdict = control ? "UNEXPECTED" : (back ? "FIXED" : "BROKEN");
            return "sandsoncancel check (switch " + (on ? "on" : "off") + "): Sands put back after a cancelled inspect=" + back + ", controls=" + control
                + "; live: " + EpLive(typeof(SocHook), 1) + "; verdict: " + verdict + "; " + counters;
        }
    }
}

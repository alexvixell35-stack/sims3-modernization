namespace Ts3Fixes
{
    // celebgatepet harness check (docs/2562). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CelebGatePetCheck run: rows of the vouch rule (human friend at home -> yes; pet friend, away, child, low liking -> no;
        //   worker with a human at home -> yes, with only a pet -> no). result: counters 13520-13521.
        public static object CelebGatePetCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "celebgatepet: refused (pet only) 13520=" + c[13520] + ", errors 13521=" + c[13521];
            if (what == "result") return counters;
            if (what != "run") return "celebgatepet <run|result>";
            bool on = ShortcutOn("celebgatepet");
            bool rows = CgpVouches(true, true, false, false, true, 50f, 30f) && !CgpVouches(false, true, false, false, true, 50f, 30f)
                && !CgpVouches(true, false, false, false, true, 50f, 30f) && !CgpVouches(true, true, true, false, true, 50f, 30f)
                && !CgpVouches(true, true, false, false, true, 20f, 30f) && !CgpVouches(true, true, false, false, false, 0f, 30f)
                && CgpVouches(true, true, false, true, false, 0f, 30f) && !CgpVouches(false, true, false, true, false, 0f, 30f);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "celebgatepet check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}

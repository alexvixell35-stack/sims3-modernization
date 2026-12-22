namespace Ts3Fixes
{
    // seashellfade harness check (docs/2154). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SeashellFadeCheck run: the pure rule rows (opacity back only with the switch on, after EA's false, for a shell that
        //   still exists).
        //   result  one line "seashellfade result (switch on|off): would 28665=<n>, fixed 28664=<n>, errors 28666=<n>", also to
        //   ts3native.log
        public static object SeashellFadeCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("seashellfade");
            if (what == "result")
            {
                string line = "seashellfade result (switch " + (on ? "on" : "off") + "): would " + kSsfdWould + "=" + c[kSsfdWould]
                    + ", fixed " + kSsfdFixed + "=" + c[kSsfdFixed] + ", errors " + kSsfdErrors + "=" + c[kSsfdErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "seashellfade <run|result>";
            bool rows = SsfdUnfade(true, false, true) && !SsfdUnfade(true, true, true) && !SsfdUnfade(true, false, false) && !SsfdUnfade(false, false, true);
            string verdict = !rows ? "UNEXPECTED" : !Instantiator.kSeashellFade ? "NOT HOOKED (off at load)" : on ? "FIXED" : "BROKEN";
            return "seashellfade check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; fixed " + kSsfdFixed + "=" + c[kSsfdFixed]
                + ", would " + kSsfdWould + "=" + c[kSsfdWould] + ", errors " + kSsfdErrors + "=" + c[kSsfdErrors];
        }
    }
}

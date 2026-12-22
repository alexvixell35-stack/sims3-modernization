namespace Ts3Fixes
{
    // catpresentlot harness check (docs/5400). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CatPresentLotCheck run: the decision rows and the reflection handles.
        // result  one line "catpresentlot result (switch on|off): would 46000=, fixed 46001=, nobody 46003=, no home 46004=, errors 46002="
        //         (also to ts3native.log for the queue's logRequire)
        public static object CatPresentLotCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("catpresentlot");
            string counters = "would 46000=" + c[kCtpWould] + ", fixed 46001=" + c[kCtpFixed] + ", nobody 46003=" + c[kCtpNobody]
                + ", no home 46004=" + c[kCtpNoHome] + ", errors 46002=" + c[kCtpErrors];
            if (what == "result")
            {
                string line = "catpresentlot result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "catpresentlot <run|result>";
            bool rows = CtpEaWrong(false, false, false) && CtpEaWrong(true, false, false) && CtpEaWrong(true, true, true)
                && !CtpEaWrong(true, true, false);
            bool members = sCtpType != null && sCtpSim != null && sCtpChance != null && sCtpValid != null;
            string live = EpLive(typeof(CtpHook), on ? 1 : 0);
            string verdict = !rows || !members || live.Length > 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "catpresentlot check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members=" + members
                + (live.Length > 0 ? ", live: " + live : "") + "; verdict: " + verdict + "; " + counters;
        }
    }
}

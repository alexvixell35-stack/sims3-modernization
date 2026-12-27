namespace Ts3Fixes
{
    // oppsuppresscards harness check (docs/3503). Read-only.
    public static partial class Fixes
    {
        // OppSuppressCardsCheck run: option 1 leaves the opportunity events out; 0, 2 or a missing option keep EA's roll.
        //   result  one line "oppsuppresscards result (switch on|off): would 34624=, out 34625=, errors 34626="
        public static object OppSuppressCardsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("oppsuppresscards");
            string counts = "would 34624=" + c[kOscWould] + ", out 34625=" + c[kOscOut] + ", errors 34626=" + c[kOscErrors];
            if (what == "result")
            {
                string line = "oppsuppresscards result (switch " + (on ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "oppsuppresscards <run|result>";
            bool rows = OscLeaveOut(true, 1) && !OscLeaveOut(true, 0) && !OscLeaveOut(true, 2) && !OscLeaveOut(false, 1);
            return "oppsuppresscards check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + counts;
        }
    }
}

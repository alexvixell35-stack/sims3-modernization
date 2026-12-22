namespace Ts3Fixes
{
    // playpenpickup / playpenpickuphh harness check (docs/4102). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PlaypenPickupCheck result: one line "playpenpickup result (npc on|off, hh on|off): would 38223=, cleared 38220=,
        //   cleared hh 38221=, hh left 38222=, errors 38224=" (to ts3native.log too). run: the SfcDecide rows it shares.
        public static object PlaypenPickupCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("playpenpickup"), onHh = ShortcutOn("playpenpickuphh");
            string counters = "would 38223=" + c[kPpkWould] + ", cleared 38220=" + c[kPpkFreed] + ", cleared hh 38221=" + c[kPpkFreedHh]
                + ", hh left 38222=" + c[kPpkHhLeft] + ", errors 38224=" + c[kPpkErrors];
            string sw = "(npc " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "playpenpickup result " + sw + ": " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "playpenpickup <run|result>";
            bool rows = SfcDecide(true, true, false, true, true) == 1 && SfcDecide(true, false, true, true, true) == 2
                && SfcDecide(true, true, false, false, true) == 0 && SfcDecide(true, true, false, true, false) == 0;
            return "playpenpickup check " + sw + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on && onHh ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}

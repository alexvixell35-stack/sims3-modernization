namespace Ts3Fixes
{
    // hugpotionpartner / peepshoopick harness check (docs/2204). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // WrongPicksCheck run: the pick rules. Rows: the drinker, a pet, a toddler or baby are no hug partner, a human child or
        //   older is; a guest, a pet, a child, the peeper or a member off the lot is no shooer, a teen or older member on the lot
        //   is; a sleeping shooer is refused only when an awake one is there.
        //   result  one line "wrongpicks result (hug on|off, peep on|off): hug would 29672=, hug fixed 29673=, hug none 29674=,
        //           peep would 29675=, peep fixed 29676=, peep none 29677=, errors 29678=" (also to ts3native.log for the queue's logRequire)
        public static object WrongPicksCheck(string what)
        {
            int[] c = PatchCounters();
            bool hug = ShortcutOn("hugpotionpartner"), peep = ShortcutOn("peepshoopick");
            string counters = "hug would 29672=" + c[kWpHugWould] + ", hug fixed 29673=" + c[kWpHugFixed] + ", hug none 29674=" + c[kWpHugNone]
                + ", peep would 29675=" + c[kWpPeepWould] + ", peep fixed 29676=" + c[kWpPeepFixed] + ", peep none 29677=" + c[kWpPeepNone]
                + ", errors 29678=" + c[kWpErrors];
            string sw = "(hug " + (hug ? "on" : "off") + ", peep " + (peep ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "wrongpicks result " + sw + ": " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "wrongpicks <run|result>";
            bool rows = WpHugPartnerOk(false, true, true) && !WpHugPartnerOk(true, true, true) && !WpHugPartnerOk(false, false, true)
                && !WpHugPartnerOk(false, true, false)
                && WpShooerOk(true, true, true, true, false) && !WpShooerOk(false, true, true, true, false) && !WpShooerOk(true, true, false, true, false)
                && !WpShooerOk(true, true, true, false, false) && !WpShooerOk(true, true, true, true, true) && !WpShooerOk(true, false, true, true, false)
                && !WpShooRefused(true, false, true) && !WpShooRefused(true, true, false) && WpShooRefused(true, true, true) && WpShooRefused(false, false, false);
            string verdict = !rows ? "UNEXPECTED" : hug && peep ? "FIXED" : "BROKEN";
            return "wrongpicks check " + sw + ": rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}

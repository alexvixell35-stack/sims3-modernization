namespace Ts3Fixes
{
    // storeslowdance harness check (docs/2206). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // StoreSlowDanceCheck run: the filter rule. Rows: EA's gender filter matches both ways (a straight pair and a gay pair
        //   pass, a pair where either preference does not match fails); with the romance rule off a gender match is kept
        //   whatever the romance test says, with it on both are needed; a gender mismatch never passes.
        //   result  one line "storeslowdance result (switch on|off, romance on|off): would 29656=, fixed 29657=, nobody 29658=,
        //           errors 29659=, romance fixed 29660=, romance would 29661=" (also to ts3native.log)
        public static object StoreSlowDanceCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("storeslowdance"), rom = ShortcutOn("storeslowdanceromance");
            string counters = "would 29656=" + c[kSsdWould] + ", fixed 29657=" + c[kSsdFixed] + ", nobody 29658=" + c[kSsdNobody] + ", errors 29659=" + c[kSsdErrors]
                + ", romance fixed 29660=" + c[kSsdRomFixed] + ", romance would 29661=" + c[kSsdRomWould];
            string head = "storeslowdance result (switch " + (on ? "on" : "off") + ", romance " + (rom ? "on" : "off") + "): ";
            if (what == "result") { DiagLine(head + counters); return head + counters; }
            if (what != "run") return "storeslowdance <run|result>";
            // (actorFemale, actorPrefersFemale, candFemale, candPrefersFemale)
            bool rows = SsdGenderOk(false, true, true, false)      // man who likes women, woman who likes men
                && SsdGenderOk(true, true, true, true)             // two women who like women
                && !SsdGenderOk(false, true, true, true)           // she prefers women
                && !SsdGenderOk(false, true, false, false)         // he is not the actor's preference
                && SsdKeep(true, false, false) && !SsdKeep(true, false, true) && SsdKeep(true, true, true)
                && !SsdKeep(false, true, false) && !SsdKeep(false, true, true);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "storeslowdance check (switch " + (on ? "on" : "off") + ", romance " + (rom ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}

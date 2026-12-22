namespace Ts3Fixes
{
    // deathcarkeep / npccarsale harness check (docs/2660). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DeathCarKeepCheck run         the rule tables (DckAction, NcsPay)
        //                   result      deathcarkeep counters; also written to ts3native.log
        //                   saleresult  npccarsale counters; also written to ts3native.log
        public static object DeathCarKeepCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "deathcarkeep result (switch " + (ShortcutOn("deathcarkeep") ? "on" : "off") + "): would " + kDckWould + "=" + c[kDckWould]
                    + ", fixed " + kDckKept + "=" + c[kDckKept] + ", errors " + kDckErrors + "=" + c[kDckErrors] + ", home " + kDckHome + "=" + c[kDckHome];
                DiagLine(line);
                return line;
            }
            if (what == "saleresult")
            {
                string line = "npccarsale result (switch " + (ShortcutOn("npccarsale") ? "on" : "off") + "): would " + kNcsWould + "=" + c[kNcsWould]
                    + ", fixed " + kNcsFixed + "=" + c[kNcsFixed] + ", errors " + kDckErrors + "=" + c[kDckErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "deathcarkeep <run|result|saleresult>";
            // DckAction(heldByOther, simHasHome, selectable, generated, ownerLotHasHousehold, bike, simInActiveHousehold)
            bool rows = DckAction(true, false, false, false, true, false, false) == 1      // the heir holds the dead Sim's car
                && DckAction(true, true, true, false, true, false, true) == 0              // selectable: EA
                && DckAction(true, false, false, false, true, true, false) == 0            // bike, no home: EA already does nothing
                && DckAction(true, true, false, false, true, true, false) == 1
                && DckAction(false, false, false, false, true, false, false) == 2          // car left on a lot, owner household alive
                && DckAction(false, false, false, true, false, false, false) == 0          // homeless NPC's generated car: EA destroys
                && DckAction(false, false, false, false, false, false, false) == 0         // no owner household
                && DckAction(false, false, false, true, true, false, false) == 0
                && DckAction(false, true, false, true, false, false, false) == 3           // resident NPC
                && DckAction(false, true, false, false, true, false, true) == 0            // never-selectable member of the active household
                && NcsPay(true, true, false) == 0 && NcsPay(false, false, false) == 0 && NcsPay(false, true, false) == 1 && NcsPay(false, true, true) == 2;
            bool on = ShortcutOn("deathcarkeep"), sale = ShortcutOn("npccarsale");
            return "deathcarkeep check (deathcarkeep " + (on ? "on" : "off") + ", npccarsale " + (sale ? "on" : "off") + "): rows=" + rows + "; verdict: "
                + (!rows ? "UNEXPECTED" : on && sale ? "FIXED" : "BROKEN") + "; would " + c[kDckWould] + ", kept " + c[kDckKept] + ", home " + c[kDckHome]
                + ", sale would " + c[kNcsWould] + ", sale fixed " + c[kNcsFixed] + ", errors " + c[kDckErrors];
        }
    }
}

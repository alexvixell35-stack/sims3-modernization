namespace Ts3Fixes
{
    // Harness checks of OppItems.cs (docs/12297). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OppphotocountCheck(string what)
        {
            return OpiCheck("oppphotocount", what, kOpiPhoto, sOpiChanged != null && OpiShort(0, 1) && OpiShort(2, 5) && !OpiShort(1, 1));
        }

        public static object OppstaylateagainCheck(string what)
        {
            // open, inside the shift; not open; special day; no overtime; after the end of the shift
            return OpiCheck("oppstaylateagain", what, kOpiStay, OpiStayWanted(true, false, 4f, 6f, 13f) && !OpiStayWanted(false, false, 4f, 6f, 13f)
                && !OpiStayWanted(true, true, 4f, 6f, 13f) && !OpiStayWanted(true, false, 0f, 6f, 13f) && !OpiStayWanted(true, false, 4f, 23f, 13f));
        }

        public static object OppdoubleallCheck(string what)
        {
            return OpiCheck("oppdoubleall", what, kOpiDouble, OpiPay("275,550,825,1100", 2) == "550,1100,1650,2200" && OpiPay("0,-5,10,20", 2) == "0,-5,20,40"
                && OpiPay("1,2", 2) == "1,2" && OpiPay(null, 2) == null);
        }

        public static object OppcheapestCheck(string what)
        {
            return OpiCheck("oppcheapest", what, kOpiCheap, OpiContest("EP3_Celebrity_FishingEntry") && !OpiContest("EP3_Celebrity_Fishing") && !OpiContest("EP2_Case_MarketValue3") && !OpiPaysByItem(null));
        }

        // would / fixed / errors are three slots in a row
        static object OpiCheck(string sw, string what, int would, bool rows)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

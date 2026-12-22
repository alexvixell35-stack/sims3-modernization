namespace Ts3Fixes
{
    // Harness checks of BuildBuyShop.cs (docs/10501). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SellallkeepCheck(string what) { return UbbCheck("sellallkeep", what, kUbbAllKeep); }
        public static object SellcountonceCheck(string what) { return UbbCheck("sellcountonce", what, kUbbOnce); }
        public static object SandjigfootCheck(string what) { return UbbCheck("sandjigfoot", what, kUbbSand); }
        public static object FundslistenonceCheck(string what) { return UbbCheck("fundslistenonce", what, kUbbFunds); }
        public static object ShiftstackCheck(string what) { return UbbCheck("shiftstack", what, kUbbStack); }

        // would / fixed / errors are three slots in a row
        static object UbbCheck(string sw, string what, int would)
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
            bool rows = UbbSaleKind(true, true) == 1 && UbbSaleKind(false, true) == 2 && UbbSaleKind(false, false) == 0 && UbbHowMany(1, true, 7) == 7 && UbbHowMany(1, false, 7) == 1
                && UbbHowMany(1, true, 1) == 1 && UbbHowMany(3, true, 7) == 3 && UbbHowMany(1, true, 0) == 1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

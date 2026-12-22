namespace Ts3Fixes
{
    // Harness checks of ElixirShop.cs (docs/6803). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ShopStockOrphanCheck(string what) { return EshCheck("shopstockorphan", what, kEshStock); }
        public static object PotionFeeCutCheck(string what) { return EshCheck("potionfeecut", what, kEshFee); }
        public static object GathererRocksCheck(string what) { return EshCheck("gathererrocks", what, kEshRock); }

        // would / fixed / errors are three slots in a row
        static object EshCheck(string sw, string what, int would)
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
            bool rows = EshOrphan(true, false, false, false, true, false, false) && !EshOrphan(true, false, false, false, true, false, true) && !EshOrphan(true, false, true, false, true, false, false)
                && !EshOrphan(true, false, false, false, false, false, false) && !EshOrphan(true, true, false, false, true, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

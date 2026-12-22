namespace Ts3Fixes
{
    // Harness checks of TreasureFixes.cs (docs/7603). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object KeystoneLockCheck(string what) { return WtrCheck("keystonelock", what, kWtrLock); }
        public static object CoinPileCreditCheck(string what) { return WtrCheck("coinpilecredit", what, kWtrCoin); }
        public static object PedestalExtrasCheck(string what) { return WtrCheck("pedestalextras", what, kWtrExtra); }
        public static object DriedFoodTraitCheck(string what) { return WtrCheck("driedfoodtrait", what, kWtrFood); }
        public static object HoarderNoRelicCheck(string what) { return WtrCheck("hoardernorelic", what, kWtrHoard); }

        // would / fixed / errors are three slots in a row
        static object WtrCheck(string sw, string what, int would)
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
            bool rows = WtrFoodName("High") == "DriedFoodHigh" && WtrFoodName("Medium") == "DriedFoodMid" && WtrFoodName("Low") == "DriedFoodLow" && WtrFoodName("X") == null;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

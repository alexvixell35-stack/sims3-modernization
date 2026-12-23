namespace Ts3Fixes
{
    // Harness checks of SharedOrders.cs (docs/8701). Read-only.
    public static partial class Fixes
    {
        // <Name>Check result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PotionorderCheck(string what) { return ShdCheck("potionorder", what, kShdPotion); }
        public static object PotioncontinuepayCheck(string what) { return ShdCheck("potioncontinuepay", what, kShdPay); }
        public static object OrderowncopyCheck(string what) { return ShdCheck("orderowncopy", what, kShdCopy); }

        // would / fixed / errors are three slots in a row
        static object ShdCheck(string sw, string what, int would)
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
            return sw + " <result>";
        }
    }
}

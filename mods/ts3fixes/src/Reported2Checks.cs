namespace Ts3Fixes
{
    // Harness checks of Reported2.cs (docs/12212). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TowniepoolidCheck(string what) { return Rp2Check("towniepoolid", what, kRp2Pool); }
        public static object AmbrosiabowlCheck(string what) { return Rp2Check("ambrosiabowl", what, kRp2Bowl); }

        // would / fixed / errors are three slots in a row
        static object Rp2Check(string sw, string what, int would)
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
            bool rows = Rp2PoolOk(false, false, false) && !Rp2PoolOk(true, false, false) && !Rp2PoolOk(false, true, false) && !Rp2PoolOk(false, false, true) && !Rp2Copy(true, "Ambrosia") && Rp2Copy(true, "Waffles") && !Rp2Copy(false, "Waffles");
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

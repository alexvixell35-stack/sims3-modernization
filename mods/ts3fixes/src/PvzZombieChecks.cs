namespace Ts3Fixes
{
    // Harness checks of PvzZombie.cs (docs/6704). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PvzRepairCheck(string what) { return PzCheck("pvzrepair", what, kPzRepair); }
        public static object PeashooterPermaCheck(string what) { return PzCheck("peashooterperma", what, kPzPerma); }
        public static object VoodooPermaZombieCheck(string what) { return PzCheck("voodoopermazombie", what, kPzDoll); }

        // would / fixed / errors are three slots in a row
        static object PzCheck(string sw, string what, int would)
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
            bool rows = PzMissed(false, true) && !PzMissed(true, true) && !PzMissed(true, false) && !PzMissed(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

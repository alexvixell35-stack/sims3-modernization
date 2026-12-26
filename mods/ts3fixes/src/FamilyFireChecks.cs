namespace Ts3Fixes
{
    // Harness checks of FamilyFire.cs (docs/12150). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FireinsurecarCheck(string what) { return FfrCheck("fireinsurecar", what, kFfrInsure); }
        public static object FireownedlotCheck(string what) { return FfrCheck("fireownedlot", what, kFfrOwned); }
        public static object FirebravepanicCheck(string what) { return FfrCheck("firebravepanic", what, kFfrBrave); }
        public static object FiresafeCheck(string what) { return FfrCheck("firesafe", what, kFfrSafe); }
        public static object OrphanroommateCheck(string what) { return FfrCheck("orphanroommate", what, kFfrOrphan); }

        // would / fixed / errors are three slots in a row
        static object FfrCheck(string sw, string what, int would)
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
            bool rows = FfrPay(1000, 0.5f) == 500 && FfrPay(3, 0.5f) == 1 && FfrPay(-1000, 0.5f) == 0 && FfrPay(0, 0.5f) == 0 && FfrLost(true, false, false) && FfrLost(false, true, false) && FfrLost(false, false, true) && !FfrLost(false, false, false) && FfrCarer(true, true, false) && !FfrCarer(true, true, true) && !FfrCarer(true, false, false) && !FfrCarer(false, true, false) && FfrMayJump(false, true) && !FfrMayJump(true, true) && !FfrMayJump(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

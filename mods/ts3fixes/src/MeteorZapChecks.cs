namespace Ts3Fixes
{
    // Harness checks of MeteorZap.cs (docs/12322). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MeteorindoorsCheck(string what)
        {
            return MtzCheck("meteorindoors", what, kMtzIndoors, MtzSpare(false, false, false) == kMtzIndoors && MtzSpare(false, false, true) == kMtzIndoors
                && MtzSpare(false, true, false) == 0 && MtzSpare(true, false, false) == 0, MtzMeteorIn());
        }
        public static object MeteorwalkawayCheck(string what)
        {
            return MtzCheck("meteorwalkaway", what, kMtzAway, MtzSpare(false, true, true) == kMtzAway && MtzSpare(false, true, false) == 0 && MtzSpare(true, true, true) == 0, MtzMeteorIn());
        }
        public static object ZapwalkfirstCheck(string what)
        {
            return MtzCheck("zapwalkfirst", what, kMtzZap, MtzWalkFirst(true, true, false, true) && !MtzWalkFirst(false, true, false, true) && !MtzWalkFirst(true, false, false, false)
                && !MtzWalkFirst(true, true, true, true) && !MtzWalkFirst(true, true, false, false), EpSwapCount(typeof(MtzZapStartHook)) > 0 && EpSwapCount(typeof(MtzZapHook)) > 0);
        }
        public static object ZapselfCheck(string what) { return MtzCheck("zapself", what, kMtzSelf, !MtzWalkFirst(true, true, true, true), EpSwapCount(typeof(MtzZapHook)) > 0); }
        public static object CloudraystayCheck(string what)
        {
            return MtzCheck("cloudraystay", what, kMtzCloud, MtzOrphan(true, false, false, false) && !MtzOrphan(true, true, false, false) && !MtzOrphan(true, false, true, false)
                && !MtzOrphan(true, false, false, true) && !MtzOrphan(false, false, false, false), EpSwapCount(typeof(MtzCloudHook)) > 0);
        }
        public static object SurgeryexactCheck(string what)
        {
            return MtzCheck("surgeryexact", what, kMtzSurgery, MtzPay(100, 100) == 1 && MtzPay(99, 100) == -1 && MtzPay(101, 100) == 0,
                EpSwapCount(typeof(MtzSurgeryHook)) > 0 && EpSwapCount(typeof(MtzCorrectHook)) > 0);
        }
        static bool MtzMeteorIn() { return EpSwapCount(typeof(MtzMeteorHook)) > 0 && EpSwapCount(typeof(MtzShowerHook)) > 0; }

        // would / fixed / errors are three slots in a row
        static object MtzCheck(string sw, string what, int would, bool rows, bool hooked)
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
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", hooks=" + hooked + "; verdict: " + (!rows || !hooked ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

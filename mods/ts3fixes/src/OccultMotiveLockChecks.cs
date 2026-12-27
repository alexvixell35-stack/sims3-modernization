using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of OccultMotiveLock.cs (docs/7100). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OccultMotiveLockCheck(string what) { return OmlCheck("occultmotivelock", what, kOmlWould); }

        // would / fixed / errors are three slots in a row
        static object OmlCheck(string sw, string what, int would)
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
            bool rows = OmlOccultOff(CommodityKind.Hunger, true, false, false, false, false, false, false, false) && !OmlOccultOff(CommodityKind.Hygiene, true, false, false, false, false, false, false, false)
                && OmlOccultOff(CommodityKind.Hygiene, false, false, false, false, true, false, false, false) && !OmlOccultOff(CommodityKind.Hunger, false, false, true, true, true, true, true, true)
                && !OmlOccultOff(CommodityKind.Social, true, true, true, true, true, true, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

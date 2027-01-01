using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // Harness checks of CareerCarryOn.cs (docs/9103). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CarryonfireCheck(string what) { return AcoCheck("carryonfire", what, kAcoFire); }
        public static object CarryonghostCheck(string what) { return AcoCheck("carryonghost", what, kAcoGhosts); }
        public static object CarryonpiCheck(string what) { return AcoCheck("carryonpi", what, kAcoEye); }
        public static object CarrychildCheck(string what) { return AcoCheck("carrychild", what, kAcoChild); }
        public static object CarrygnomeCheck(string what) { return AcoCheck("carrygnome", what, kAcoGnome); }
        public static object CarrybanishCheck(string what) { return AcoCheck("carrybanish", what, kAcoBanish); }
        public static object CarryspiritCheck(string what) { return AcoCheck("carryspirit", what, kAcoSpirit); }
        public static object CarrysnoopCheck(string what) { return AcoCheck("carrysnoop", what, kAcoSnoop); }
        public static object CarrydustCheck(string what) { return AcoCheck("carrydust", what, kAcoDust); }
        public static object CarryreportCheck(string what) { return AcoCheck("carryreport", what, kAcoReport); }
        public static object CarryonlogCheck(string what) { return AcoCheck("carryonlog", what, kAcoLog); }

        // would / fixed / errors are three slots in a row
        static object AcoCheck(string sw, string what, int would)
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
            bool rows = AcoOrder(kAcoNone) == -1 && AcoOrder(kAcoWork) == 1 && AcoGoesOn(true, true, 1) && !AcoGoesOn(true, true, 2) && !AcoGoesOn(true, false, 0) && !AcoGoesOn(false, true, 0) && UrnRows() && PlcRows()
                // something more important, with the walk broken off by it / a need / EA's cancel / the same by a click / once too often / no way / in use / the partner or the thing ended it / no reason
                && !AcoStrike(ExitReason.HigherPriorityNext | ExitReason.RouteFailed, false, 1) && !AcoStrike(ExitReason.MoodFailure, false, 1) && !AcoStrike(ExitReason.UserCanceled, false, 3) && AcoStrike(ExitReason.UserCanceled, true, 1)
                && AcoStrike(ExitReason.HigherPriorityNext, false, 4) && AcoStrike(ExitReason.RouteFailed, false, 1) && AcoStrike(ExitReason.ObjectInUse, false, 1) && AcoStrike(ExitReason.CanceledByScript, false, 1) && AcoStrike(ExitReason.None, false, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + " " + PlcState() + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

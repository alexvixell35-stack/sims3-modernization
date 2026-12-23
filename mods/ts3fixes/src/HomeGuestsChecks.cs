using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of HomeGuests.cs (docs/12391). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows and the hooks; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PoolpartyswimCheck(string what) { return HguCheck("poolpartyswim", what, kHguPool); }
        public static object VisitequalCheck(string what) { return HguCheck("visitequal", what, kHguEqual); }
        public static object VisitlengthCheck(string what) { return HguCheck("visitlength", what, kHguLength); }

        // would / fixed / errors are three slots in a row
        static object HguCheck(string sw, string what, int would)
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
            const CheckType guest = CheckType.InappropriateForVisitor, self = CheckType.SelfRegarding;
            bool rows = HguEqual(guest, 2f, 2f) && HguEqual(self, 2f, 2f) && !HguEqual(guest, 2f, 1f) && !HguEqual(guest, 1f, 1f) && !HguEqual(guest, 3f, 3f) && !HguEqual(guest, 2.9f, 2f)
                && HguUsedUp(5.5f, 6f, -0.5f) && !HguUsedUp(5.4f, 6f, -0.5f) && HguUsedUp(4f, 6f, -3f) && !HguUsedUp(20f, 6f, 0f) && !HguUsedUp(20f, 6f, 1f);
            string miss = CkLive(sw);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows " + rows + ", hooks " + (string.IsNullOrEmpty(miss) ? "in" : "missing: " + miss) + "; verdict: " + (rows && string.IsNullOrEmpty(miss) ? "OK" : "UNEXPECTED");
        }
    }
}

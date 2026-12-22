namespace Ts3Fixes
{
    // Harness checks of FallOutings.cs (docs/11202). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RakeonCheck(string what) { return FouCheck("rakeon", what, kFouRake); }
        public static object TreatfarCheck(string what) { return FouCheck("treatfar", what, kFouFar); }
        public static object TreatgroupCheck(string what) { return FouCheck("treatgroup", what, kFouGroup); }

        // would / fixed / errors are three slots in a row
        static object FouCheck(string sw, string what, int would)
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
            bool rows = FouWay(3, 4, 0, 0, 0, 0, 0, 0) == 25 && FouWay(3, 4, 1, 0, 0, 0, 0, 0) == -1 && FouWay(3, 4, 0, 1, 0, 0, 0, 0) == -1 && FouNear(62f * 62f, 4000f) && FouNear(3999f * 3999f, 4000f) && !FouNear(4001f * 4001f, 4000f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

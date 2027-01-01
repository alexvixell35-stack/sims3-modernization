namespace Ts3Fixes
{
    // Harness checks of VampSun.cs (docs/6603). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object VampGoInsideCheck(string what) { return VsuCheck("vampgoinside", what, kVgiWould); }
        public static object VampUmbrellaCheck(string what) { return VsuCheck("vampumbrella", what, kVumWould); }
        // clear = search for the stones again, for a test that has just made one
        public static object EclipseFogCheck(string what) { if (what == "clear") { sEcfStones = null; return "cleared"; } return VsuCheck("eclipsefog", what, kEcfWould); }
        public static object AltarExitWaitCheck(string what) { return VsuCheck("altarexitwait", what, kAewWould); }

        // would / fixed / errors are three slots in a row
        static object VsuCheck(string sw, string what, int would)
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
            bool rows = AewLetGo(3f, 2.5f, true) && !AewLetGo(3f, 2.5f, false) && !AewLetGo(1f, 2.5f, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

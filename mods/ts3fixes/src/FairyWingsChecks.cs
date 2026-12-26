namespace Ts3Fixes
{
    // Harness checks of FairyWings.cs (docs/6402). Read-only: "<switch> result (switch on|off): would N=, fixed N=, errors N=", also
    // written to ts3native.log for the queue's logRequire.
    public static partial class Fixes
    {
        public static object WingShapeInheritCheck(string what) { return FwResult("wingshapeinherit", what, kWsiWould); }
        public static object HoverAlarmOnceCheck(string what) { return FwResult("hoveralarmonce", what, kHaoWould); }
        public static object WingsWhileHiddenCheck(string what) { return FwResult("wingswhilehidden", what, kWwhWould); }
        public static object TrapLaughLotCheck(string what) { return FwResult("traplaughlot", what, kTllWould); }

        // would / fixed / errors are three slots in a row
        static object FwResult(string sw, string what, int would)
        {
            if (what != "result") return sw + " <result>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                + ", errors " + (would + 2) + "=" + c[would + 2];
            DiagLine(line);
            return line;
        }
    }
}

using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of UnicornFixes.cs (docs/7401). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object UnicornHomeLotCheck(string what) { return UfxCheck("unicornhomelot", what, kUfxHome); }
        public static object UnicornAdoptStayCheck(string what) { return UfxCheck("unicornadoptstay", what, kUfxStay); }
        public static object UnicornWildGoneCheck(string what) { return UfxCheck("unicornwildgone", what, kUfxWild); }

        // would / fixed / errors are three slots in a row
        static object UfxCheck(string sw, string what, int would)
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
            bool rows = UfxBadLiking(-1f) && !UfxBadLiking(0f) && !UfxBadLiking(50f) && !UfxBadLiking(null);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

namespace Ts3Fixes
{
    // Harness checks of TraitCancel.cs (docs/12246). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TraitcancelCheck(string what) { return TrcCheck("traitcancel", what, kTrcCancel); }
        public static object FundraiserhostCheck(string what) { return TrcCheck("fundraiserhost", what, kTrcHost); }

        // would / fixed / errors are three slots in a row
        static object TrcCheck(string sw, string what, int would)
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
            bool rows = TrcLost(12u, false, false, true, 3, 4) && TrcLost(0u, false, false, true, 3, 4)
                && !TrcLost(1u, false, false, true, 3, 4) && !TrcLost(2u, false, false, true, 3, 4)
                && !TrcLost(12u, true, true, true, 3, 5) && !TrcLost(12u, false, true, true, 3, 5) && !TrcLost(12u, false, false, false, 0, 1) && !TrcLost(12u, false, false, true, 5, 5);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

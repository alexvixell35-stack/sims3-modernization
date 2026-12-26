namespace Ts3Fixes
{
    // Harness checks of PetSaveOrphan.cs (docs/12220). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PetsaveorphanCheck(string what) { return PsoCheck("petsaveorphan", what, kPsoCall); }

        // would / fixed / errors are three slots in a row
        static object PsoCheck(string sw, string what, int would)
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
            bool rows = PsoOwed(true, false, false, true) && !PsoOwed(false, false, false, true) && !PsoOwed(true, true, false, true) && !PsoOwed(true, false, true, true) && !PsoOwed(true, false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

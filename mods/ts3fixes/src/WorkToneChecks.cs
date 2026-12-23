namespace Ts3Fixes
{
    // Harness checks of WorkTone.cs (docs/9700). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WorktonekeepCheck(string what) { return WtkCheck("worktonekeep", what, kWtkWork); }
        public static object ClasstonekeepCheck(string what) { return WtkCheck("classtonekeep", what, kWtkClass); }
        public static object CheatnextclassCheck(string what) { return WtkCheck("cheatnextclass", what, kWtkCheat); }

        // would / fixed / errors are three slots in a row
        static object WtkCheck(string sw, string what, int would)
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
            bool rows = WtkCheatGoes("CheatName", false, false) && !WtkCheatGoes("CheatName", true, false) && WtkCheatGoes("CheatName", true, true) && !WtkCheatGoes("TakeItEasyName", false, true)
                && WtkPicked(null, "a", false, false) == kWtkMark + "a|" && WtkPicked("a", "m", true, false) == kWtkMark + "m|a" && WtkPicked(kWtkMark + "m|a", "r", true, true) == kWtkMark + "r|a" && WtkOver(kWtkMark + "m|a") == kWtkMark + "a|" && WtkOver(kWtkMark + "m|") == null && WtkRead("x")[0] == "x";
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

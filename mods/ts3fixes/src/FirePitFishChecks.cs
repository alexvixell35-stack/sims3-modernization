namespace Ts3Fixes
{
    // Harness checks of FirePitFish.cs (docs/12262). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FirepitfishCheck(string what) { return FpftCheck("firepitfish", what, kFpftFish); }
        public static object PetbathhereCheck(string what) { return FpftCheck("petbathhere", what, kFpftTub); }

        // would / fixed / errors are three slots in a row
        static object FpftCheck(string sw, string what, int would)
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
            bool rows = FpftEaten(true, false, false, false, true) && FpftEaten(false, true, false, false, true) && !FpftEaten(false, false, false, false, true)
                && !FpftEaten(true, false, true, false, true) && !FpftEaten(true, false, false, true, true) && !FpftEaten(true, false, false, false, false)
                && FpftOffered(true, true, false, false, false) && FpftOffered(true, false, true, false, false) && FpftOffered(true, true, false, true, true)
                && !FpftOffered(false, true, true, false, false) && !FpftOffered(true, false, false, false, true) && !FpftOffered(true, true, true, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

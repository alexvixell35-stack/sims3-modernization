namespace Ts3Fixes
{
    // Harness checks of GhostNights.cs (docs/12223). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GhosthomeagainCheck(string what) { return GntCheck("ghosthomeagain", what, kGntHome); }
        public static object ProtectedcowardCheck(string what) { return GntCheck("protectedcoward", what, kGntCalm); }
        public static object GnomehauntloadCheck(string what) { return GntCheck("gnomehauntload", what, kGntGnome); }

        // would / fixed / errors are three slots in a row
        static object GntCheck(string sw, string what, int would)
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
            bool rows = GntOurs(false, false, true, false, false) && !GntOurs(true, false, true, false, false) && !GntOurs(false, true, true, false, false) && !GntOurs(false, false, false, false, false) && !GntOurs(false, false, true, true, false) && !GntOurs(false, false, true, false, true) && GntWait(3f, 24f) == 3f && GntWait(0f, 24f) == 24f && GntWait(24.4f, 24f) == 24f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

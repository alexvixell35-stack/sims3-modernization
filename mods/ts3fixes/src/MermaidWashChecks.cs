namespace Ts3Fixes
{
    // Harness checks of MermaidWash.cs (docs/7000). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MermaidWashCheck(string what) { return MwCheck("mermaidwash", what, kMwWash); }
        public static object MermaidSeaPlayCheck(string what) { return MwCheck("mermaidseaplay", what, kMwSea); }

        // would / fixed / errors are three slots in a row
        static object MwCheck(string sw, string what, int would)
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
            bool rows = MwRoom(true, -70f, 100f) && !MwRoom(true, 100f, 100f) && !MwRoom(false, -70f, 100f) && MwMinutes(0f, 100f, 400f, 5f) == 15f && MwMinutes(99f, 100f, 400f, 5f) == 5f && MwMinutes(0f, 100f, 0f, 5f) == 5f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

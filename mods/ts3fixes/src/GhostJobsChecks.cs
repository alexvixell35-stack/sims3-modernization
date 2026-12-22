namespace Ts3Fixes
{
    // Harness checks of GhostJobs.cs (docs/8800). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GhostjoblotCheck(string what) { return GhoCheck("ghostjoblot", what, kGhoLot); }
        public static object SpiritspeedCheck(string what) { return GhoCheck("spiritspeed", what, kGhoSpeed); }
        public static object GhoststoryCheck(string what) { return GhoCheck("ghoststory", what, kGhoStory); }
        public static object GhostlampsCheck(string what) { return GhoCheck("ghostlamps", what, kGhoLamp); }
        public static object GhostgoneCheck(string what) { return GhoCheck("ghostgone", what, kGhoGone); }
        public static object GhostreactlistCheck(string what) { return GhoCheck("ghostreactlist", what, kGhoReact); }

        // would / fixed / errors are three slots in a row
        static object GhoCheck(string sw, string what, int would)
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
            bool rows = GhoWrongJob(true, true, false) && !GhoWrongJob(true, true, true) && !GhoWrongJob(true, false, false) && !GhoWrongJob(false, false, false)
                && GhoStoryPart(new float[] { 0.1f, 0.6f, 0.9f }, 0.05f, 0.11f) == 0 && GhoStoryPart(new float[] { 0.1f, 0.6f, 0.9f }, 0.11f, 0.2f) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

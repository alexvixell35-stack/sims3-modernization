namespace Ts3Fixes
{
    // Harness checks of LostSocials.cs (docs/12266). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MindcontrolfxCheck(string what) { return LsocCheck("mindcontrolfx", what, kLsocFx); }
        public static object TheoryballoonCheck(string what) { return LsocCheck("theoryballoon", what, kLsocTheory); }

        // would / fixed / errors are three slots in a row
        static object LsocCheck(string sw, string what, int would)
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
            bool rows = LsocNeedsFx("Mind Control", false) && !LsocNeedsFx("Mind Control", true) && !LsocNeedsFx("Probe", false) && !LsocNeedsFx(null, false)
                && LsocNeedsBalloon(true, false, "x") && !LsocNeedsBalloon(true, true, "x") && !LsocNeedsBalloon(false, false, "x") && !LsocNeedsBalloon(true, false, "") && !LsocNeedsBalloon(true, false, null);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

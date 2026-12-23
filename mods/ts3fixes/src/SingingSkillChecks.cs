namespace Ts3Fixes
{
    // Harness checks of SingingSkill.cs (docs/12325). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows and EA's rate as loaded; result: one line "<switch> result (switch on|off): would N=, fixed N=,
        // errors N=" (also to ts3native.log for the queue's logRequire)
        public static object KaraokeskillCheck(string what) { return SnksCheck("karaokeskill", "SingAlone", what, kSnksSolo); }
        public static object DuetskillCheck(string what) { return SnksCheck("duetskill", "SingWith", what, kSnksDuet); }

        static object SnksCheck(string sw, string order, string what, int would)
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
            bool rate = SnksRate(SnksTuning(order)) != null;
            bool rows = SnksAdds(true, false, true) && !SnksAdds(false, false, true) && !SnksAdds(true, true, true) && !SnksAdds(true, false, false) && SnksRate(null) == null;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", EA's rate in " + order + "=" + rate + "; verdict: " + (!rows || !rate ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

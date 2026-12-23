namespace Ts3Fixes
{
    // Harness checks of SingingSkill.cs (docs/12325). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows and EA's rate as loaded; result: one line "<switch> result (switch on|off): would N=, fixed N=,
        // errors N=" (also to ts3native.log for the queue's logRequire)
        public static object KaraokeskillCheck(string what) { return SnksCheck("karaokeskill", "SingAlone", what, kSnksSolo); }
        public static object DuetskillCheck(string what) { return SnksCheck("duetskill", "SingWith", what, kSnksDuet); }

        public static object SingfastCheck(string what)
        {
            if (what == "result") return SnksCheck("singfast", "SingAlone", what, kSnksFast);
            if (what != "run") return "singfast <run|result>";
            Sims3.Gameplay.Autonomy.CommodityChange solo = SnksRate(SnksTuning("SingAlone")), duet = SnksRate(SnksTuning("SingWith")), stage = SnksRate(SnksStage());
            bool on = ShortcutOn("singfast"), rows = SnksTimes(null, stage) == 1f && SnksTimes(solo, null) == 1f && SnksTimes(solo, solo) == 1f && (solo == null || SnksTimes(stage, solo) == 1f);
            bool faster = SnksTimes(solo, stage) > 1f && SnksTimes(duet, stage) > 1f;
            return "singfast check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", loaded rates an hour: alone " + SnksText(solo) + ", duet " + SnksText(duet) + ", stage " + SnksText(stage)
                + "; verdict: " + (!rows || !faster ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
        static string SnksText(Sims3.Gameplay.Autonomy.CommodityChange c) { return c == null ? "none" : c.mActualValue.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }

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

namespace Ts3Fixes
{
    // youngfamily / falsefarewell / homelesskin / babyfit harness checks (docs/12387). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static bool YfmSimler()
        {
            foreach (System.Reflection.AssemblyName an in typeof(Sims3.Gameplay.StoryProgression.StoryAction).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        static object YfmReport(string name, string what, bool rows, bool hooks, string counters)
        {
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { string line = head + counters; DiagLine(line); return line; }
            if (what != "run") return name + " <run|result>";
            return head + "rows " + rows + ", hooks " + hooks + ", simler90's core " + (YfmSimler() ? "installed (its bodies run)" : "not installed (EA's bodies run)")
                + "; verdict: " + (rows && hooks ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object YoungFamilyCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = YfmPlan(0, false, false, true, false) == 0 && YfmPlan(2, true, false, true, true) == 0 && YfmPlan(2, false, false, true, true) == 1
                && YfmPlan(2, false, false, true, false) == 2 && YfmPlan(2, false, true, true, true) == 2 && YfmPlan(2, false, false, false, true) == 2
                && YfmChildGoes(true, true, false) && !YfmChildGoes(true, true, true) && !YfmChildGoes(false, true, false) && !YfmChildGoes(true, false, false);
            return YfmReport("youngfamily", what, rows, HlMissing().IndexOf("SplitHousehold") < 0 && sYfmFrom != null && sYfmTo != null, "would 119171=" + c[kYfmWould] + ", fixed 119172=" + c[kYfmMoved]
                + ", nobody moved 119173=" + c[kYfmRefused] + ", errors 119174=" + c[kYfmErrors] + ", no house 119175=" + c[kYfmHomeless]);
        }

        public static object FalseFarewellCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = FfwFalse("FamilyMovedAway:PhoneCall", null) && !FfwFalse("FamilyMovedAway:PhoneCall", "FamilyMovedAway:TNS") && !FfwFalse("SimMovedAway:PhoneCall", null);
            return YfmReport("falsefarewell", what, rows, sFfwSwaps == 1, "would 119181=" + c[kFfwWould] + ", fixed 119182=" + c[kFfwDropped] + ", errors 119184=" + c[kFfwErrors]);
        }

        public static object HomelessKinCheck(string what)
        {
            int[] c = PatchCounters();
            return YfmReport("homelesskin", what, true, sHmkSwaps == 1, "would 119191=" + c[kHmkWould] + ", fixed 119192=" + c[kHmkPicks] + ", nobody with ties 119193=" + c[kHmkNone] + ", errors 119194=" + c[kHmkErrors]);
        }

        public static object BabyFitCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = BftPoints(2, 0, 0, false) == 4 && BftPoints(0, 1, 0, false) == -2 && BftPoints(0, 0, 3, true) == -5 && BftPoints(1, 1, 0, false) == 0;
            return YfmReport("babyfit", what, rows, sBftSwaps == 1, "would 119201=" + c[kBftWould] + ", fixed 119202=" + c[kBftChoices] + ", another couple 119203=" + c[kBftOther] + ", errors 119204=" + c[kBftErrors]);
        }
    }
}

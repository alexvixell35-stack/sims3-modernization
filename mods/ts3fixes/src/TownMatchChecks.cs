namespace Ts3Fixes
{
    // townmatch / townjobs harness check (docs/12385). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static string TwmState(int swaps)
        {
            return "hooks " + swaps + " of 2, simler90's core " + (TwmSimler() ? "installed (its bodies and rules run)" : "not installed (EA's bodies run)")
                + (TwmNraasOn() ? ", LEFT TO NRaas StoryProgression" : "");
        }

        static object TwmReport(string name, string what, bool rows, int swaps, string counters)
        {
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { string line = head + counters + "; " + TwmState(swaps); DiagLine(line); return line; }
            if (what != "run") return name + " <run|result>";
            return head + "rows " + rows + ", " + TwmState(swaps) + "; verdict: " + (rows && swaps == 2 ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object TownMatchCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = TwmPoints(2, 0, true, 30f, 30f) == 90f && TwmPoints(0, 1, false, 30f, 30f) == -30f && TwmPoints(1, 1, false, 30f, 30f) == 0f
                && TwmScore(50f, 30f, false) == 80f && TwmScore(50f, 30f, true) == 20f;
            return TwmReport("townmatch", what, rows, sTwmSwaps, "would 119091=" + c[kTwmWould] + ", fixed 119092=" + c[kTwmPicks] + ", another Sim 119093="
                + c[kTwmOther] + ", scores 119094=" + c[kTwmScores] + ", errors 119095=" + c[kTwmErrors] + ", NRaas 119096=" + c[kTwmNraas]);
        }

        public static object TownJobsCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = TjbFactor(-1, false, 0, 0, 1f, 1f, 1f) == 1f && TjbFactor(10, false, 0, 0, 1f, 1f, 1f) == 12f && TjbFactor(-1, true, 0, 0, 1f, 1f, 1f) == 12f
                && TjbFactor(-1, false, 2, 0, 1f, 1f, 1f) == 7f && TjbFactor(-1, false, 0, 1, 1f, 1f, 1f) == 0.5f && TjbFactor(0, false, 0, 2, 1f, 1f, 1f) == 0.5f;
            return TwmReport("townjobs", what, rows, sTjbSwaps, "would 119101=" + c[kTjbWould] + ", fixed 119102=" + c[kTjbDraws] + ", fits 119103=" + c[kTjbFits]
                + ", errors 119104=" + c[kTjbErrors] + ", NRaas 119105=" + c[kTjbNraas] + (TjbSkillsElsewhere() ? "; skills left to spcareerskill" : ""));
        }
    }
}

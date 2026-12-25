namespace Ts3Fixes
{
    // npcgrades / npccareerbranch harness checks (docs/12405). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static object NplReport(string name, string what, bool rows, bool hooks, string counters)
        {
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { string line = head + counters; DiagLine(line); return line; }
            if (what != "run") return name + " <run|result>";
            return head + "rows " + rows + ", hooks " + hooks + "; verdict: " + (rows && hooks ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object NpcGradesCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = NgrPercent(50f, 0.5f, 0.5f) == 50 && NgrPercent(50f, 0.5f, 0.75f) == 75 && NgrPercent(50f, 0.5f, 5f) == 100 && NgrPercent(50f, 0f, 1f) == 50
                && NgrFlow(0f, 8f, -7.5f) == 0f && NgrFlow(1.5f, 8f, -7.5f) == 4f && NgrFlow(-3f, 8f, -7.5f) == -7.5f;
            return NplReport("npcgrades", what, rows, sNgrSwaps > 0, "would 119711=" + c[kNgrWould] + ", fixed 119712=" + c[kNgrDays] + ", days without a change 119713=" + c[kNgrNone] + ", errors 119714=" + c[kNgrErrors]);
        }

        public static object NpcCareerBranchCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = NbrPick(0, 0) == -1 && NbrPick(3, 3) == -1 && NbrPick(4, 1) == 0 && NbrPick(0, 2) == 1;
            return NplReport("npccareerbranch", what, rows, sNbrSwaps > 0, "would 119721=" + c[kNbrWould] + ", fixed 119722=" + c[kNbrPicked] + ", left to the coin 119723=" + c[kNbrCoin] + ", errors 119724=" + c[kNbrErrors]);
        }
    }
}

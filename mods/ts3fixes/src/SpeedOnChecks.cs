using System;

namespace Ts3Fixes
{
    // Harness check of docs/12590: speed fixes that were built long ago and waited, off, to be measured. start = note the counters; result = for each fix how often it was
    // used since then, and how often its answer differed from the game's own (the verify switches ask both) or failed.
    public static partial class Fixes
    {
        sealed class SpoRow { public string Name; public int Used, Wrong; public SpoRow(string n, int u, int w) { Name = n; Used = u; Wrong = w; } }
        static readonly SpoRow[] sSpoRows =
        {
            new SpoRow("agingscan", 8720, 8723), new SpoRow("autroommemo", 1026, 1028), new SpoRow("buffremovenoop", 1018, -1), new SpoRow("caneearly", 83, -1),
            new SpoRow("catnamecache", 1020, 1022), new SpoRow("permamemo", 1014, 1016), new SpoRow("decaymemo", 1060, 1062), new SpoRow("zdemptyout", 1067, 1068),
            new SpoRow("seasonmarkercache", 270, 273), new SpoRow("disposespread", 281, 288), new SpoRow("farthestsorted", 139, -1), new SpoRow("idlememo", 236, -1),
            new SpoRow("carpetfailmemo", 5736, 5739), new SpoRow("reachmemofire", 8230, 8234), new SpoRow("deadrefexact", 1658, 1670), new SpoRow("watchdogbusydefer", 1948, -1),
            new SpoRow("safespotreuse", 90, 92), new SpoRow("hourlyspread", 5494, -1), new SpoRow("stcsocials", 2742, 2745), new SpoRow("frontroomonce", 8155, 8158)
        };
        static int[] sSpoFrom;
        public static object SpeedonCheck(string what)
        {
            string line;
            try
            {
                int[] c = PatchCounters();
                if (what == "start") { sSpoFrom = (int[])c.Clone(); line = "speedon start: counters noted"; }
                else if (what != "result" || sSpoFrom == null) line = "speedon <start|result>";
                else
                {
                    int on = 0, used = 0, wrong = 0;
                    string s = "";
                    foreach (SpoRow r in sSpoRows)
                    {
                        bool sw = ShortcutOn(r.Name);
                        int u = c[r.Used] - sSpoFrom[r.Used], w = r.Wrong < 0 ? 0 : c[r.Wrong] - sSpoFrom[r.Wrong];
                        if (sw) on++;
                        if (sw && u > 0) used++;
                        if (w > 0) wrong++;
                        s += " " + r.Name + (sw ? "=" : "(off)=") + u + (r.Wrong < 0 ? "" : "/" + w);
                    }
                    line = "speedon result: on " + on + ", used " + used + ", wrong " + wrong + ";" + s + "; verdict: " + (on == 0 ? "BROKEN" : wrong > 0 ? "WRONG" : used >= 8 ? "FIXED" : "NO STAGE");
                }
            }
            catch (Exception ex) { line = "speedon " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}

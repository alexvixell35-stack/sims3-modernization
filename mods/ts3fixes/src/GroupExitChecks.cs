namespace Ts3Fixes
{
    // docs/12334 harness check. Read-only but for op "load", which runs the pass of a world load now.
    public static partial class Fixes
    {
        static readonly string[] kGxNames = { "tagfriendsleft", "designerfriends", "tagwaitall", "firepitexit", "fightlockleft", "gigleaderreset" };

        // GroupExitCheck run: every hook is in, and the tuned amounts still tell the two kinds of entries apart.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        //   load    the pass over saved friendship entries, "tag n, job m"
        public static object GroupExitCheck(string what)
        {
            if (what == "load") return "groupexit load pass: " + GroupExitOldEntries();
            if (what == "result")
            {
                string all = "";
                int[] c = PatchCounters();
                for (int i = 0; i < kGxNames.Length; i++)
                {
                    int slot = kGxTag + 3 * i;
                    string line = kGxNames[i] + " result (switch " + (ShortcutOn(kGxNames[i]) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                    DiagLine(line);
                    all += (i == 0 ? "" : "\n") + line;
                }
                return all;
            }
            if (what != "run") return "groupexit <run|result|load>";
            string gone = "";
            foreach (System.Type t in new System.Type[] { typeof(GxTagLeaveHook), typeof(GxTagReportHook), typeof(GxJobHook), typeof(GxFirePitHook), typeof(GxFightHook), typeof(GxGigHook) })
                if (EpSwapCount(t) == 0) gone += " " + t.Name;
            bool apart = false;
            if (sGxTagStc != null && sGxTagLtr != null && sGxJobStc != null && sGxJobLtr != null)
                apart = (float)sGxTagStc.GetValue(null) != (float)sGxJobStc.GetValue(null) || (float)sGxTagLtr.GetValue(null) != (float)sGxJobLtr.GetValue(null);
            return "groupexit check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; amounts apart " + apart + "; verdict: " + (gone.Length == 0 && apart ? "OK" : "UNEXPECTED");
        }
    }
}

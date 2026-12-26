namespace Ts3Fixes
{
    // docs/12306 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TubWooHooCheck run: the pure rows of TwhNextPick.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=, ..." (also to ts3native.log)
        public static object TubWooHooCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string all = TwhLine(c, "tubboombox", kTwhBoxWould, kTwhBoxFixed, kTwhBoxErr, ", shown again " + kTwhBoxShown + "=" + c[kTwhBoxShown] + ", back to its owners " + kTwhBoxHome + "=" + c[kTwhBoxHome]);
                return all + "\n" + TwhLine(c, "woohoopartnernext", kTwhNextWould, kTwhNextFixed, kTwhNextErr, ", kept behind " + kTwhNextKept + "=" + c[kTwhNextKept] + ", refused " + kTwhNextRefused + "=" + c[kTwhNextRefused]);
            }
            if (what != "run") return "tubwoohoo <run|result>";
            // clicked, a player's order waits, anything waits, a waiting one has higher priority
            bool rows = TwhNextPick(true, true, true, false) == 1 && TwhNextPick(true, false, true, false) == 1 && TwhNextPick(false, false, true, false) == 1
                && TwhNextPick(false, true, true, false) == 2 && TwhNextPick(true, false, false, false) == 0 && TwhNextPick(false, false, false, false) == 0
                && TwhNextPick(true, true, true, true) == 0 && TwhNextPick(false, true, true, true) == 0;
            return "tubwoohoo check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }

        static string TwhLine(int[] c, string sw, int would, int done, int err, string more)
        {
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + done + "=" + c[done] + ", errors " + err + "=" + c[err] + more;
            DiagLine(line);
            return line;
        }
    }
}

namespace Ts3Fixes
{
    // docs/12306 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SaunaTubCheck run: the pure rows of SntNextPick.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=, ..." (also to ts3native.log)
        public static object SaunaTubCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string all = SntLine(c, "saunaasker", kSntAskWould, kSntAskFixed, kSntAskErr, ", moodlet moved " + kSntAskShame + "=" + c[kSntAskShame]);
                all += "\n" + SntLine(c, "saunawoohoofail", kSntFailWould, kSntFailFixed, kSntFailErr, ", first marks taken back " + kSntFailFirst + "=" + c[kSntFailFirst] + ", acts seen " + kSntFailActs + "=" + c[kSntFailActs]);
                all += "\n" + SntLine(c, "tubboombox", kSntBoxWould, kSntBoxFixed, kSntBoxErr, ", shown again " + kSntBoxShown + "=" + c[kSntBoxShown] + ", back to its owners " + kSntBoxHome + "=" + c[kSntBoxHome]);
                all += "\n" + SntLine(c, "saunasteamcancel", kSntSteamWould, kSntSteamFixed, kSntSteamErr, "");
                return all + "\n" + SntLine(c, "woohoopartnernext", kSntNextWould, kSntNextFixed, kSntNextErr, ", kept behind " + kSntNextKept + "=" + c[kSntNextKept] + ", refused " + kSntNextRefused + "=" + c[kSntNextRefused]);
            }
            if (what != "run") return "saunatub <run|result>";
            // clicked, a player's order waits, anything waits, a waiting one has higher priority
            bool rows = SntNextPick(true, true, true, false) == 1 && SntNextPick(true, false, true, false) == 1 && SntNextPick(false, false, true, false) == 1
                && SntNextPick(false, true, true, false) == 2 && SntNextPick(true, false, false, false) == 0 && SntNextPick(false, false, false, false) == 0
                && SntNextPick(true, true, true, true) == 0 && SntNextPick(false, true, true, true) == 0;
            return "saunatub check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }

        static string SntLine(int[] c, string sw, int would, int done, int err, string more)
        {
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + done + "=" + c[done] + ", errors " + err + "=" + c[err] + more;
            DiagLine(line);
            return line;
        }
    }
}

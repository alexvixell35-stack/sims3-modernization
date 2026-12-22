using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // kidstvtimer harness check (docs/5500). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // KidsTvTimerCheck run: the Cleanup decision rows, plus live: pregnant Sims and how many have a kids-TV timer open now.
        //   result  one line "kidstvtimer result (switch on|off): would 46600=, closed 46601=, dropped 46602=, start dropped 46604=,
        //           errors 46603=" (also to ts3native.log for the queue's logRequire)
        public static object KidsTvTimerCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("kidstvtimer");
            if (what == "result")
            {
                string line = "kidstvtimer result (switch " + (on ? "on" : "off") + "): would 46600=" + c[kKtWould] + ", closed 46601=" + c[kKtClosed]
                    + ", dropped 46602=" + c[kKtDropped] + ", start dropped 46604=" + c[kKtStartDropped] + ", errors 46603=" + c[kKtErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "kidstvtimer <run|result>";
            bool rows = KtCleanupAction(false, false, true) == 0 && KtCleanupAction(true, true, true) == 0
                && KtCleanupAction(true, false, true) == 1 && KtCleanupAction(true, false, false) == 2;
            int preg = 0, open = 0;
            if (sKtStart != null)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsPregnant || s.SimDescription.Pregnancy == null) continue;
                    preg++;
                    if (KtTicks(s.SimDescription.Pregnancy) != 0L) open++;
                }
            return "kidstvtimer check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + preg + " pregnant Sims, " + open
                + " with the kids-TV timer open; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // punisherbot harness check (docs/2145). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PunisherBotCheck run: the pure rules (only a bot without the RoboNanny chip is refused; EA's order: same room
        //   first, then nearest), then the Sims in the world EA's filter accepts as punisher that cannot run the scold.
        //   result  one line "punisherbot result (switch on|off): would 28412=, fixed 28410=, none left 28411=, errors 28413="
        //           (also to ts3native.log)
        public static object PunisherBotCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "punisherbot result (switch " + (ShortcutOn("punisherbot") ? "on" : "off") + "): would 28412=" + c[kPnbWould]
                    + ", fixed 28410=" + c[kPnbFixed] + ", none left 28411=" + c[kPnbNone] + ", errors 28413=" + c[kPnbErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "punisherbot <run|result>";
            bool on = ShortcutOn("punisherbot");
            bool rows = PnbCannotScold(true, false) && !PnbCannotScold(true, true) && !PnbCannotScold(false, false) && !PnbCannotScold(false, true)
                && PnbBefore(true, 9f, false, 1f) && !PnbBefore(false, 1f, true, 9f) && PnbBefore(true, 1f, true, 4f) && !PnbBefore(false, 4f, false, 1f);
            int sims = 0, bots = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                sims++;
                if (Sims3.Gameplay.ChildAndTeenUpdates.Punishment.IsSimValidPunisher(s) && PnbCannotScold(s)) bots++;
            }
            string verdict = !rows ? "UNEXPECTED" : bots == 0 ? "NOCASE" : on ? "FIXED" : "BROKEN";
            return "punisherbot check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " Sims, " + bots
                + " that EA accepts as punisher and that cannot run the scold (bot, no RoboNanny chip); verdict: " + verdict
                + "; would 28412=" + c[kPnbWould] + ", errors 28413=" + c[kPnbErrors];
        }
    }
}

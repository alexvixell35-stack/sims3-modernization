using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // lettermailnull harness check (docs/2529). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // LetterMailNullCheck run: a letter is mailed only with a receiver, its description, a home lot and a mailbox (EA's
        //   gift rule). live: Sims in the world with no home or no mailbox (receivers EA's letter code would throw on).
        //   result  counters 13360-13362, 14130-14131, also written to ts3native.log as one "ts3fixes: lettermailnull result" line
        public static object LetterMailNullCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "lettermailnull: love skipped 13360=" + c[13360] + ", kraken skipped 13361=" + c[13361] + ", errors 13362=" + c[13362]
                + ", love would 14130=" + c[14130] + ", kraken would 14131=" + c[14131];
            if (what == "result")
            {
                string line = "lettermailnull result (switch " + (ShortcutOn("lettermailnull") ? "on" : "off") + "): would 14130=" + c[14130]
                    + ", fixed 13360=" + c[13360] + ", errors 13362=" + c[13362] + ", kraken would 14131=" + c[14131] + ", kraken fixed 13361=" + c[13361];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "lettermailnull <run|result>";
            bool on = ShortcutOn("lettermailnull");
            bool rows = LmnCanMail(true, true, true, true) && !LmnCanMail(false, true, true, true) && !LmnCanMail(true, false, true, true)
                && !LmnCanMail(true, true, false, false) && !LmnCanMail(true, true, true, false);
            int sims = 0, noMail = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.IsPet) continue;
                sims++;
                if (s.LotHome == null || s.LotHome.FindMailbox() == null) noMail++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "lettermailnull check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " Sims, " + noMail
                + " with no home or no mailbox; verdict: " + verdict + "; " + counters;
        }
    }
}

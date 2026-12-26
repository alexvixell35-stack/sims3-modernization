using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // gossippets harness check (docs/2133). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // GossipPetsCheck run: the rule rows (a human pick is kept; an animal pick is kept with the switch off and
        //   replaced with it on) and, live, how many of the world's Sim objects EA's draw can pick are grown animals.
        //   result  one line "gossippets result (switch on|off): would 28616=, fixed 28617=, errors 28618=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object GossipPetsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("gossippets");
            string counters = "would 28616=" + c[kGopWould] + ", fixed 28617=" + c[kGopFixed] + ", errors 28618=" + c[kGopErrors];
            if (what == "result")
            {
                string line = "gossippets result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "gossippets <run|result>";
            bool rows = GopKeep(true, true) && GopKeep(true, false) && GopKeep(false, false) && !GopKeep(false, true);
            int grown = 0, animals = 0;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.SimDescription == null || !s.SimDescription.TeenOrAbove) continue;
                grown++;
                if (!s.SimDescription.IsHuman) animals++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "gossippets check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + grown + " teen-or-above Sim objects, " + animals
                + " of them animals; verdict: " + verdict + "; " + counters;
        }
    }
}

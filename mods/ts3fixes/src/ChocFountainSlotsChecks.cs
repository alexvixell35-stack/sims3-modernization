using System.Collections.Generic;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // chocfountainslots harness check (docs/4900). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ChocFountainSlotsCheck run: EA's body runs for the fountain's own placement or its table's, and always with the
        //   switch off; never for another object with the switch on. live: fountains in the world, reservations held, handlers
        //   still on the static list for fountains already destroyed.
        // result  one line "chocfountainslots result (switch on|off): would 43000=, fixed 43001=, removed 43003=, errors 43002="
        //         (also to ts3native.log for the queue's logRequire)
        public static object ChocFountainSlotsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("chocfountainslots");
            if (what == "result")
            {
                string line = "chocfountainslots result (switch " + (on ? "on" : "off") + "): would 43000=" + c[kCfsWould]
                    + ", fixed 43001=" + c[kCfsFixed] + ", removed 43003=" + c[kCfsRemoved] + ", errors 43002=" + c[kCfsErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "chocfountainslots <run|result>";
            bool rows = CfsRunsEa(false, false, false) && CfsRunsEa(true, true, false) && CfsRunsEa(true, false, true)
                && !CfsRunsEa(true, false, false);
            int n = 0, held = 0, subscribed = 0;
            foreach (ChocolateFountain f in Sims3.Gameplay.Queries.GetObjects<ChocolateFountain>())
            {
                if (f == null) continue;
                n++;
                held += CfsHeld(f);
                if (CfsSubscribed(f)) subscribed++;
            }
            string verdict = !rows || sCfsInUse == null || sCfsHandler == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "chocfountainslots check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + n + " fountains, "
                + held + " slots held, " + subscribed + " subscribed; verdict: " + verdict + "; would 43000=" + c[kCfsWould]
                + ", fixed 43001=" + c[kCfsFixed] + ", removed 43003=" + c[kCfsRemoved] + ", errors 43002=" + c[kCfsErrors];
        }
    }
}

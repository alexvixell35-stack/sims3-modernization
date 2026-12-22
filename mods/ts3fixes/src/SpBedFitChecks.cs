using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // spbedfit harness check (docs/4003). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SpBedFitCheck run: rows for the rule against EA's, plus a live count of NPC households whose answer differs.
        //   result  one line "spbedfit result (switch on|off): would 37630=, fixed 37631=, errors 37633="
        //           (also to ts3native.log for the queue's logRequire)
        public static object SpBedFitCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 37630=" + c[kBfWould] + ", fixed 37631=" + c[kBfLittle] + ", errors 37633=" + c[kBfErrors];
            if (what == "result")
            {
                string line = "spbedfit result (switch " + (ShortcutOn("spbedfit") ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "spbedfit <run|result>";
            bool on = ShortcutOn("spbedfit");
            // 2 adults + 1 toddler, one double bed + one crib: EA little (2 < 3), fixed not (2 + 1 = 3). No crib: both little.
            bool rows = (2 < 3) && !BfLittle(2 + 1, 3) && BfLittle(2 + 0, 3) && !BfLittle(3, 3) && BfLittle(4, 5);
            int hhs = 0, little = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsSpecialHousehold || h.IsActive) continue;
                int beds, cribs, members;
                if (!BfCounts(h, out beds, out cribs, out members)) continue;
                hhs++;
                if ((beds < members) != BfLittle(beds + cribs, members)) little++;
            }
            string verdict = !rows || sBfLarger == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "spbedfit check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + hhs
                + " NPC households on house lots, " + little + " with a different little-house answer; verdict: "
                + verdict + "; " + counters;
        }
    }
}

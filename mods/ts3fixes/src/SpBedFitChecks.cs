using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // spbedfit harness check (docs/4003). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SpBedFitCheck run: rows for the two rules against EA's, plus a live count of NPC households whose answer differs.
        //   result  one line "spbedfit result (switch on|off): would 37630=, fixed 37631= (little), fixed 37632= (big), errors 37633="
        //           (also to ts3native.log for the queue's logRequire)
        static string BfBigState() { return sBfBigSwapped ? "fixed" : BfSimler() ? "left to simler90" : "not swapped"; }

        public static object SpBedFitCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 37630=" + c[kBfWould] + ", fixed 37631=" + c[kBfLittle] + ", fixed 37632=" + c[kBfBig] + ", errors 37633=" + c[kBfErrors];
            if (what == "result")
            {
                string line = "spbedfit result (switch " + (ShortcutOn("spbedfit") ? "on" : "off") + "): " + counters + "; big-house rule " + BfBigState();
                DiagLine(line);
                return line;
            }
            if (what != "run") return "spbedfit <run|result>";
            bool on = ShortcutOn("spbedfit");
            // 2 adults + 1 toddler, one double bed: EA little, fixed not. 2 adults, 3 spots: EA big, fixed not. 2 adults, 4 spots: both big.
            bool rows = !BfLittle(2, 2) && BfLittle(1, 2) && (2 < 3) && !BfBig(3, 2) && (3 > 2) && BfBig(4, 2) && !BfBig(4, 3) && BfBig(5, 3);
            int hhs = 0, little = 0, big = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsSpecialHousehold || h.IsActive) continue;
                int beds, sleepers, members;
                if (!BfCounts(h, out beds, out sleepers, out members)) continue;
                hhs++;
                if ((beds < members) != BfLittle(beds, sleepers)) little++;
                if ((beds > members) != BfBig(beds, members)) big++;
            }
            string verdict = !rows || sBfLarger == null || sBfSmaller == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "spbedfit check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", big-house rule " + BfBigState() + "; live: " + hhs
                + " NPC households on house lots, " + little + " with a different little-house answer, " + big + " with a different big-house answer; verdict: "
                + verdict + "; " + counters;
        }
    }
}

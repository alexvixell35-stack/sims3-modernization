using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // shortoutalone harness check (docs/2560). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ShortOutAloneCheck run: rows of the rule (SimBot + pet -> alone; SimBot alone -> EA's own test already; two humans,
        //   two humans + pet, no pet -> not) and a live count of SimBots whose household is "alone but for pets" right now.
        //   result  counters 13500-13502 and 14360 (would), also written to ts3native.log
        public static object ShortOutAloneCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("shortoutalone");
            string counters = "would 14360=" + c[14360] + ", fixed npc 13500=" + c[13500] + ", fixed hh 13501=" + c[13501] + ", errors 13502=" + c[13502];
            if (what == "result")
            {
                string line = "shortoutalone result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "shortoutalone <run|result>";
            bool rows = SoaAlone(2, 1) && SoaAlone(4, 3) && !SoaAlone(1, 0) && !SoaAlone(2, 0) && !SoaAlone(3, 1) && !SoaAlone(1, 1);
            int bots = 0, alonePets = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsFrankenstein) continue;
                bots++;
                Household h = s.Household;
                if (h != null && SoaAlone(h.NumMembers, SoaPets(h))) alonePets++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "shortoutalone check (switch " + (on ? "on" : "off") + ", kTimeOutLengthIfAlone " + BuffShortOut.kTimeOutLengthIfAlone + "): rows=" + rows
                + "; live: " + bots + " SimBots, " + alonePets + " alone but for pets; verdict: " + verdict + "; " + counters;
        }
    }
}

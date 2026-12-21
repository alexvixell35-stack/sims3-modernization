using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // afraiddarkocc harness check (docs/2602). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // AfraidDarkOccCheck run: a listed trait blocks the buff, others do not, an unreadable list blocks nothing.
        //   live: EA's list as loaded, and the Coward Sims in the world who hold a listed trait (vampires, werewolves).
        //   result  counters 13720-13722 and 14340 (would), also written to ts3native.log
        public static object AfraidDarkOccCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("afraiddarkocc");
            string counters = "would 14340=" + c[14340] + ", fixed npc 13720=" + c[13720] + ", fixed hh 13721=" + c[13721] + ", errors 13722=" + c[13722];
            if (what == "result")
            {
                string line = "afraiddarkocc result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "afraiddarkocc <run|result>";
            TraitNames[] rowList = { TraitNames.Brave, TraitNames.VampireHiddenTrait };
            bool rows = AdoBlocked(rowList, delegate (TraitNames t) { return t == TraitNames.VampireHiddenTrait; })
                && !AdoBlocked(rowList, delegate (TraitNames t) { return t == TraitNames.Coward; })
                && !AdoBlocked(null, delegate (TraitNames t) { return true; });
            if (sAdoList == null) sAdoList = typeof(Sims3.Gameplay.Controllers.LunarCycleManager).GetField("kDisableAfraidOfDarkTraitList", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            TraitNames[] list = AdoList();
            int sims = 0, cowardListed = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.TraitManager == null) continue;
                sims++;
                TraitManager tm = s.TraitManager;
                if (tm.HasElement(TraitNames.Coward) && AdoBlocked(list, delegate (TraitNames t) { return tm.HasElement(t); })) cowardListed++;
            }
            string verdict = !rows || list == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "afraiddarkocc check (switch " + (on ? "on" : "off") + ", list " + (list == null ? "unreadable" : string.Join(",", System.Array.ConvertAll(list, delegate (TraitNames t) { return t.ToString(); })))
                + "): rows=" + rows + "; live: " + sims + " Sims, " + cowardListed + " Cowards with a listed trait; verdict: " + verdict + "; " + counters;
        }
    }
}

using System;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12371. ensorcelroommate [118663-118665, would / fixed / errors], ON: when the last playable Sim of a household dies, EA gives back the Sims
    // he controls as a genie. Its count forgets roommates: with one in the house the controlled Sim is kept, and later he is the only one left.
    // Eleven lines on, EA's own "last Sim" test takes roommates off. [verified, decompiled; IL of the count]
    //
    // The hook sits on the step right before EA's count. EA then finds nobody controlled and goes on to its "last Sim" test, which is right.
    // #1684 hooks BuffEnsorcelled itself (home and household on release); it does its part in the release started here.
    public static partial class Fixes
    {
        const int kGnr = 118663;

        static void ApplyGenieRoommate() { Patch(typeof(GrimReaperSituation), "DeathCheckForAbandonedChildren", new Type[] { typeof(Sim) }, typeof(GnrHook), "CheckHook", "CheckOrig"); }

        // Nobody but the dead Sim, controlled Sims and roommates, and at least one of both.
        internal static bool GnrAlone(Household h, Sim dead)
        {
            if (Household.RoommateManager == null || Household.RoommateManager.IsNPCRoommate(dead)) return false;
            int held = 0, mates = 0;
            foreach (Sim s in h.AllActors)
            {
                if (s == dead) continue;
                if (s.BuffManager != null && s.BuffManager.HasElement(BuffNames.Ensorcelled)) held++;
                else if (Household.RoommateManager.IsNPCRoommate(s)) mates++;
                else return false;
            }
            return held > 0 && mates > 0;  // without a roommate EA's own count is right
        }

        public class GnrHook
        {
            public void CheckHook(Sim sim)
            {
                CheckOrig(sim);
                try
                {
                    // EA asks from two places. The other one is a Sim a pet has saved from death: he is alive
                    Household h = sim == null ? null : sim.Household;
                    if (h == null || !h.IsActive || sim.SimDescription == null || !sim.SimDescription.IsDead || sim.BuffManager == null || sim.BuffManager.HasElement(BuffNames.Ensorcelled) || !GnrAlone(h, sim)) return;
                    if (!ShortcutOn("ensorcelroommate")) { PatchCounters()[kGnr]++; return; }
                    foreach (Sim s in h.AllActors)
                        if (s != sim && s.BuffManager != null && s.BuffManager.HasElement(BuffNames.Ensorcelled)) s.BuffManager.RemoveElement(BuffNames.Ensorcelled);
                    PatchCounters()[kGnr + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { if (PatchCounters()[kGnr + 2]++ < 5) DiagLine("ensorcelroommate: error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace); }
            }
            public void CheckOrig(Sim sim) { }
        }

        // GenieRoommateCheck run: the hook is in. result: the counters (also to ts3native.log).
        public static object GenieRoommateCheck(string what)
        {
            if (what == "run") { int n = EpSwapCount(typeof(GnrHook)); return "ensorcelroommate check: hooks " + n + " of 1; verdict: " + (n == 1 ? "OK" : "UNEXPECTED"); }
            if (what != "result") return "ensorcelroommate <run|result>";
            return SmkLine("ensorcelroommate", kGnr);
        }
    }
}

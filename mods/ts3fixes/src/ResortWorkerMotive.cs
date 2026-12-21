using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // resortworkermotive (tuning kResortWorkerMotive, ON by default: restores EA's intended behavior; docs/2584). EA bug fix
    // [verified, decompiled ResortWorkerSituation.Working]: Init creates the RolePerformObjectService motive and sets
    // Worker.WorkMotive = RolePerformObjectService; CleanUp removes the motive and sets WorkMotive = RolePerformObjectService
    // again (copy-paste). Every sibling service situation (Maid, Repairman, ResortMaintenance, Bartender, Dancer, TimeTraveler,
    // UniversityMascot, the scenario workers) sets CommodityKind.None in CleanUp. InteractionDefinition.Test skips the
    // DisallowAutonomous flag and Autonomy.CheckAvailability for any interaction whose tradeoff satisfies the Sim's WorkMotive,
    // so after its shift the worker keeps passing those checks for the resort bar, front desk and food stand jobs.
    // Fix: after EA's CleanUp, a worker whose WorkMotive is still RolePerformObjectService gets None, as the siblings do.
    // Resort worker NPCs only; nothing teleported, faked or saved differently. The hook goes in only when on at load.
    // Counters [13640] work motives cleared (fixed), [13641] errors, [14530] would: the switch was off at run time and EA's
    // CleanUp left RolePerformObjectService (the same read-only check as the on path, after EA's CleanUp; EA's result stays).
    public static partial class Fixes
    {
        const int kRwmCleared = 13640, kRwmErrors = 13641, kRwmWould = 14530;

        static void ApplyResortWorkerMotive()
        {
            if (!ShortcutOn("resortworkermotive")) return;
            Patch(typeof(ResortWorkerSituation.Working), "CleanUp", typeof(RwmHook), "CleanUpHook", "CleanUpOrig");
        }

        // Agent check: hooks, switch, live Sims still holding the shift motive outside a resort shift, counters.
        public static string ResortWorkerMotiveCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "resortworkermotive result (switch " + (ShortcutOn("resortworkermotive") ? "on" : "off") + "): would "
                    + kRwmWould + "=" + c[kRwmWould] + ", fixed " + kRwmCleared + "=" + c[kRwmCleared] + ", errors " + kRwmErrors + "=" + c[kRwmErrors];
                DiagLine(line);
                return line;
            }
            int stale = 0;
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.WorkMotive == CommodityKind.RolePerformObjectService && !(s.Service is ResortWorker)) stale++;
            }
            catch (Exception) { stale = -1; }
            return "resortworkermotive " + what + ": hooks=" + EpSwapCount(typeof(RwmHook)) + "/1 switch=" + (ShortcutOn("resortworkermotive") ? 1 : 0)
                + " stale=" + stale + " cleared=" + c[kRwmCleared] + " errors=" + c[kRwmErrors];
        }

        // Swapped onto ResortWorkerSituation.Working.CleanUp: `this` is EA's child situation
        public class RwmHook
        {
            public void CleanUpHook()
            {
                CleanUpOrig();
                try
                {
                    // read-only detection, the same off and on (one field read per shift end)
                    ResortWorkerSituation p = ((ResortWorkerSituation.Working)(object)this).Parent;
                    Sim w = p == null ? null : p.Worker;
                    if (!ResortWorkerMotiveCore.Clear(true, w != null, w != null && w.WorkMotive == CommodityKind.RolePerformObjectService)) return;
                    if (!ShortcutOn("resortworkermotive")) { PatchCounters()[kRwmWould]++; return; }
                    w.WorkMotive = CommodityKind.None;
                    PatchCounters()[kRwmCleared]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRwmErrors]++; }
            }
            public void CleanUpOrig() { } // receives ResortWorkerSituation.Working.CleanUp
        }
    }
}

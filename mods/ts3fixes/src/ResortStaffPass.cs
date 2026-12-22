using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.Gameplay;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // resortstaffpass (tuning kResortStaffPass, ON by default: exact performance fix; docs/2800).
    //
    // [verified, decompiled Sims3.Gameplay.Services.ResortWorker] Every staffing pass of the resort services (ResortWorker
    // and ResortWorkerBar, one service per 30 ticks in Services.Simulate) ends in ValidateWorkersInternal(removeOld: false),
    // which runs SimDescription.Find(DesiredSimDescriptionID) once for every staffed resort object in the world, visited
    // or not. Find walks every household's members from the start of Household.sHouseholdList, and a miss adds a world
    // Urnstone query. The desired ids differ per object, so the pass costs one household walk per object.
    // Fix (same results): the pass's ids are looked up in one map built from a single walk that mirrors Find (households in
    // sHouseholdList order, the previous-traveler household skipped as Find skips it outside a vacation start, the first
    // description per id wins, as Find returns the first). An id the map does not hold goes to EA's own Find (urnstones,
    // tutorial and early-departure lists stay EA's). The map is dropped (EA's Find for the rest of the pass) as soon as
    // EA's GetHireableSimDescriptions runs, the only call in the loop that can add descriptions (CreateNewNPCForPool).
    // EA's path is kept whole for removeOld (the daily pool clean-up), edit-in-game, a vacation start and passes over
    // fewer than kRspMinObjects objects (where one map walk saves nothing). Read-only towards Sims: no household rule applies.
    //
    // Counters: [30100] Find calls saved (map hits, switch on), [30101] would save (lookups of passes run with the runtime
    // switch off), [30102] errors (map build failed: EA's body ran), [30103] passes served by the map. Check: ResortStaffPassChecks.cs.
    public static partial class Fixes
    {
        const int kRspSaved = 30100, kRspWould = 30101, kRspErrors = 30102, kRspPasses = 30103;
        const int kRspMinObjects = 3;
        static FieldInfo sRspInfo;

        static void ApplyResortStaffPass()
        {
            if (!ShortcutOn("resortstaffpass")) return;
            sRspInfo = typeof(ResortWorker).GetField("mWorkerInfo", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sRspInfo == null) { AppliedLog().Add("ResortWorker.mWorkerInfo: not found, resortstaffpass not patched"); return; }
            Patch(typeof(ResortWorker), "ValidateWorkersInternal", null, typeof(RspHook), "ValidateHook", "ValidateOrig");
        }

        // Pure (also used by the check): may this pass use the map? EA's body runs for removeOld, edit-in-game, a vacation
        // start (Find then reads the previous-traveler household for traveler ids) and small passes.
        internal static bool RspUseMap(bool removeOld, bool editInGame, bool startingVacation, int objects)
        {
            return !removeOld && !editInGame && !startingVacation && objects >= kRspMinObjects;
        }

        // SimDescription.Find's household walk as one map (valid while GameStates.IsStartingVacation is false): first
        // description per id in sHouseholdList order, previous-traveler household skipped.
        internal static Dictionary<ulong, SimDescription> RspIndex()
        {
            Dictionary<ulong, SimDescription> d = new Dictionary<ulong, SimDescription>();
            foreach (Household h in Household.sHouseholdList)
            {
                if (h.IsPreviousTravelerHousehold) continue;
                foreach (SimDescription sd in h.AllSimDescriptions)
                {
                    ulong id = sd.SimDescriptionId;
                    if (!d.ContainsKey(id)) d[id] = sd;
                }
            }
            return d;
        }

        public class RspHook
        {
            public void ValidateHook(bool removeOld)
            {
                ResortWorker self = (ResortWorker)(object)this;
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> infos = sRspInfo.GetValue(self) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo>;
                List<SimDescription> pool = self.Pool as List<SimDescription>;
                if (infos == null || pool == null || !RspUseMap(removeOld, World.IsEditInGameFromWBMode(), GameStates.IsStartingVacation, infos.Count))
                {
                    ValidateOrig(removeOld);
                    return;
                }
                int[] c = PatchCounters();
                if (!ShortcutOn("resortstaffpass")) { c[kRspWould] += infos.Count; ValidateOrig(false); return; }
                Dictionary<ulong, SimDescription> map;
                try { map = RspIndex(); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRspErrors]++; ValidateOrig(false); return; }
                c[kRspPasses]++;
                // EA's loop (removeOld false), with Find served by the map until the first hire
                foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> item in infos)
                {
                    ulong id = item.Value.DesiredSimDescriptionID;
                    SimDescription sd;
                    if (map != null && map.TryGetValue(id, out sd)) c[kRspSaved]++;
                    else sd = SimDescription.Find(id);
                    if (sd == null || !pool.Contains(sd))
                    {
                        item.Value.DesiredSimDescriptionID = self.GetHireableSimDescriptions(4)[0].SimDescriptionId;
                        map = null;  // GetHireableSimDescriptions may add descriptions: EA's Find from here on
                    }
                }
            }
            public void ValidateOrig(bool removeOld) { } // receives ResortWorker.ValidateWorkersInternal's original body
        }
    }
}

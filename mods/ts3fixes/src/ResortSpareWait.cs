using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // resortsparewait (tuning kResortSpareWait, ON by default: improvement beyond EA's code, bounded to one pass; docs/2811).
    //
    // [verified, decompiled Sims3.Gameplay.Services.ResortWorker.FindAssignmentForObject] Each staffed object keeps a
    // "desired" worker. When that worker's service ended (shift end, the household left, EndService) EA sends them off with
    // SetToLeave; while they still walk off the lot their CreatedSim exists, so the next pass skips them ("CreatedSim == null"
    // test) and FindSimForAssignment hires a spare from the pool. The pass after, the desired worker is free again, EA ends
    // the spare's service (EndService) and hires the desired one: a spare walks in for one pass only to walk out again.
    // Fix, switch on: when the desired worker of an object without a working worker is still on that object's lot (leaving),
    // the object waits one pass instead of hiring a spare. Bounded per object: after one waited pass EA's code runs as it is
    // (the spare is hired if the desired worker is still there), so an object is never left unstaffed longer than one pass.
    // EA's gates (object in world, shift, open resort, owned or visited lot, no moonlighting Sim) are checked first, read
    // only; any of them failing leaves the call to EA. Household Sims are never resort service workers; a desired worker of the
    // active household is left to EA anyway.
    //
    // Counters: [30210] would (switch off: a spare hired while the desired worker was still on the lot leaving),
    // [30211] fixed (one pass waited), [30212] fallback (waited already: EA's hire), [30213] errors.
    public static partial class Fixes
    {
        const int kRswWould = 30210, kRswFixed = 30211, kRswFallback = 30212, kRswErrors = 30213;
        static readonly FieldInfo sRswPool = typeof(Service).GetField("mPool", kInstAll);
        static readonly Dictionary<ObjectGuid, bool> sRswWaited = new Dictionary<ObjectGuid, bool>();

        static void ApplyResortSpareWait()
        {
            if (!ShortcutOn("resortsparewait")) return;
            if (sRswPool == null) { ShortcutLog("resortsparewait: Service.mPool not found, not patched"); return; }
            Patch(typeof(ResortWorker), "FindAssignmentForObject", null, typeof(RswHook1438), "ObjHook", "ObjOrig");
        }

        // Pure (also used by the check): 0 = EA's code, 1 = wait this pass. Waits only in the case and only once per object.
        internal static int RswDecide(bool spareCase, bool on, bool waitedBefore)
        {
            return spareCase && on && !waitedBefore ? 1 : 0;
        }

        // Would EA hire a spare for this object only because its desired worker is still on the lot leaving?
        static bool RswSpareCase(ResortWorker rw, ObjectGuid id, ResortWorker.WorkerInfo info, SetHoursDialog.Shifts shift)
        {
            if (info == null || info.DesiredSimDescriptionID == 0) return false;
            SimDescription want = SimDescription.Find(info.DesiredSimDescriptionID);
            if (want == null || want.CreatedSim == null) return false;  // EA hires the desired worker itself
            Household hh = Household.ActiveHousehold;
            if (want.Household != null && want.Household == hh) return false;
            List<SimDescription> pool = sRswPool.GetValue(rw) as List<SimDescription>;
            if (pool == null || !pool.Contains(want)) return false;  // EA's replace-the-desired branch
            if (info.Situation != null && info.CurrentSimDescriptionID != 0)
            {
                SimDescription cur = SimDescription.Find(info.CurrentSimDescriptionID);
                if (cur != null && rw.IsServiceAssigned(cur)) return false;  // somebody works the object: EA hires nobody here
            }
            GameObject go = GameObject.GetObject(id);
            if (go == null || !go.InWorld) return false;
            ResortStaffedObjectComponent comp = go.ResortStaffedObjectComponent;
            if (comp == null || (shift & comp.Shifts) == 0 || comp.MoonlightingSim != null) return false;
            Lot lot = go.LotCurrent;
            if (lot == null || lot.ResortManager == null || lot.ResortManager.Closed) return false;
            if (want.CreatedSim.LotCurrent != lot) return false;  // left the lot (or elsewhere): a spare is EA's right answer
            if (hh != null && hh.RealEstateManager != null && hh.RealEstateManager.FindProperty(lot) == null && !RswVisited(lot, go)) return false;
            return true;
        }

        // EA's "selectable Sim on the lot, or one using the object" gate. IsSelectable = in the active actor's household, so
        // that household's few Sims are walked instead of the lot.
        static bool RswVisited(Lot lot, GameObject go)
        {
            Sim aa = Sim.ActiveActor;
            if (aa != null && aa.Household != null)
                foreach (Sim s in aa.Household.AllActors)
                    if (s != null && s.IsSelectable && s.LotCurrent == lot) return true;
            foreach (Sim r in go.ReferenceList)
                if (r != null && r.IsSelectable) return true;
            return false;
        }

        public class RswHook1438
        {
            public bool ObjHook(ObjectGuid objectGuid, ResortWorker.WorkerInfo info, SetHoursDialog.Shifts newShift, ref ServiceSituation situation, ref Lot assignedLot, ref Sim createdSim)
            {
                int[] c = PatchCounters();
                try
                {
                    bool spare = RswSpareCase((ResortWorker)(object)this, objectGuid, info, newShift);
                    if (!spare) sRswWaited.Remove(objectGuid);
                    else
                    {
                        bool on = ShortcutOn("resortsparewait");
                        bool waited = sRswWaited.ContainsKey(objectGuid);
                        if (RswDecide(true, on, waited) == 1)
                        {
                            if (sRswWaited.Count > 512) sRswWaited.Clear();  // stale ids of removed objects; never more than one pass lost
                            sRswWaited[objectGuid] = true;
                            c[kRswFixed]++;
                            return false;
                        }
                        sRswWaited.Remove(objectGuid);
                        if (on) c[kRswFallback]++; else c[kRswWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRswErrors]++; }
                return ObjOrig(objectGuid, info, newShift, ref situation, ref assignedLot, ref createdSim);
            }
            public bool ObjOrig(ObjectGuid objectGuid, ResortWorker.WorkerInfo info, SetHoursDialog.Shifts newShift, ref ServiceSituation situation, ref Lot assignedLot, ref Sim createdSim) { return false; } // receives ResortWorker.FindAssignmentForObject's original body
        }
    }
}

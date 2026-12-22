using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // resortstaffall (tuning kResortStaffAll, ON by default: improvement beyond EA's code, bounded; docs/2807).
    //
    // [verified, decompiled Sims3.Gameplay.Services.ResortWorker / Service] Service.Simulate -> CheckForAssignment calls
    // FindAssignment once and loops only while AssignAnother is set (only Maid sets it). ResortWorker.FindAssignment walks a copy
    // of mWorkerInfo (every staffed object in the world, dictionary order) and returns on the first hire. So a resort with a
    // desk and three food stands needs up to four service passes (about 25-30 sim-minutes each) before it is fully staffed,
    // and the main front desk can be last.
    // Fix, switch on: (1) before EA's walk, main front desks (IResortFrontDesk.IsMainDesk) that lack their worker get EA's own
    // FindAssignmentForObject first; (2) after a hire, while another registered object on an owned or visited resort still
    // lacks its worker for the current shift, AssignAnother is set (EA's Maid mechanism), so CheckForAssignment runs again in
    // the same pass. Bounded: at most one extra round per registered object and kRsaMaxRounds per pass; a round without a
    // hire ends the pass (EA's own loop rule). No tuning changed; staff are EA's own NPCs (never household Sims).
    //
    // resortstaffallvalid (kResortStaffAllValid, ON, exact; docs/2807 section Efficiency): EA's FindAssignment ends with
    // ValidateWorkersInternal(false) (one SimDescription.Find + pool test per staffed object in the world). Inside one B1 pass
    // the extra rounds repeat it although nothing it reads can have changed (see ResortStaffAllChecks and the doc), so a
    // repeat in the same pass is skipped. Only reached when resortstaffall is on; hook installed only when both are on.
    //
    // Counters: [30170] would (switch off: a hire while another object still lacked its worker), [30171] extra rounds asked
    // (AssignAnother set), [30172] desk-first hires, [30173] bound hit, [30174] errors; [30360] valid would (repeat seen,
    // switch off), [30361] valid skipped, [30362] valid errors.
    public static partial class Fixes
    {
        const int kRsaWould = 30170, kRsaExtra = 30171, kRsaDesk = 30172, kRsaCapped = 30173, kRsaErrors = 30174;
        const int kRsvWould = 30360, kRsvSaved = 30361, kRsvErrors = 30362;
        const int kRsaMaxRounds = 32;  // hard ceiling per pass, above any real resort's staffed object count

        static readonly FieldInfo sRsaInfo = typeof(ResortWorker).GetField("mWorkerInfo", kInstAll);
        static readonly FieldInfo sRsaPool = typeof(Service).GetField("mPool", kInstAll);
        delegate bool RsaForObjFn(ObjectGuid id, ResortWorker.WorkerInfo info, SetHoursDialog.Shifts shift, ref ServiceSituation situation, ref Lot lot, ref Sim sim);
        static readonly MethodInfo sRsaForObj = typeof(ResortWorker).GetMethod("FindAssignmentForObject", kInstAll);

        // per pass state (a pass = one CheckForAssignment chain; nothing in it yields, so SimClock ticks do not move)
        static long sRsaPassTick = -1;
        static object sRsaPassSvc;
        static int sRsaRounds;
        static bool sRsaValidated;
        static int sRsaPoolN, sRsaInfoN;

        static void ApplyResortStaffAll()
        {
            if (!ShortcutOn("resortstaffall")) return;
            if (sRsaInfo == null || sRsaForObj == null) { ShortcutLog("resortstaffall: ResortWorker members not found, not patched"); return; }
            Patch(typeof(ResortWorker), "FindAssignment", null, typeof(RsaHook), "FindHook", "FindOrig");
            if (ShortcutOn("resortstaffallvalid"))
                Patch(typeof(ResortWorker), "ValidateWorkersInternal", null, typeof(RsaHook), "ValidHook", "ValidOrig");
        }

        // Pure (also used by the check): ask for one more round? Only after a hire, while an object still lacks its worker,
        // within both bounds.
        internal static bool RsaAskAgain(bool hired, bool anotherNeeds, int rounds, int objects)
        {
            return hired && anotherNeeds && rounds < objects && rounds < kRsaMaxRounds;
        }

        // Pure: may a repeated ValidateWorkersInternal(false) in this pass be skipped? Only in a B1 round of the same pass
        // after one already ran, with no staffed object registered since and no Sim taken out of the pool since.
        internal static bool RsvSkip(bool removeOld, bool samePass, bool validated, int poolNow, int poolThen, int infoNow, int infoThen)
        {
            return !removeOld && samePass && validated && poolNow >= poolThen && infoNow <= infoThen;
        }

        static bool RsaSamePass(object svc)
        {
            return sRsaPassSvc == svc && sRsaPassTick == SimClock.CurrentTicks;
        }

        static void RsaStartPass(object svc)
        {
            if (RsaSamePass(svc)) return;
            sRsaPassSvc = svc; sRsaPassTick = SimClock.CurrentTicks; sRsaRounds = 0; sRsaValidated = false;
        }

        // Does this registered object lack its worker for the current shift on an owned or visited resort? EA's own gates of
        // FindAssignmentForObject, read only. lots caches the visited answer per lot inside one call.
        static bool RsaNeeds(ResortWorker rw, ObjectGuid id, ResortWorker.WorkerInfo info, SetHoursDialog.Shifts shift, Dictionary<ulong, bool> lots)
        {
            if (info == null) return false;
            if (info.Situation != null && info.CurrentSimDescriptionID != 0)
            {
                SimDescription cur = SimDescription.Find(info.CurrentSimDescriptionID);
                if (cur != null && (rw.IsServiceAssigned(cur) || cur.CreatedSim != null)) return false;  // working, or just hired (AddAssignment follows)
            }
            GameObject go = GameObject.GetObject(id);
            if (go == null || !go.InWorld) return false;
            ResortStaffedObjectComponent comp = go.ResortStaffedObjectComponent;
            if (comp == null || (shift & comp.Shifts) == 0 || comp.MoonlightingSim != null) return false;
            Lot lot = go.LotCurrent;
            if (lot == null || lot.ResortManager == null || lot.ResortManager.Closed) return false;
            return RsaVisited(lot, go, lots);
        }

        static bool RsaVisited(Lot lot, GameObject go, Dictionary<ulong, bool> lots)
        {
            Household hh = Household.ActiveHousehold;
            if (hh == null || hh.RealEstateManager == null || hh.RealEstateManager.FindProperty(lot) != null) return true;
            bool v;
            if (!lots.TryGetValue(lot.LotId, out v))
            {
                v = false;
                Sim aa = Sim.ActiveActor;  // IsSelectable = in the active actor's household: walk those few Sims, not the lot
                if (aa != null && aa.Household != null)
                    foreach (Sim s in aa.Household.AllActors)
                        if (s != null && s.IsSelectable && s.LotCurrent == lot) { v = true; break; }
                lots[lot.LotId] = v;
            }
            if (v) return true;
            foreach (Sim r in go.ReferenceList)
                if (r != null && r.IsSelectable) return true;
            return false;
        }

        static bool RsaAnyNeeds(ResortWorker rw)
        {
            Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = sRsaInfo.GetValue(rw) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo>;
            if (d == null) return false;
            SetHoursDialog.Shifts shift = ResortWorker.GetShiftForTime(SimClock.CurrentTime());
            Dictionary<ulong, bool> lots = new Dictionary<ulong, bool>();
            foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> kv in d)
                if (RsaNeeds(rw, kv.Key, kv.Value, shift, lots)) return true;
            return false;
        }

        static int RsaCount(ResortWorker rw)
        {
            System.Collections.ICollection d = sRsaInfo.GetValue(rw) as System.Collections.ICollection;
            return d == null ? 0 : d.Count;
        }

        // Desk pre-pass: EA's FindAssignmentForObject for main front desks that lack their worker. True on a hire.
        static bool RsaDeskFirst(ResortWorker rw, ref ServiceSituation situation, ref Lot assignedLot, ref Sim createdSim)
        {
            Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = sRsaInfo.GetValue(rw) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo>;
            if (d == null) return false;
            SetHoursDialog.Shifts shift = ResortWorker.GetShiftForTime(SimClock.CurrentTime());
            Dictionary<ulong, bool> lots = new Dictionary<ulong, bool>();
            List<KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo>> desks = null;
            foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> kv in d)
            {
                IResortFrontDesk desk = GameObject.GetObject(kv.Key) as IResortFrontDesk;
                if (desk == null || !desk.IsMainDesk || !RsaNeeds(rw, kv.Key, kv.Value, shift, lots)) continue;
                if (desks == null) desks = new List<KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo>>();
                desks.Add(kv);  // copy: FindAssignmentForObject may unregister entries, as EA's own walk over a copy allows
            }
            if (desks == null) return false;
            foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> kv in desks)
            {
                ServiceSituation s = null;
                Lot l = null;
                Sim c = null;
                if (((RsaForObjFn)Bind(typeof(RsaForObjFn), rw, sRsaForObj))(kv.Key, kv.Value, shift, ref s, ref l, ref c))  // not Invoke: resortsparewait hooks it
                {
                    situation = s; assignedLot = l; createdSim = c;
                    rw.ValidateWorkersInternal(false);  // as EA's FindAssignment after a hire
                    return true;
                }
            }
            return false;
        }

        public class RsaHook
        {
            public bool FindHook(ref ServiceSituation situation, ref Lot assignedLot, ref Sim createdSim)
            {
                ResortWorker rw = (ResortWorker)(object)this;
                bool on = ShortcutOn("resortstaffall");
                bool hired = false, desk = false;
                int[] c = PatchCounters();
                if (on)
                {
                    try { RsaStartPass(rw); desk = RsaDeskFirst(rw, ref situation, ref assignedLot, ref createdSim); }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kRsaErrors]++; desk = false; }
                }
                if (desk) { c[kRsaDesk]++; hired = true; }
                else hired = FindOrig(ref situation, ref assignedLot, ref createdSim);
                if (!hired) return false;
                try
                {
                    bool another = RsaAnyNeeds(rw);
                    if (!on) { if (another) c[kRsaWould]++; return true; }
                    if (RsaAskAgain(true, another, sRsaRounds, RsaCount(rw))) { sRsaRounds++; c[kRsaExtra]++; rw.AssignAnother = true; }
                    else if (another) c[kRsaCapped]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRsaErrors]++; }
                return true;
            }
            public bool FindOrig(ref ServiceSituation situation, ref Lot assignedLot, ref Sim createdSim) { return false; } // receives ResortWorker.FindAssignment's original body

            public void ValidHook(bool removeOld)
            {
                ResortWorker rw = (ResortWorker)(object)this;
                int[] c = PatchCounters();
                bool skip = false;
                int poolN = -1, infoN = -1;
                try
                {
                    System.Collections.ICollection pool = sRsaPool != null ? sRsaPool.GetValue(rw) as System.Collections.ICollection : null;
                    poolN = pool != null ? pool.Count : -1;
                    infoN = RsaCount(rw);
                    bool same = ShortcutOn("resortstaffall") && RsaSamePass(rw) && sRsaRounds > 0 && poolN >= 0;
                    if (RsvSkip(removeOld, same, sRsaValidated, poolN, sRsaPoolN, infoN, sRsaInfoN))
                    {
                        if (ShortcutOn("resortstaffallvalid")) { c[kRsvSaved]++; skip = true; }
                        else c[kRsvWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRsvErrors]++; skip = false; }
                if (skip) return;
                ValidOrig(removeOld);
                if (!removeOld && RsaSamePass(rw))
                {
                    sRsaValidated = true; sRsaInfoN = RsaCount(rw);
                    System.Collections.ICollection pool = sRsaPool != null ? sRsaPool.GetValue(rw) as System.Collections.ICollection : null;
                    sRsaPoolN = pool != null ? pool.Count : -1;
                }
            }
            public void ValidOrig(bool removeOld) { } // receives ResortWorker.ValidateWorkersInternal's original body
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // prefvenuememo (tuning kPrefVenueMemo, ON by default, exact efficiency; docs/3021).
    //
    // [verified, decompiled Sims3.Gameplay.Autonomy.MetaAutonomyManager, Sims3.Gameplay.Actors.Sim] UpdatePreferredVenuesForSim
    // runs on every trait added or removed (TraitManager), every skill added or removed (SkillManager), a career start
    // (CareerManager), Sim.OnStartup and festival season changes. Each call walks every public meta object (community lots,
    // rabbit holes, home / work / gardening objects) and asks Sim.HasReasonToGoToVenue(IMetaObject): EA's dive-lot rule for a
    // dive lot, then GetTuning(type) and HasReasonToGoToVenue(MetaAutonomyTuning), which loops the Sim's traits
    // (PairedListDictionary.ContainsKey, linear), skills (List.Contains) and career. That last answer depends only on the
    // Sim and the tuning, and many venues share one tuning (every lot and rabbit hole of one venue type).
    // Fix (exact): inside one call the tuning answer is computed once per MetaAutonomyTuning and reused; dive lots still run
    // EA's IMetaObject overload per lot (the dive rule reads the lot). Same venues added and removed in the same order.
    // Deferring the calls during Sim set-up to one rebuild (docs/3021 section 3) is prefvenuedefer below (docs/3408).
    // Off the sim thread ([AutShadow] worker) and with the runtime switch off: EA's method.
    //
    // Counters: [31770] would (calls given to EA's method, runtime switch off), [31771] fixed (calls done by the memo),
    // [31772] errors (EA's method then runs), [31773] tuning answers reused, [31774] check mismatches (PrefVenueMemoCheck).
    public static partial class Fixes
    {
        const int kPvmWould = 31770, kPvmFixed = 31771, kPvmErrors = 31772, kPvmHits = 31773, kPvmMismatch = 31774;
        static MethodInfo sPvmByVenue, sPvmByTuning;  // Sim.HasReasonToGoToVenue(IMetaObject) / (MetaAutonomyTuning), internal
        delegate bool PvmTuningFn(MetaAutonomyTuning t);
        static readonly Dictionary<MetaAutonomyTuning, bool> sPvmMemo = new Dictionary<MetaAutonomyTuning, bool>();  // one call at a time (sim thread)

        static void ApplyPrefVenueMemo()
        {
            sPvdOn = ShortcutOn("prefvenuedefer");
            if (!ShortcutOn("prefvenuememo") && !sPvdOn) return;   // one swap for both switches
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            sPvmByVenue = typeof(Sim).GetMethod("HasReasonToGoToVenue", inst, null, new Type[] { typeof(IMetaObject) }, null);
            sPvmByTuning = typeof(Sim).GetMethod("HasReasonToGoToVenue", inst, null, new Type[] { typeof(MetaAutonomyTuning) }, null);
            if (sPvmByVenue == null || sPvmByTuning == null) { AppliedLog().Add("PrefVenueMemo: Sim.HasReasonToGoToVenue overloads not found, not patched"); return; }
            Patch(typeof(MetaAutonomyManager), "UpdatePreferredVenuesForSim", new Type[] { typeof(Sim) }, typeof(PvmHook), "UpdHook", "UpdOrig");
        }

        // EA's per-venue answers for this Sim, in Autonomy.PublicMetaObjects order, with the tuning answer kept per tuning.
        // hits: tuning answers reused.
        // Autonomy.PublicMetaObjects is EA's List behind an IEnumerable getter; a copy only if that ever changes.
        static List<IMetaObject> PvmVenues()
        {
            IEnumerable<IMetaObject> e = Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects;
            return e as List<IMetaObject> ?? new List<IMetaObject>(e);
        }

        static List<bool> PvmAnswers(Sim sim, List<IMetaObject> venues, out int hits)
        {
            hits = 0;
            PvmTuningFn byTuning = (PvmTuningFn)Fixes.Bind(typeof(PvmTuningFn), sim, sPvmByTuning);
            List<bool> res = new List<bool>(venues.Count);
            sPvmMemo.Clear();
            try
            {
                foreach (IMetaObject v in venues)
                {
                    Lot lot = v as Lot;
                    if (lot != null && lot.IsDivingLot) { res.Add((bool)sPvmByVenue.Invoke(sim, new object[] { v })); continue; }  // EA's dive rule reads the lot
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v.GetMetaAutonomyVenueType());
                    bool r;
                    if (t == null) r = false;
                    else if (sPvmMemo.TryGetValue(t, out r)) hits++;
                    else { r = byTuning(t); sPvmMemo[t] = r; }
                    res.Add(r);
                }
            }
            finally { sPvmMemo.Clear(); }
            return res;
        }

        // EA's AddSimToVenue / RemoveSimFromVenue for each answer, in EA's order.
        static void PvmApply(Sim sim, List<IMetaObject> venues, List<bool> answers)
        {
            for (int i = 0; i < venues.Count; i++)
            {
                if (answers[i]) sim.Autonomy.PreferredVenues[venues[i]] = true;
                else sim.Autonomy.PreferredVenues.Remove(venues[i]);
            }
        }

        // ---- prefvenuedefer (tuning kPrefVenueDefer, ON by default, brief staleness allowed; docs/3408) ----------------------
        // [verified, decompiled TraitManager / SkillManager / CareerManager / Sim.OnStartup callers] One Sim set-up (startup,
        // CAS exit, an aging or a move-in that adds traits and skills one by one) calls UpdatePreferredVenuesForSim once per
        // trait and skill: N full walks of every public venue for one Sim in one frame, each overwriting the last.
        // Fix: the first call for a Sim runs at once, as EA's. A further call for the same Sim before the next simulator step
        // is coalesced: one rebuild for that Sim runs in a one-shot task on the next step, with the Sim's state as it is then.
        // A queued task that never ran (world unload) is noticed 2 s later and its work done inline.
        // Readers in between (meta autonomy, the venue lists) see the list of the first call: brief staleness, allowed by the
        // user (2026-12-22); the final list is EA's. The hook is the memo's swap (ApplyPrefVenueMemo), installed when either switch is on at load.
        // Counters: [34080] would (calls that would be coalesced, runtime switch off), [34081] fixed (calls coalesced), [34082]
        // errors, [34083] deferred rebuilds run. 34084-34089 spare. Check: PrefVenueDeferChecks.cs.
        const int kPvdWould = 34080, kPvdFixed = 34081, kPvdErrors = 34082, kPvdRuns = 34083;
        static readonly int kSwPrefVenueDefer = SwSlot("prefvenuedefer");
        static readonly Dictionary<Sim, bool> sPvdDone = new Dictionary<Sim, bool>();     // rebuilt since the last task step
        static readonly List<Sim> sPvdPending = new List<Sim>();                          // to rebuild on the next step
        static bool sPvdTask, sPvdOn;
        static int sPvdTaskAt;   // System.Environment.TickCount when the task was queued: a task lost to a world unload is noticed after 2 s

        // The swap is ApplyPrefVenueMemo's (installed when either switch is on at load); this only reads the switch again.
        static void ApplyPrefVenueDefer()
        {
            sPvdOn = ShortcutOn("prefvenuedefer");
        }

        // The next simulator step: forget who was rebuilt, rebuild the coalesced Sims once each.
        static void PvdStep()
        {
            sPvdTask = false;
            sPvdDone.Clear();
            if (sPvdPending.Count == 0) return;
            Sim[] todo = sPvdPending.ToArray();
            sPvdPending.Clear();
            foreach (Sim s in todo)
            {
                try
                {
                    if (s == null || s.HasBeenDestroyed || s.Autonomy == null) continue;
                    PatchCounters()[kPvdRuns]++;
                    PvmRebuild(s);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPvdErrors]++; }
            }
        }

        // True: this call was coalesced into the next step's rebuild (nothing to do now).
        public static bool PvdDefer(Sim sim)
        {
            try
            {
                if (OnWorker()) return false;
                if (sPvdTask && unchecked(System.Environment.TickCount - sPvdTaskAt) > 2000) PvdStep();   // queued task never ran (world unload)
                if (!sPvdTask) { Simulator.AddObject(new LoopTask(PvdStep)); sPvdTask = true; sPvdTaskAt = System.Environment.TickCount; }
                if (!sPvdDone.ContainsKey(sim)) { sPvdDone[sim] = true; return false; }
                if (!sPvdOn || !SwOn(kSwPrefVenueDefer)) { PatchCounters()[kPvdWould]++; return false; }
                if (!sPvdPending.Contains(sim)) sPvdPending.Add(sim);
                PatchCounters()[kPvdFixed]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPvdErrors]++; return false; }
        }

        // One rebuild: the memo when it is on, else EA's body.
        static void PvmRebuild(Sim sim)
        {
            if (sPvmByTuning == null || !ShortcutOn("prefvenuememo")) { if (sPvmByTuning != null) PatchCounters()[kPvmWould]++; PvmHook.UpdOrig(sim); return; }
            int[] c = PatchCounters();
            List<IMetaObject> venues;
            List<bool> answers;
            int hits;
            try { venues = PvmVenues(); answers = PvmAnswers(sim, venues, out hits); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPvmErrors]++; PvmHook.UpdOrig(sim); return; }  // EA's method: same answers, or its own exception
            c[kPvmFixed]++;
            c[kPvmHits] += hits;
            PvmApply(sim, venues, answers);
        }

        public class PvmHook
        {
            public static void UpdHook(Sim sim)
            {
                if (sim == null) return;  // EA's first test
                if (OnWorker()) { UpdOrig(sim); return; }
                if (PvdDefer(sim)) return;
                PvmRebuild(sim);
            }
            public static void UpdOrig(Sim sim) { } // receives MetaAutonomyManager.UpdatePreferredVenuesForSim's original body
        }
    }
}

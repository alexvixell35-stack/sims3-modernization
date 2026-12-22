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
    // Not built: deferring the calls during Sim set-up to one rebuild (docs/3021 §3: readers can run between the calls).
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
            if (!ShortcutOn("prefvenuememo")) return;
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

        public class PvmHook
        {
            public static void UpdHook(Sim sim)
            {
                if (sim == null) return;  // EA's first test
                if (sPvmByTuning == null || OnWorker()) { UpdOrig(sim); return; }
                int[] c = PatchCounters();
                if (!ShortcutOn("prefvenuememo")) { c[kPvmWould]++; UpdOrig(sim); return; }
                List<IMetaObject> venues;
                List<bool> answers;
                int hits;
                try { venues = PvmVenues(); answers = PvmAnswers(sim, venues, out hits); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPvmErrors]++; UpdOrig(sim); return; }  // EA's method: same answers, or its own exception
                c[kPvmFixed]++;
                c[kPvmHits] += hits;
                PvmApply(sim, venues, answers);
            }
            public static void UpdOrig(Sim sim) { } // receives MetaAutonomyManager.UpdatePreferredVenuesForSim's original body
        }
    }
}

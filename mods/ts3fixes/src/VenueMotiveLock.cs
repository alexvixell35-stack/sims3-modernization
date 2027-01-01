using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // venuemotivelock (tuning kVenueMotiveLock, ON by default, restores EA intent; docs/2196).
    // venuemotivelockown (tuning kVenueMotiveLockOwn, ON by default, a clear improvement; docs/2196).
    //
    // [verified, decompiled Sim.FreezeVenueSpecificMotivesForNpcs, Sim.OnBecameSelectable, MetaAutonomyManager] When an NPC
    // enters a lot whose venue tuning has the special NPC motive lock (bars, lounges, dance clubs, coffee shop, ...), EA sets
    // each motive of MetaAutonomyManager.kMotiveLockForNpcAtVenuesMotives (Energy, Hygiene) to its value and freezes its
    // decay; when the Sim leaves such a lot the same method restores the decay of those kinds. The method returns on
    // IsSelectable before the restore half, and OnBecameSelectable restores nothing. So an NPC who becomes playable on such a
    // lot (moved in, married in, household switched) keeps Energy and Hygiene frozen (a saved bool) until some unrelated
    // blanket RestoreDecays clears it.
    // Fix: (1) a selectable Sim leaving a lock venue gets the restore half EA's method would give an NPC; (2) a Sim that
    // becomes selectable while on a lock venue gets the lock's kinds restored. Only the lock's kinds are restored, per kind
    // (Motives.RestoreDecay), only kinds that are frozen; never the blanket Motives.RestoreDecays().
    // venuemotivelockown: the decay flag is one bool shared by every freezer, so EA's own restore on leaving also ends a
    // freeze another owner holds (a role or service Sim's). With it on, the method remembers per Sim which lock kinds it
    // froze itself (decay was on before its freeze) and the restore (EA's leave path and the two cases above) ends only
    // those. The memory is not saved: after a load a Sim has none, and the restore falls back to EA's rule (every lock kind).
    //
    // Counters: [29608] would (selectable Sim leaves a lock venue with lock kinds frozen, runtime switch off),
    // [29609] fixed (that case, kinds restored), [29610] would (Sim became selectable on a lock venue with lock kinds frozen,
    // runtime switch off), [29611] fixed (that case), [29612] lock kinds restored (sum of 29609 / 29611 cases and, with
    // venuemotivelockown, EA's NPC leave path), [29613] venuemotivelockown: kinds left frozen because this lock had not frozen
    // them, [29614] venuemotivelockown: restores with no memory for the Sim (after a load), EA's rule used, [29615] errors.
    // Check: VenueMotiveLockChecks.cs.
    public static partial class Fixes
    {
        const int kVmlWouldLeave = 29608, kVmlFixedLeave = 29609, kVmlWouldSel = 29610, kVmlFixedSel = 29611, kVmlKinds = 29612,
            kVmlKept = 29613, kVmlNoMemory = 29614, kVmlErrors = 29615;

        // venuemotivelockown memory: SimDescriptionId -> lock kinds this method froze. Not saved (see above).
        static readonly Dictionary<ulong, List<CommodityKind>> sVmlOwn = new Dictionary<ulong, List<CommodityKind>>();

        static void ApplyVenueMotiveLock()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sVmlOwn.Clear(); };  // locks of the game played before
            if (!ShortcutOn("venuemotivelock")) return;
            Patch(typeof(Sim), "FreezeVenueSpecificMotivesForNpcs", typeof(VmlFreezeHook), "FreezeHook", "FreezeOrig");
            Patch(typeof(Sim), "OnBecameSelectable", typeof(VmlSelectHook), "SelectHook", "SelectOrig");
        }

        static bool VmlLockVenue(Lot lot)
        {
            if (lot == null) return false;
            MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(lot.GetMetaAutonomyVenueType());
            return t != null && t.HasSpecialMotiveLockForNpcs;
        }

        // Pure (also used by the check): which kinds to restore. frozen = lock kinds whose decay is off now; own = the kinds
        // this lock froze (null = unknown or improvement off: EA's rule, every frozen lock kind). Order of frozen kept.
        internal static List<T> VmlToRestore<T>(List<T> frozen, List<T> own, out int kept)
        {
            List<T> r = new List<T>();
            kept = 0;
            foreach (T k in frozen)
            {
                if (own == null || own.Contains(k)) { if (!r.Contains(k)) r.Add(k); }
                else kept++;
            }
            return r;
        }

        static List<CommodityKind> VmlFrozenKinds(Motives m)
        {
            List<CommodityKind> r = new List<CommodityKind>();
            CommodityKind[] kinds = MetaAutonomyManager.kMotiveLockForNpcAtVenuesMotives;
            if (m == null || kinds == null) return r;
            foreach (CommodityKind k in kinds)
            {
                Motive mo = m.GetMotive(k);
                if (mo != null && !mo.HasDecay && !r.Contains(k)) r.Add(k);
            }
            return r;
        }

        // The restore for this lock: per kind, only frozen lock kinds (and with venuemotivelockown only the remembered ones).
        // apply false only counts. Returns the kinds restored (or that would be).
        static int VmlRestore(Sim s, bool apply)
        {
            Motives m = s.Motives;
            List<CommodityKind> frozen = VmlFrozenKinds(m);
            List<CommodityKind> own = null;
            ulong id = s.SimDescription == null ? 0UL : s.SimDescription.SimDescriptionId;
            if (ShortcutOn("venuemotivelockown") && frozen.Count > 0 && !sVmlOwn.TryGetValue(id, out own) && apply) PatchCounters()[kVmlNoMemory]++;
            int kept;
            List<CommodityKind> r = VmlToRestore(frozen, own, out kept);
            if (!apply) return r.Count;
            int[] c = PatchCounters();
            c[kVmlKept] += kept;
            foreach (CommodityKind k in r) m.RestoreDecay(k);
            c[kVmlKinds] += r.Count;
            sVmlOwn.Remove(id);
            return r.Count;
        }

        // Case (1): a selectable Sim leaves a lock venue (EA returns before its restore half). Also called by the check.
        public static bool VmlLeaveCase(Sim s, Lot oldLot)
        {
            if (s == null || s.IsDeer || !s.IsSelectable || s.Motives == null || !VmlLockVenue(oldLot)) return false;
            int[] c = PatchCounters();
            if (!ShortcutOn("venuemotivelock")) { if (VmlRestore(s, false) > 0) c[kVmlWouldLeave]++; return false; }
            if (VmlRestore(s, true) == 0) return false;
            c[kVmlFixedLeave]++;
            return true;
        }

        // Case (2): the Sim became selectable on a lock venue (OnBecameSelectable restores nothing). The repro calls this with
        // the venue lot, as calling OnBecameSelectable on a played Sim rebuilds its managers.
        public static bool VmlSelectCase(Sim s, Lot lot)
        {
            if (s == null || s.IsDeer || !s.IsSelectable || s.Motives == null || !VmlLockVenue(lot)) return false;
            int[] c = PatchCounters();
            if (!ShortcutOn("venuemotivelock")) { if (VmlRestore(s, false) > 0) c[kVmlWouldSel]++; return false; }
            if (VmlRestore(s, true) == 0) return false;
            c[kVmlFixedSel]++;
            return true;
        }

        public class VmlFreezeHook
        {
            public void FreezeHook(Lot oldLot, MetaAutonomyVenueType venueType)
            {
                Sim s = (object)this as Sim;
                bool own = false;
                try
                {
                    if (s != null && !s.IsDeer)
                    {
                        if (s.IsSelectable) { VmlLeaveCase(s, oldLot); }
                        else if (ShortcutOn("venuemotivelock") && ShortcutOn("venuemotivelockown") && s.Motives != null) own = true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmlErrors]++; }
                if (!own) { FreezeOrig(oldLot, venueType); return; }
                // venuemotivelockown, NPC: our restore half (remembered kinds only), then EA's freeze half (oldLot null skips
                // EA's restore half), remembering the kinds that EA's freeze turned off.
                List<CommodityKind> before = null;
                try
                {
                    if (VmlLockVenue(oldLot)) VmlRestore(s, true);
                    before = VmlFrozenKinds(s.Motives);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmlErrors]++; FreezeOrig(oldLot, venueType); return; }
                FreezeOrig(null, venueType);
                try
                {
                    ulong id = s.SimDescription == null ? 0UL : s.SimDescription.SimDescriptionId;
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(venueType);
                    if (t == null || !t.HasSpecialMotiveLockForNpcs) { sVmlOwn.Remove(id); return; }
                    List<CommodityKind> froze = new List<CommodityKind>();
                    foreach (CommodityKind k in VmlFrozenKinds(s.Motives)) if (!before.Contains(k)) froze.Add(k);
                    // put into the world by a load (no old lot, every kind still frozen from before the save): nobody knows who froze them, so no
                    // memory and EA's rule on leaving. An empty memory would mean "not frozen here" and they would stay frozen.
                    if (oldLot == null && froze.Count == 0 && before.Count > 0) { sVmlOwn.Remove(id); return; }
                    sVmlOwn[id] = froze;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmlErrors]++; }
            }
            public void FreezeOrig(Lot oldLot, MetaAutonomyVenueType venueType) { } // receives Sim.FreezeVenueSpecificMotivesForNpcs's original body
        }

        public class VmlSelectHook
        {
            public void SelectHook()
            {
                SelectOrig();
                try
                {
                    Sim s = (object)this as Sim;
                    if (s != null && s.SimDescription != null && !s.SimDescription.IsNeverSelectable) VmlSelectCase(s, s.LotCurrent);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmlErrors]++; }
            }
            public void SelectOrig() { } // receives Sim.OnBecameSelectable's original body
        }
    }
}

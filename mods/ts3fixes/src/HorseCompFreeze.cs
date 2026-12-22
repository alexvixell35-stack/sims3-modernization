using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // horsecompfreeze (tuning kHorseCompFreeze, ON by default, restores EA intent; docs/2197).
    // horsecompfreezekinds (tuning kHorseCompFreezeKinds, ON by default, a clear improvement; docs/2197).
    //
    // [verified, decompiled EquestrianCenter.EnterEquestrianCompetition] InRabbitHole freezes the rider's motives
    // (FreezeRiderMotives: EquestrianCenter.kRiderCommoditiesToFreeze, Fun) and the horse's (FreezeHorseMotives:
    // kHorseCommoditiesToFreeze, Fun), runs the race loop, then calls ResumeMotives on both, a blanket
    // Motives.RestoreDecays(). Cleanup only hides the competition panel. A reset or an error inside the race (Cleanup runs,
    // the rest of InRabbitHole does not) leaves those kinds frozen (a saved bool) until some other restore.
    // Fix: the freezes are remembered per interaction (only the kinds whose decay was on before, so a kind another owner
    // already froze is left to it); EA's normal-path ResumeMotives clears the memory; Cleanup restores, per kind, what is
    // still remembered. Never the blanket RestoreDecays().
    // horsecompfreezekinds: EA's normal-path ResumeMotives is itself a blanket RestoreDecays(), which ends every freeze the
    // rider or horse carries (the decay flag is one bool shared by every freezer). With it on, ResumeMotives restores only the
    // remembered kinds of that Sim.
    //
    // Counters: [29616] would (Cleanup with remembered kinds still frozen, runtime switch off), [29617] fixed (Cleanups that
    // restored), [29618] kinds restored by Cleanup, [29619] horsecompfreezekinds: normal-path resumes done per kind,
    // [29620] kinds already frozen when the competition froze them (left to their owner), [29621-29622] spare, [29623] errors.
    // Check: HorseCompFreezeChecks.cs.
    public static partial class Fixes
    {
        const int kHcfWould = 29616, kHcfFixed = 29617, kHcfKinds = 29618, kHcfResumeKinds = 29619, kHcfOther = 29620, kHcfErrors = 29623;

        static readonly FieldInfo sHcfRider = typeof(EquestrianCenter).GetField("kRiderCommoditiesToFreeze", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sHcfHorse = typeof(EquestrianCenter).GetField("kHorseCommoditiesToFreeze", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        // Per interaction: the (Sim, kind) pairs the competition froze itself. Entries leave at ResumeMotives / Cleanup.
        sealed class HcfFrozen { public Sim Sim; public CommodityKind Kind; }
        static readonly Dictionary<object, List<HcfFrozen>> sHcfMap = new Dictionary<object, List<HcfFrozen>>();

        static void ApplyHorseCompFreeze()
        {
            if (!ShortcutOn("horsecompfreeze")) return;
            if (sHcfRider == null || sHcfHorse == null) { AppliedLog().Add("horsecompfreeze: EquestrianCenter freeze lists not found, not patched"); return; }
            Patch(typeof(EquestrianCenter.EnterEquestrianCompetition), "FreezeRiderMotives", typeof(HcfHook), "RiderHook", "RiderOrig");
            Patch(typeof(EquestrianCenter.EnterEquestrianCompetition), "FreezeHorseMotives", typeof(HcfHook), "HorseHook", "HorseOrig");
            Patch(typeof(EquestrianCenter.EnterEquestrianCompetition), "ResumeMotives", typeof(HcfHook), "ResumeHook", "ResumeOrig");
            Patch(typeof(EquestrianCenter.EnterEquestrianCompetition), "Cleanup", typeof(HcfHook), "CleanupHook", "CleanupOrig");
        }

        // Pure (also used by the check): the kinds a freeze takes over. before = decay on before the freeze, after = decay on
        // after it. A kind the freeze turned off is ours; a kind already off is another owner's (counted in other).
        internal static List<T> HcfTaken<T>(T[] kinds, Predicate<T> before, Predicate<T> after, out int other)
        {
            List<T> r = new List<T>();
            other = 0;
            if (kinds == null) return r;
            foreach (T k in kinds)
            {
                if (r.Contains(k)) continue;
                if (!before(k)) other++;
                else if (!after(k)) r.Add(k);
            }
            return r;
        }

        static bool HcfOn(Sim s, CommodityKind k)
        {
            Motive m = s.Motives == null ? null : s.Motives.GetMotive(k);
            return m == null || m.HasDecay; // no motive: nothing to freeze or restore
        }

        // Before EA's freeze: the kinds of the list whose decay is on (null: nothing to remember).
        static List<CommodityKind> HcfBefore(Sim s, FieldInfo list, out CommodityKind[] kinds)
        {
            kinds = null;
            try
            {
                kinds = list.GetValue(null) as CommodityKind[];
                if (s == null || s.Motives == null || kinds == null) return null;
                List<CommodityKind> was = new List<CommodityKind>();
                foreach (CommodityKind k in kinds) if (HcfOn(s, k)) was.Add(k);
                return was;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHcfErrors]++; return null; }
        }

        // After EA's freeze: remember, for this interaction, the kinds the freeze turned off.
        static void HcfAfter(object ia, Sim s, CommodityKind[] kinds, List<CommodityKind> was)
        {
            if (was == null) return;
            try
            {
                int other;
                List<CommodityKind> taken = HcfTaken(kinds, delegate (CommodityKind k) { return was.Contains(k); }, delegate (CommodityKind k) { return HcfOn(s, k); }, out other);
                PatchCounters()[kHcfOther] += other;
                if (taken.Count == 0) return;
                List<HcfFrozen> l;
                if (!sHcfMap.TryGetValue(ia, out l)) { l = new List<HcfFrozen>(); sHcfMap[ia] = l; }
                foreach (CommodityKind k in taken) l.Add(new HcfFrozen { Sim = s, Kind = k });
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHcfErrors]++; }
        }

        // Removes and returns the remembered kinds of one Sim (s null: every Sim) of this interaction.
        static List<HcfFrozen> HcfTake(object ia, Sim s)
        {
            List<HcfFrozen> r = new List<HcfFrozen>(), l;
            if (ia == null || !sHcfMap.TryGetValue(ia, out l)) return r;
            for (int i = l.Count - 1; i >= 0; i--)
                if (s == null || l[i].Sim == s) { r.Insert(0, l[i]); l.RemoveAt(i); }
            if (l.Count == 0) sHcfMap.Remove(ia);
            return r;
        }

        // Cleanup's part, before EA's Cleanup.
        static void HcfCleanup(object ia)
        {
            List<HcfFrozen> left = HcfTake(ia, null);
            List<HcfFrozen> frozen = new List<HcfFrozen>();
            foreach (HcfFrozen f in left)
                if (f.Sim != null && !f.Sim.HasBeenDestroyed && f.Sim.Motives != null && !HcfOn(f.Sim, f.Kind)) frozen.Add(f);
            if (frozen.Count == 0) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("horsecompfreeze")) { c[kHcfWould]++; return; } // switch flipped off after load: left frozen, as EA does
            foreach (HcfFrozen f in frozen) f.Sim.Motives.RestoreDecay(f.Kind);
            c[kHcfFixed]++;
            c[kHcfKinds] += frozen.Count;
        }

        public class HcfHook
        {
            public void RiderHook(Sim sim)
            {
                CommodityKind[] kinds;
                List<CommodityKind> was = HcfBefore(sim, sHcfRider, out kinds);
                RiderOrig(sim);
                HcfAfter((object)this, sim, kinds, was);
            }
            public void RiderOrig(Sim sim) { } // receives EnterEquestrianCompetition.FreezeRiderMotives's original body

            public void HorseHook(Sim sim)
            {
                CommodityKind[] kinds;
                List<CommodityKind> was = HcfBefore(sim, sHcfHorse, out kinds);
                HorseOrig(sim);
                HcfAfter((object)this, sim, kinds, was);
            }
            public void HorseOrig(Sim sim) { } // receives EnterEquestrianCompetition.FreezeHorseMotives's original body

            public void ResumeHook(Sim sim)
            {
                List<HcfFrozen> mine = null;
                bool kinds = false;
                try
                {
                    mine = HcfTake((object)this, sim);
                    kinds = mine.Count > 0 && sim != null && sim.Motives != null && ShortcutOn("horsecompfreeze") && ShortcutOn("horsecompfreezekinds");
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHcfErrors]++; }
                if (!kinds) { ResumeOrig(sim); return; } // EA's blanket RestoreDecays
                try
                {
                    foreach (HcfFrozen f in mine) sim.Motives.RestoreDecay(f.Kind);
                    PatchCounters()[kHcfResumeKinds]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHcfErrors]++; ResumeOrig(sim); }
            }
            public void ResumeOrig(Sim sim) { } // receives EnterEquestrianCompetition.ResumeMotives's original body

            public void CleanupHook()
            {
                try { HcfCleanup((object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHcfErrors]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { } // receives EnterEquestrianCompetition.Cleanup's original body
        }
    }
}

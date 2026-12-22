using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // malebirthrepush (tuning kMaleBirthRepush, ON by default, restores EA intent; docs/5002). A male alien pregnancy whose
    // birth interaction is lost is never born: either the pregnancy is silently deleted or the man stays pregnant for good.
    //
    // [verified, decompiled BuffMalePregnancy, AlienUtils.MaleHaveBabyHome, Pregnancy.HaveBabyHome, InteractionQueue,
    // BuffManager] At timeout <= 1, BuffInstanceMalePregnancy.OnTimeOutUpdated pauses the MalePregnancy buff (timeout kept
    // at 1) and AddNexts MaleHaveBabyHome, ignoring the result. BuffManager.UpdateBuffs skips paused buffs, and the pause is
    // saved (BuffInstance.mTimeoutPaused), so nothing ever pushes the birth again. Two ways the birth is lost:
    //  (a) the queued or started birth is removed before it made a baby (a reset, a cleared queue, a failed run): the queue
    //      calls HaveBabyHome.Cleanup, which for a man with no newborns removes the MalePregnancy buff, so the pregnancy
    //      ends with no baby (the man's weight goes back, nothing is said);
    //  (b) it is lost without Cleanup (AddNext refused by InteractionInstance.Test, a queue entry dropped at load by
    //      InteractionQueue.OnLoadFixup, a removal while the Sim has ExitReason.SuspensionRequested): the buff stays paused
    //      for good, with the extra weight and the pregnant walk, travel greyed out (TravelUtil), Murphy beds refused.
    // docs/558 F2 (birthroute) fixed the female birth only; male alien births were left unchanged.
    // Fix, with EA's own push (EA's OnTimeOutUpdated re-pushes MaleHaveBabyHome on the next buff tick once the buff is not
    // paused), never deleting the pregnancy:
    //  (a) HaveBabyHome.Cleanup for a man with no newborns who still has the buff and is not destroyed: EA's base Cleanup
    //      without the buff removal, and the buff unpaused, so the birth is pushed again. At most kMbrRetries per Sim per
    //      sim-day, then EA's removal (a birth that can never run, e.g. no home lot, does not loop).
    //  (b) an hourly pass (from world load): an instantiated Sim with the buff paused at timeout <= 1 (the state
    //      OnTimeOutUpdated leaves) and no birth interaction queued or running (HaveBabyHome or its continuation
    //      InternalHaveBabyHome) gets the buff unpaused. The timeout test keeps any other pause of the buff alone.
    // The birth is not cancellable by the player (EA creates it with cancellableByPlayer false), so no player order changes.
    // Counters: [43620] birth recovered (on), [43621] would (a lost birth seen with the runtime switch off), [43622] errors,
    // [43623] (a) recoveries from Cleanup, [43624] (b) recoveries from the hourly pass, [43625] retry budget spent: EA's removal.
    // Check: MaleBirthRepushChecks.cs.
    public static partial class Fixes
    {
        const int kMbrFixed = 43620, kMbrWould = 43621, kMbrErrors = 43622, kMbrCleanup = 43623, kMbrPass = 43624, kMbrSpent = 43625;
        const int kMbrRetries = 3;
        static readonly Dictionary<ulong, int[]> sMbrTries = new Dictionary<ulong, int[]>();  // SimDescriptionId -> { day, tries }
        static readonly Type sMbrInternal = typeof(Pregnancy).GetNestedType("InternalHaveBabyHome", BindingFlags.Public | BindingFlags.NonPublic);
        static AlarmHandle sMbrAlarm = AlarmHandle.kInvalidHandle;

        static void ApplyMaleBirthRepush()
        {
            if (!ShortcutOn("malebirthrepush")) return;
            Patch(typeof(Pregnancy.HaveBabyHome), "Cleanup", Type.EmptyTypes, typeof(MbrHook), "CleanupHook", "CleanupOrig");
        }

        // every world load (from UfTpCleanupWorldLoad, sim thread): the hourly pass, only when the switch was on at load
        static void MaleBirthWorldLoad()
        {
            sMbrTries.Clear();
            if (AlarmManager.Global == null || !ShortcutOn("malebirthrepush")) return;
            if (sMbrAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sMbrAlarm);
            sMbrAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Hours, delegate { try { MbrPass(); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kMbrErrors]++; } },
                1f, TimeUnit.Hours, "Ts3Fixes.MaleBirthRepush", AlarmType.NeverPersisted, null);
        }

        // Pure (also used by the check): is this a lost birth to recover? 0 no, 1 would (off), 2 recover, 3 budget spent.
        internal static int MbrAction(bool on, bool hasBuff, bool paused, float timeout, bool birthQueued, int triesToday)
        {
            if (!hasBuff || !paused || timeout > 1f || birthQueued) return 0;
            if (!on) return 1;
            return triesToday >= kMbrRetries ? 3 : 2;
        }

        static bool MbrBirthQueued(Sim s)
        {
            InteractionQueue q = s.InteractionQueue;
            if (q == null) return false;
            return q.HasInteractionOfType(typeof(Pregnancy.HaveBabyHome)) || (sMbrInternal != null && q.HasInteractionOfType(sMbrInternal));
        }

        static int MbrTriesToday(ulong id, bool spend)
        {
            int day = (int)SimClock.ElapsedTime(TimeUnit.Days);
            int[] t;
            if (!sMbrTries.TryGetValue(id, out t) || t[0] != day) sMbrTries[id] = t = new int[] { day, 0 };
            if (spend) t[1]++;
            return t[1];
        }

        // One Sim: recover the birth when it is lost. fromCleanup: the birth interaction is ending, so "queued" is not
        // asked (it is still in the list) and the buff is treated as paused (EA paused it before pushing).
        static int MbrRecover(Sim s, bool fromCleanup)
        {
            if (s == null || s.HasBeenDestroyed || s.BuffManager == null || s.SimDescription == null) return 0;
            BuffInstance bi = s.BuffManager.GetElement(BuffNames.MalePregnancy);
            int act = MbrAction(ShortcutOn("malebirthrepush"), bi != null, fromCleanup || (bi != null && bi.mTimeoutPaused), bi != null ? bi.TimeoutCount : 2f,
                !fromCleanup && MbrBirthQueued(s), bi != null ? MbrTriesToday(s.SimDescription.SimDescriptionId, false) : 0);
            int[] c = PatchCounters();
            if (act == 1) c[kMbrWould]++;
            else if (act == 3) c[kMbrSpent]++;
            else if (act == 2)
            {
                MbrTriesToday(s.SimDescription.SimDescriptionId, true);
                s.BuffManager.UnpauseBuff(BuffNames.MalePregnancy);  // EA's OnTimeOutUpdated pushes MaleHaveBabyHome on the next buff tick
                c[kMbrFixed]++;
                c[fromCleanup ? kMbrCleanup : kMbrPass]++;
            }
            return act;
        }

        // harness (repro malebirthrepush-force): the hourly pass now, synchronously
        public static string MaleBirthRepushPassNow() { MbrPass(); return "malebirthrepush pass run"; }

        static void MbrPass()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || !s.IsMale || s.BuffManager == null || !s.BuffManager.HasElement(BuffNames.MalePregnancy)) continue;
                MbrRecover(s, false);
            }
        }

        // Derives from HaveBabyHome's base so `base.Cleanup()` below is the non-virtual call EA's Cleanup makes.
        public abstract class MbrHook : Interaction<Sim, Lot>
        {
            public void CleanupHook()
            {
                bool keep = false;
                try
                {
                    Pregnancy.HaveBabyHome h = (Pregnancy.HaveBabyHome)(object)this;
                    Sim a = h.Actor;
                    if (a != null && a.IsMale && (h.mNewborns == null || h.mNewborns.Count == 0)) keep = MbrRecover(a, true) == 2;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMbrErrors]++; keep = false; }
                if (!keep) { CleanupOrig(); return; }
                base.Cleanup();  // EA's Cleanup without RemoveElement(MalePregnancy): the pregnancy is kept and pushed again
            }
            public void CleanupOrig() { } // Pregnancy+HaveBabyHome.Cleanup
        }
    }
}

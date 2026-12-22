using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // buffrefreshfold (tuning kBuffRefreshFold, ON by default, performance; docs/4204).
    //
    // [verified, decompiled Buff] Buff.OnReAddition (the refresh of a buff a Sim already has) posts a 0-second global alarm,
    // AlarmManager.Global.AddAlarm(0, bm.OnBuffsChanged, "Tick Delay Buffs Changed"), every time a refresh extends the timeout or
    // pauses it. Broadcasters refresh every pulse on every Sim in range (EnjoyingMusic, CozyFire, IncenseHolder, Disgusted), so one
    // Sim can stack several such alarms in one sim tick, and each raises BuffManager.BuffsChanged (the UI buff event) again.
    // Fix: while one of these alarms is posted for a BuffManager and has not fired in the same sim tick, a further refresh does
    // not post another one; the pending one still raises the event once, after all of them. The refresh itself (timeout,
    // origin, pause) is EA's, line for line. A pending entry from an earlier tick never folds, so an alarm lost to a Sim reset
    // cannot block later ones. 20 buff overrides call base.OnReAddition and get the same fold.
    // Not done (lead C3 part 2): BuffManager.AddBuff clones the new buff before the refresh path throws the clone away; that
    // needs an AddBuff rewrite and is left to the BuffManager allocation work.
    //
    // Counters: [38840] alarms folded, [38841] errors, [38842] would (an alarm that would fold was posted with the runtime switch
    // off). Check: BuffRefreshFoldChecks.cs.
    public static partial class Fixes
    {
        const int kBrfFixed = 38840, kBrfErrors = 38841, kBrfWould = 38842;
        static readonly Dictionary<BuffManager, long> sBrfPending = new Dictionary<BuffManager, long>();  // posted, not yet fired: sim tick
        static bool sBrfReady;

        static void ApplyBuffRefreshFold()
        {
            if (!ShortcutOn("buffrefreshfold")) return;
            sBrfReady = Patch(typeof(Buff), "OnReAddition",
                new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(BuffInstance), typeof(BuffNames), typeof(Origin), typeof(bool) },
                typeof(BrfHook), "ReAddHook", "ReAddOrig");
            if (sBrfReady) World.OnWorldQuitEventHandler += delegate { sBrfPending.Clear(); };
        }

        // Pure (also used by the check): does this refresh fold into the pending alarm?
        internal static bool BrfFold(bool hasPending, long pendingTick, long nowTick)
        {
            return hasPending && pendingTick == nowTick;
        }

        // Posts the "Tick Delay Buffs Changed" alarm unless one for bm is pending in this tick (on), and counts.
        internal static void BrfPost(BuffManager bm)
        {
            int[] c = PatchCounters();
            long now = SimClock.CurrentTicks, t;
            bool fold = false;
            try { fold = BrfFold(sBrfPending.TryGetValue(bm, out t), t, now); }
            catch (Exception) { c[kBrfErrors]++; }
            if (fold)
            {
                if (ShortcutOn("buffrefreshfold")) { c[kBrfFixed]++; return; }
                c[kBrfWould]++;
            }
            sBrfPending[bm] = now;
            BuffManager m = bm;
            AlarmManager.Global.AddAlarm(0f, TimeUnit.Seconds, delegate { sBrfPending.Remove(m); m.OnBuffsChanged(); },
                "Tick Delay Buffs Changed", AlarmType.DeleteOnReset, bm.Actor);
        }

        public class BrfHook
        {
            // EA's Buff.OnReAddition, with the alarm post routed through BrfPost.
            public bool ReAddHook(BuffManager bm, BuffInstance existingBuff, BuffInstance newBuff, BuffNames guid, Origin origin, bool timeoutPaused)
            {
                if (newBuff.mEffectValue > existingBuff.mEffectValue)
                {
                    if (existingBuff.mBuff.BuffGuid != guid) bm.RemoveElement((ulong)guid, false);
                    bm.RemoveElement((ulong)existingBuff.mBuff.BuffGuid, false);
                    return false;
                }
                if (existingBuff.mTimeoutCount != -1f)
                {
                    bool changed = false;
                    if (existingBuff.mTimeoutCount < newBuff.mTimeoutCount)
                    {
                        existingBuff.mTimeoutCount = newBuff.mTimeoutCount;
                        existingBuff.mBuffOrigin = origin;
                        changed = true;
                    }
                    if (timeoutPaused && !existingBuff.mTimeoutPaused) changed = true;
                    existingBuff.mTimeoutPaused |= timeoutPaused;
                    if (changed) BrfPost(bm);
                }
                return true;
            }
            public bool ReAddOrig(BuffManager bm, BuffInstance existingBuff, BuffInstance newBuff, BuffNames guid, Origin origin, bool timeoutPaused) { return false; } // receives Buff.OnReAddition's original header
        }
    }
}

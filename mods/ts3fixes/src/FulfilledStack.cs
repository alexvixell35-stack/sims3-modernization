using System;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fulfilledstack (tuning kFulfilledStack, ON by default, restores EA intent; docs/2901).
    //
    // [verified, decompiled ActiveDreamNode.OnCompletion / BuffFulfilled / BuffManager.AddBuff / Buff.OnReAddition] When a promised
    // wish completes and the Sim already has the Fulfilled moodlet, EA stacks it while
    //   mEffectValue < Buff.EffectValue + kFulfilledBuffStackTimes * kFulfilledBuffStackMoodValue
    // by re-adding it at mEffectValue + kFulfilledBuffStackMoodValue. But mEffectValue is in multiplied units: BuffFulfilled.OnAddition
    // multiplies value and timeout by kFulfilledMultiplier (2.5) once the lifetime wish is done, and EffectValueForSim multiplies by
    // TraitTuning.OverEmotionalTraitMoodMultiplier for Over-Emotional Sims. After the lifetime wish the first Fulfilled (2.5 x base)
    // already passes the cap, so the moodlet never grows again and is never renewed; and at the cap (any Sim) nothing is added, so
    // the timer is not refreshed either, although EA's tunable comment says "0 means no increase in mood, only timer refresh".
    // Fix (after EA's OnCompletion, only when EA left the moodlet untouched): compare in base units (value / the multipliers EA
    // applied) and either stack one step through EA's own remove + AddElement (EA's OnAddition and EffectValueForSim multiply it
    // again, as for any stack) or, at the cap, refresh the timer to the instance's full EA timeout (tuned timeout x the LTW
    // multiplier, as OnAddition gives it) and tell the BuffManager as EA's OnReAddition does. The Very Fulfilled moodlet (lifetime wish
    // reward) is left alone. No tuning value changes; all Sims.
    //
    // Counters: [30410] stacked, [30411] timer refreshed at the cap, [30412] would (runtime switch off: EA left it), [30413] errors.
    public static partial class Fixes
    {
        const int kFstStacked = 30410, kFstRefreshed = 30411, kFstWould = 30412, kFstErrors = 30413;
        internal const int kFstNone = 0, kFstStack = 1, kFstRefresh = 2;

        static void ApplyFulfilledStack()
        {
            if (!ShortcutOn("fulfilledstack")) return;
            Patch(typeof(ActiveDreamNode), "OnCompletion", Type.EmptyTypes, typeof(FstHook), "DoneHook", "DoneOrig");
        }

        // Pure (also used by the check): what to do with a Fulfilled moodlet EA left untouched. value = its mEffectValue, mult = the
        // multipliers EA applied to it, baseValue = the buff's tuned EffectValue. newBase = the base value to re-add when stacking.
        internal static int FstDecide(int value, float mult, int baseValue, int stackTimes, int stackValue, out int newBase)
        {
            newBase = 0;
            if (mult <= 0f || stackTimes < 0) return kFstNone;
            int b = (int)Math.Round(value / mult);
            int cap = baseValue + stackTimes * stackValue;
            if (stackTimes > 0 && stackValue > 0 && b < cap) { newBase = Math.Min(b + stackValue, cap); return kFstStack; }
            return kFstRefresh;
        }

        static float FstMult(Sim s, out float ltw)
        {
            ltw = s.SimDescription != null && s.SimDescription.HasCompletedLifetimeWish ? DreamsAndPromisesManager.kFulfilledMultiplier : 1f;
            float emo = s.TraitManager != null && s.TraitManager.HasElement(TraitNames.OverEmotional) ? TraitTuning.OverEmotionalTraitMoodMultiplier : 1f;
            return ltw * emo;
        }

        // The Fulfilled instance EA's else-if branch would look at, or null when that branch is not taken.
        static BuffFulfilled.BuffInstanceFulfilled FstBranch(ActiveDreamNode n)
        {
            Sim s = n == null ? null : n.Owner;
            if (s == null || !n.IsPromised || s.BuffManager == null || s.SimDescription == null) return null;
            if (n.IsMajorWish && !s.SimDescription.HasCompletedLifetimeWish) return null; // EA's lifetime wish branch (Very Fulfilled)
            BuffFulfilled.BuffInstanceFulfilled bi = s.BuffManager.GetElement(BuffNames.Fulfilled) as BuffFulfilled.BuffInstanceFulfilled;
            if (bi == null || bi.mBuff == null || bi.mBuffName == BuffFulfilled.kVeryFulfilledName) return null; // Very Fulfilled untouched
            return bi;
        }

        static void FstAfter(Sim s, BuffFulfilled.BuffInstanceFulfilled before, int valueBefore)
        {
            int[] c = PatchCounters();
            try
            {
                if (s == null || s.BuffManager == null) return;
                BuffInstance now = s.BuffManager.GetElement(BuffNames.Fulfilled);
                if (!object.ReferenceEquals(now, before) || before.mEffectValue != valueBefore) return; // EA stacked (or something else changed it)
                float ltw;
                float mult = FstMult(s, out ltw);
                int newBase;
                int d = FstDecide(before.mEffectValue, mult, before.mBuff.EffectValue, BuffFulfilled.kFulfilledBuffStackTimes, BuffFulfilled.kFulfilledBuffStackMoodValue, out newBase);
                if (d == kFstNone) return;
                float full = before.mBuff.TimeoutSimMinutes * ltw;
                if (d == kFstRefresh && (before.mTimeoutCount == -1f || before.mTimeoutCount >= full)) return; // nothing to refresh
                if (!ShortcutOn("fulfilledstack")) { c[kFstWould]++; return; } // runtime switch off: EA's result kept
                if (d == kFstStack)
                {
                    s.BuffManager.RemoveElement(BuffNames.Fulfilled); // as EA's OnReAddition does before a bigger value goes in
                    s.BuffManager.AddElement(BuffNames.Fulfilled, newBase, Origin.FromCompletingPromisedWish);
                    c[kFstStacked]++;
                }
                else
                {
                    before.mTimeoutCount = full;
                    before.mBuffOrigin = Origin.FromCompletingPromisedWish;
                    AlarmManager.Global.AddAlarm(0f, TimeUnit.Seconds, s.BuffManager.OnBuffsChanged, "Tick Delay Buffs Changed", AlarmType.DeleteOnReset, s);
                    c[kFstRefreshed]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFstErrors]++; }
        }

        public class FstHook
        {
            public void DoneHook()
            {
                ActiveDreamNode n = (ActiveDreamNode)(object)this;
                BuffFulfilled.BuffInstanceFulfilled bi = null;
                int v = 0;
                Sim s = null;
                try { bi = FstBranch(n); if (bi != null) { v = bi.mEffectValue; s = n.Owner; } }
                catch (ResetException) { throw; }
                catch (Exception) { bi = null; PatchCounters()[kFstErrors]++; }
                DoneOrig();
                if (bi != null) FstAfter(s, bi, v);
            }
            public void DoneOrig() { } // receives ActiveDreamNode.OnCompletion's original body
        }

        // FulfilledStackCheck run: decision rows (LTW first wish stacks, cap refreshes, stack times 0 refreshes, Over-Emotional in base
        //   units, bad input does nothing).
        //   result  one line "fulfilledstack result (switch on|off): stacked 30410=, refreshed 30411=, would 30412=, errors 30413="
        //           (also to ts3native.log for the queue's logRequire)
        public static object FulfilledStackCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("fulfilledstack");
            string counters = "stacked 30410=" + c[kFstStacked] + ", refreshed 30411=" + c[kFstRefreshed] + ", would 30412=" + c[kFstWould] + ", errors 30413=" + c[kFstErrors];
            if (what == "result")
            {
                string line = "fulfilledstack result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "fulfilledstack <run|result>";
            int nb;
            bool rows = FstDecide(37, 2.5f, 15, 2, 5, out nb) == kFstStack && nb == 20           // LTW done, first Fulfilled (15 x 2.5): stacks
                && FstDecide(50, 2.5f, 15, 2, 5, out nb) == kFstStack && nb == 25                 // second step (20 x 2.5)
                && FstDecide(62, 2.5f, 15, 2, 5, out nb) == kFstRefresh                           // LTW at the cap (25 x 2.5): refresh
                && FstDecide(25, 1f, 15, 2, 5, out nb) == kFstRefresh                             // at the cap: refresh only
                && FstDecide(15, 1f, 15, 0, 5, out nb) == kFstRefresh                             // stack times 0: "only timer refresh"
                && FstDecide(23, 1.25f, 15, 2, 5, out nb) == kFstStack && nb == 23                // Over-Emotional 18.75 -> base 18, +5
                && FstDecide(10, 0f, 15, 2, 5, out nb) == kFstNone;                               // bad multiplier
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "fulfilledstack check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}

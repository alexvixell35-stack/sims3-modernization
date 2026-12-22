using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // poolsafelatch (tuning kPoolSafeLatch, ON by default: user rule 2026-12-22 for water / swim / dive fixes; docs/2148).
    // EA bug fix.
    //
    // [verified, decompiled WaterSlide / DivingBoard.TestRoutabilitySafety] The "is the pool exit reachable" verdict is one
    // route plan from the ASKING Sim's position to a 2-4 m ring around the landing slot, but it is stored on the object for
    // every Sim: mIsRouteSafe, with mIsRouteSafeDirtyCache cleared after a success or after the sixth failure
    // (mRouteAttempts > 5). Only OnExitBuildBuyMode asks again. The askers are Slide.Run / Dive.Run and IsAllowedThrough
    // (the portal test of any Sim on the lot), so six asks from Sims that cannot reach the pool from where they stand
    // (another floor, a locked room, the far side of a fence) switch the slide or board off for everybody until the player
    // opens and leaves Build/Buy: Run then plays a route failure for Sims standing right next to it.
    // Fix: a latched "unsafe" verdict is kept for kPslHoldMinutes sim-minutes; the next ask after that puts EA's cache back
    // to its start state (dirty, 0 attempts, exactly what OnExitBuildBuyMode does) and runs EA's method again, so the
    // verdict is EA's own plan for the Sim asking now. A latched "safe" verdict is left alone. All Sims: the answer is
    // EA's computation, made again.
    //
    // Counters: [28648] latched verdicts asked again, [28649] of those now safe, [28650] would ask again with the switch
    // off (once per hold time), [28651] errors, [28652] unsafe latches seen. Check: PoolSafeLatchChecks.cs.
    public static partial class Fixes
    {
        const int kPslReask = 28648, kPslSafe = 28649, kPslWould = 28650, kPslErrors = 28651, kPslLatched = 28652;
        internal const float kPslHoldMinutes = 30f;  // ours, not EA tuning
        static readonly Dictionary<ulong, long> sPslLatch = new Dictionary<ulong, long>();  // object -> sim ticks when its unsafe latch was first seen
        static readonly FieldInfo sPslSlideDirty = typeof(WaterSlide).GetField("mIsRouteSafeDirtyCache", kInstAll), sPslSlideTries = typeof(WaterSlide).GetField("mRouteAttempts", kInstAll);
        static readonly FieldInfo sPslBoardDirty = typeof(DivingBoard).GetField("mIsRouteSafeDirtyCache", kInstAll), sPslBoardTries = typeof(DivingBoard).GetField("mRouteAttempts", kInstAll);

        static void ApplyPoolSafeLatch()
        {
            if (sPslSlideDirty == null || sPslSlideTries == null || sPslBoardDirty == null || sPslBoardTries == null)
            {
                AppliedLog().Add("poolsafelatch: not found: mIsRouteSafeDirtyCache / mRouteAttempts of WaterSlide or DivingBoard");
                return;
            }
            Patch(typeof(WaterSlide), "TestRoutabilitySafety", new Type[] { typeof(Sim) }, typeof(PslSlideHook), "TestHook", "TestOrig");
            Patch(typeof(DivingBoard), "TestRoutabilitySafety", new Type[] { typeof(Sim) }, typeof(PslBoardHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): ask again? Only a latched (not dirty) unsafe verdict held for the hold time.
        internal static bool PslReask(bool eaSafe, bool dirty, long heldTicks, long holdTicks)
        {
            return !eaSafe && !dirty && heldTicks >= holdTicks;
        }

        // After EA answered "unsafe": true = EA's cache was put back to its start state, call EA's method again.
        static bool PslAfterUnsafe(GameObject o, FieldInfo dirty, FieldInfo tries)
        {
            int[] c = PatchCounters();
            try
            {
                ulong id = o.ObjectId.Value;
                if ((bool)dirty.GetValue(o)) { sPslLatch.Remove(id); return false; }  // EA is still inside its six tries
                long now = SimClock.CurrentTicks, at;
                if (!sPslLatch.TryGetValue(id, out at) || now < at)
                {
                    if (sPslLatch.Count >= 512) sPslLatch.Clear();  // bounded
                    sPslLatch[id] = now;
                    c[kPslLatched]++;
                    return false;
                }
                if (!PslReask(false, false, now - at, SimClock.ConvertToTicks(kPslHoldMinutes, TimeUnit.Minutes))) return false;
                if (!ShortcutOn("poolsafelatch")) { sPslLatch[id] = now; c[kPslWould]++; return false; }
                dirty.SetValue(o, true);
                tries.SetValue(o, 0);
                sPslLatch.Remove(id);
                c[kPslReask]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPslErrors]++; }
            return false;
        }

        static void PslSafe(GameObject o)
        {
            try { if (sPslLatch.Count > 0) sPslLatch.Remove(o.ObjectId.Value); }
            catch (Exception) { PatchCounters()[kPslErrors]++; }
        }

        public class PslSlideHook
        {
            public bool TestHook(Sim sim)
            {
                bool r = TestOrig(sim);
                GameObject o = (GameObject)(object)this;
                if (r) { PslSafe(o); return true; }
                if (!PslAfterUnsafe(o, sPslSlideDirty, sPslSlideTries)) return false;
                r = TestOrig(sim);
                if (r) PatchCounters()[kPslSafe]++;
                return r;
            }
            public bool TestOrig(Sim sim) { return false; } // receives WaterSlide.TestRoutabilitySafety's original header
        }

        public class PslBoardHook
        {
            public bool TestHook(Sim sim)
            {
                bool r = TestOrig(sim);
                GameObject o = (GameObject)(object)this;
                if (r) { PslSafe(o); return true; }
                if (!PslAfterUnsafe(o, sPslBoardDirty, sPslBoardTries)) return false;
                r = TestOrig(sim);
                if (r) PatchCounters()[kPslSafe]++;
                return r;
            }
            public bool TestOrig(Sim sim) { return false; } // receives DivingBoard.TestRoutabilitySafety's original header
        }
    }
}

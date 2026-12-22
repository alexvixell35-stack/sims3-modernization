using System;
using Sims3.Gameplay.Controllers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // resortbubbleprice (tuning kResortBubblePrice, ON by default: exact performance fix; docs/2802).
    //
    // [verified, decompiled Sims3.Gameplay.Controllers.ResortManager] ThoughtBubbleFeedbackAlarmCallback (the static
    // ThoughtBubbleCheck alarm, every 10-30 sim-minutes, for every resort; it does work only for a resort the active
    // household owns, Lot.IsControllable) starts with `expenses = GetExpenses()`, sums the staffed objects'
    // MoonlightingAdjustment and calls GetPricePerRoom(expenses - moonlighting, maxOccupancy), whose result is dropped:
    // nothing else in the callback reads `expenses` or the price. GetExpenses() is an IResortScoreObject lot scan with the
    // upkeep and wage getters of every resort object (pure reads: tuning arrays indexed by the object's quality, shifts and
    // moonlighting hours) plus the maintenance wages; it writes nothing.
    // Fix (same results): while that callback runs for a manager, its one GetExpenses() call returns 0 at once instead of
    // scanning the lot (the value only fed the dropped price). Every other GetExpenses() caller (Refresh, GetProfit, the
    // expense dialog) is EA's path. The MoonlightingAdjustment scan stays (it is inline in the callback; skipping it would
    // need a copy of EA's callback). Read-only towards Sims: no household rule applies.
    // Not fixed, documented only: EA meant a price thought bubble (GetCurrentOccupancy's PriceFeedback Bargain / Fair /
    // Expensive) and never added it; no icon pair for it is named in the code.
    //
    // Counters: [30120] GetExpenses scans saved (switch on), [30121] would save (runtime switch off), [30122] errors.
    // Check: ResortBubblePriceChecks.cs.
    public static partial class Fixes
    {
        const int kRbpSaved = 30120, kRbpWould = 30121, kRbpErrors = 30122;
        static ResortManager sRbpMgr;  // the manager whose ThoughtBubbleFeedbackAlarmCallback runs and has not yet asked GetExpenses()

        static void ApplyResortBubblePrice()
        {
            if (!ShortcutOn("resortbubbleprice")) return;
            // GetExpenses() first: the callback hook alone only marks the manager
            if (!Patch(typeof(ResortManager), "GetExpenses", Type.EmptyTypes, typeof(RbpExpHook), "ExpHook", "ExpOrig")) return;
            Patch(typeof(ResortManager), "ThoughtBubbleFeedbackAlarmCallback", null, typeof(RbpCbHook), "CbHook", "CbOrig");
        }

        // Pure (also used by the check): does this GetExpenses() call return 0 without the scan? Only the first call
        // inside the bubble callback of the same manager, with the switch on.
        internal static bool RbpSkip(bool inCallbackOfThis, bool on)
        {
            return inCallbackOfThis && on;
        }

        public class RbpCbHook
        {
            public void CbHook()
            {
                ResortManager prev = sRbpMgr;
                sRbpMgr = (ResortManager)(object)this;
                try { CbOrig(); }
                finally { sRbpMgr = prev; }
            }
            public void CbOrig() { } // receives ResortManager.ThoughtBubbleFeedbackAlarmCallback's original body
        }

        public class RbpExpHook
        {
            public float ExpHook()
            {
                if (sRbpMgr == null || !ReferenceEquals(sRbpMgr, this)) return ExpOrig();
                sRbpMgr = null;  // one shot: the callback's only GetExpenses() call is the dropped one
                int[] c = PatchCounters();
                bool skip = false;
                try { skip = RbpSkip(true, ShortcutOn("resortbubbleprice")); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRbpErrors]++; }
                if (skip) { c[kRbpSaved]++; return 0f; }  // the value fed only GetPricePerRoom, whose result EA drops
                c[kRbpWould]++;
                return ExpOrig();
            }
            public float ExpOrig() { return 0f; } // receives ResortManager.GetExpenses()'s original body
        }
    }
}

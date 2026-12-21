using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // repomanlot (tuning kRepomanLot; docs/2515). EA bug fix.
    //
    // [verified, decompiled RepomanSituation] The repo man's situation keeps the household it collects from
    // (mHouseholdToReproFrom, set in the constructor; DelinquencyValue reads its DelinquentFunds). He waits about an hour
    // (WaitToRoute, Repoman.kDelayBeforeArriving) before he drives over. A move-out in that hour runs
    // Services.ClearServicesForLot, which clears only the request, not the running situation. On arrival
    // InitialRepomanNotifications.Init reads Lot.Household.IsActive with no null test and RepoWithRegularRouting.Init reads
    // Lot.Household.Sims: on an empty lot that throws, and the reset leaves him in RouteToLot, which has no timer, so he
    // stands on the empty lot for good. If another household moved in, he takes the new family's furniture for the old
    // household's debt, and the debt is never reduced (LoopDelegate reads Target.LotCurrent.Household, the new one).
    //
    // Fix: a hook on both Inits. When the lot's household is not the one he came for (gone or replaced), EA's
    // RepomanSituation.SetToLeave runs instead (his own Leave state). Otherwise EA's body. He is never a household Sim;
    // no player order is touched.
    //
    // Counters: [13290] left on arrival (household gone), [13291] left on arrival (another household lives there),
    // [13292] errors, [14290] would: the switch is off at run time and he arrives for a household that is gone or replaced
    // (the detection is read-only; EA's body runs).
    // Check: RepomanLotChecks.cs.
    public static partial class Fixes
    {
        const int kRlGone = 13290, kRlOther = 13291, kRlErrors = 13292, kRlWould = 14290;

        static readonly FieldInfo sRlHousehold = typeof(RepomanSituation).GetField("mHouseholdToReproFrom", kInstAll);

        static void ApplyRepomanLot()
        {
            if (!ShortcutOn("repomanlot")) return;
            if (sRlHousehold == null) { PatchCounters()[kRlErrors]++; return; }
            Type[] a = new Type[] { typeof(RepomanSituation) };
            Patch(typeof(RepomanSituation.InitialRepomanNotifications), "Init", a, typeof(RlNoticeHook), "InitHook", "InitOrig");
            Patch(typeof(RepomanSituation.RepoWithRegularRouting), "Init", a, typeof(RlRepoHook), "InitHook", "InitOrig");
        }

        // Pure (also used by the check): 0 = EA's body, 1 = leave (household gone), 2 = leave (another household).
        internal static int RlVerdict(bool lotHasHousehold, bool sameHousehold)
        {
            return !lotHasHousehold ? 1 : sameHousehold ? 0 : 2;
        }

        // True when the repo man was sent away.
        static bool RlLeave(RepomanSituation parent)
        {
            if (parent == null || parent.Lot == null) return false;
            try
            {
                Household now = parent.Lot.Household;
                int v = RlVerdict(now != null, now == sRlHousehold.GetValue(parent) as Household);
                if (v == 0) return false;
                if (!ShortcutOn("repomanlot")) { PatchCounters()[kRlWould]++; return false; }
                parent.SetToLeave();
                PatchCounters()[v == 1 ? kRlGone : kRlOther]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRlErrors]++; return false; }
        }

        public class RlNoticeHook
        {
            public void InitHook(RepomanSituation parent)
            {
                if (RlLeave(parent)) return;
                InitOrig(parent);
            }
            public void InitOrig(RepomanSituation parent) { } // receives RepomanSituation.InitialRepomanNotifications.Init's original body
        }

        public class RlRepoHook
        {
            public void InitHook(RepomanSituation parent)
            {
                if (RlLeave(parent)) return;
                InitOrig(parent);
            }
            public void InitOrig(RepomanSituation parent) { } // receives RepomanSituation.RepoWithRegularRouting.Init's original body
        }
    }
}

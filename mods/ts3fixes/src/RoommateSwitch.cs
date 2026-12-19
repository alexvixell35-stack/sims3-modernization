using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // roommateswitch / roommateswitchhh (docs/2131): EA keeps one roommate service per world (Household.sRoommateManager:
    // its mRoommates list, mAcceptingRoommates and the 9:00 RoommateValidation alarm) and never hands it over when the
    // player switches the active household (Edit Town "Change Active Household"): no caller outside moving, eviction and
    // the University trip home touches it [verified, decompiled: every RoommateManager call site]. So once household A
    // took roommates and the player switches to household B, the daily RoommateValidation runs for B: it moves new
    // strangers into B (up to A's roommate cap, counting A's roommates), pays B every Friday A's roommate count times
    // B's own lot rent, and B's phone "stop accepting roommates (kick)" throws A's roommates out of A into the townie pool
    // (KickExistingRoommates). EA's own rule is one service per active household (CanControlRoommateServices,
    // OnHouseholdEvicted and the move path all test the active household).
    // Fix: while the listed roommates are all Sims of another household (none with the active one, at least one found),
    // RoommateValidation is skipped (A's service waits, untouched, until A is played again) and KickExistingRoommates
    // leaves A's roommates where they are (B's stop still ends the service, as EA's StopAcceptingRoommates sets that
    // before it kicks). Nothing is written: the fix only keeps EA from changing B and A. An empty list is EA's (it cannot
    // be told from B's own new service); so is a list of ids that resolve to nobody. Swapped only when kRoommateSwitch is
    // True at load; acts with roommateswitch and roommateswitchhh both on (household data), counts "would" otherwise.
    // Counters: [10550] validations paused, [10551] kicks kept, [10552] validations that would pause (switches off),
    // [10553] kicks that would be kept, [10554] errors (10555-10559 spare; block 10550-10599, fixes-10550).
    public static partial class Fixes
    {
        static readonly FieldInfo sRswList = typeof(RoommateManager).GetField("mRoommates", kInstAll);

        static void ApplyRoommateSwitch()
        {
            if (!Instantiator.kRoommateSwitch) return;
            if (sRswList == null) { AppliedLog().Add("roommateswitch: RoommateManager.mRoommates not found, not patched"); return; }
            Patch(typeof(RoommateManager), "RoommateValidation", typeof(RswHook), "ValHook", "ValOrig");
            Patch(typeof(RoommateManager), "KickExistingRoommates", typeof(RswHook), "KickHook", "KickOrig");
        }

        // EA's state read once per call (a daily alarm or a phone choice, never per tick).
        static int RswDecide(RoommateManager m, int wouldSlot)
        {
            Household act = Household.ActiveHousehold;
            List<ulong> ids = m == null ? null : sRswList.GetValue(m) as List<ulong>;
            if (act == null || ids == null) return RswCore.Ea;
            int inActive = 0, inOther = 0;
            foreach (ulong id in ids)
            {
                SimDescription sd = SimDescription.Find(id);
                if (sd == null || sd.Household == null) continue;
                if (sd.Household == act) inActive++; else inOther++;
            }
            int d = RswCore.Decide(ShortcutOn("roommateswitch"), ShortcutOn("roommateswitchhh"), ids.Count, inActive, inOther);
            if (d == RswCore.Would) PatchCounters()[wouldSlot]++;
            return d;
        }

        public class RswHook
        {
            public void ValHook()
            {
                int d = RswCore.Ea;
                try { d = RswDecide((object)this as RoommateManager, 10552); }
                catch (Exception) { PatchCounters()[10554]++; }
                if (d == RswCore.Pause) { PatchCounters()[10550]++; return; }
                ValOrig();
            }
            public void ValOrig() { }  // receives RoommateManager.RoommateValidation's original body

            public void KickHook()
            {
                int d = RswCore.Ea;
                try { d = RswDecide((object)this as RoommateManager, 10553); }
                catch (Exception) { PatchCounters()[10554]++; }
                if (d == RswCore.Pause) { PatchCounters()[10551]++; return; }
                KickOrig();
            }
            public void KickOrig() { }  // receives RoommateManager.KickExistingRoommates's original body
        }
    }
}

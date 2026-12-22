using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // merchantgolot (tuning kMerchantGoLot, ON by default, logic improvement; docs/4303).
    //
    // [verified, decompiled RoleLocationMerchant.SimulateRole] While a location merchant (consignment, pet store, potion
    // shop) is off its lot, every RoleManagerTask pass (30 sim-min) does InteractionQueue.Add(GoToLotThatSatisfiesMyRole)
    // and RoleGivingObject.PushRoleStartingInteraction. Add has no duplicate check (InteractionQueue.AddInteraction ->
    // InsertInteraction), so a trip or a stuck spell longer than 30 min stacks one more copy per pass; each copy runs after
    // the Sim arrives (and fails its Test there), and a Sim stuck off its lot grows its queue every pass. The role-start push
    // is safe: every PushRoleStartingInteraction (ShoppingRegister, HobbyShopRegister, BaristaBar, ...) uses EA's
    // AddAfterCheckingForDuplicates. The other off-lot roles (Proprietor, CafeteriaWaiter, BaristaBarTender, Bouncer) only
    // make that push, so this is the one role with the unguarded Add.
    // Fix: when the merchant's queue already holds a GoToLotThatSatisfiesMyRole (EA's InteractionQueue.HasInteractionOfType,
    // which also sees the running one), the pass skips the second Add and still makes EA's role-start push. Otherwise EA's
    // body runs as is. Role Sims only (NPCs); no player order is touched.
    // Relation to rolerepush (docs/994, PR #926): that switch refuses a role push whose route failed twice; this one stops a
    // second copy of a push that is still queued. Different trigger and hook (it lives in the InteractionQueue insert hook of
    // an unmerged branch), so this stands alone and the two stack.
    //
    // Counters: [39430] second Add skipped, [39431] would (switch off), [39432] errors (EA's body ran). Check: MerchantGoLotChecks.cs.
    public static partial class Fixes
    {
        const int kMglFixed = 39430, kMglWould = 39431, kMglErrors = 39432;

        static void ApplyMerchantGoLot()
        {
            if (!ShortcutOn("merchantgolot")) return;
            Patch(typeof(RoleLocationMerchant), "SimulateRole", new Type[] { typeof(float) }, typeof(MglHook), "SimulateHook", "SimulateOrig");
        }

        // Pure (also used by the check): skip EA's Add? EA's own condition for the Add, plus one already queued.
        internal static bool MglSkip(bool active, bool simInWorld, bool giver, bool offLot, bool alreadyQueued)
        {
            return active && simInWorld && giver && offLot && alreadyQueued;
        }

        public class MglHook
        {
            public void SimulateHook(float minPassed)
            {
                RoleLocationMerchant self = (RoleLocationMerchant)(object)this;
                int[] c = PatchCounters();
                Sim s = null;
                IRoleGiver g = null;
                bool skip = false;
                try
                {
                    s = self.SimInRole;
                    g = self.RoleGivingObject;
                    skip = MglSkip(self.IsActive, s != null, g != null, s != null && g != null && s.LotCurrent != null && s.LotCurrent != g.LotCurrent,
                        s != null && s.InteractionQueue != null && s.InteractionQueue.HasInteractionOfType((Sims3.Gameplay.Interactions.InteractionDefinition)Sim.GoToLotThatSatisfiesMyRole.Singleton));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMglErrors]++; skip = false; }
                if (!skip) { SimulateOrig(minPassed); return; }
                if (!ShortcutOn("merchantgolot")) { c[kMglWould]++; SimulateOrig(minPassed); return; }  // switch flipped off after load
                c[kMglFixed]++;
                g.PushRoleStartingInteraction(s);  // EA's own push, which checks for duplicates itself
            }
            public void SimulateOrig(float minPassed) { } // the original
        }
    }
}

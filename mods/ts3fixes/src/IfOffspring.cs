using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ifoffspring (tuning kIfOffspring, ON by default, restores EA's intended opportunity; docs/3402).
    //
    // [verified, decompiled Hospital.CreateBabyWith.MakeBaby, OpportunityManager.GetCompletionEventTarget,
    // Opportunity.ProcessCompletionEventDelegate; EA data OpportunitiesSetup EP4_Occult_CreateImaginaryFriendOffspring]
    // The Generations opportunity "create offspring with a real imaginary friend" (requirement
    // QualifiesForImaginaryFriendOffspring: the Sim is a real imaginary friend with a valid partner) completes on
    // kCreatedImaginaryFriendOffspring and has no timeout. That id exists only in the enum. The only place a real imaginary
    // friend can have a baby with a partner is the hospital's Create Baby With (OccultImaginaryFriend.CanSimGetRomanticWithSim
    // gates the partner list); MakeBaby sends kNewBaby / kNewOffspring / kParentAdded / kChildBornOrAdopted only. So once
    // accepted, the opportunity stays in its slot for good unless the player cancels it.
    // The completion listener is keyed only by actor (GetCompletionEventTarget returns null for this id) and checks that
    // the actor holds the opportunity, so the event is sent once for each parent with the parent as actor and no target.
    // Fix: a swap of MakeBaby (installed only when the switch is on at load) runs EA's body, then, when either parent is a
    // real imaginary friend (OccultImaginaryFriend.TryGetOccultFromSim + IsReal), sends the event for both parents.
    // Not changed: the data's target (the science lab) is only where the opportunity points the player; the event has no
    // target filter.
    //
    // Counters: [34020] would (a baby with a real imaginary friend parent, runtime switch off), [34021] fixed (events
    // sent), [34022] errors. 34023-34029 spare. Check: IfOffspringChecks.cs.
    public static partial class Fixes
    {
        const int kIfoWould = 34020, kIfoFixed = 34021, kIfoErrors = 34022;
        static readonly int kSwIfOffspring = SwSlot("ifoffspring");

        static void ApplyIfOffspring()
        {
            if (!ShortcutOn("ifoffspring")) return;
            Patch(typeof(Hospital.CreateBabyWith), "MakeBaby", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(bool) }, typeof(IfoHook), "MakeHook", "MakeOrig");
        }

        static bool IfoReal(SimDescription sd)
        {
            OccultImaginaryFriend o;
            return sd != null && sd.CreatedSim != null && OccultImaginaryFriend.TryGetOccultFromSim(sd.CreatedSim, out o) && o != null && o.IsReal;
        }

        // After a baby was made: send kCreatedImaginaryFriendOffspring for each instantiated parent when one of them is a
        // real imaginary friend. Public: the repro calls it with ifParent forced. Returns the events sent.
        public static int IfoSend(Sim p1, Sim p2, bool ifParent)
        {
            try
            {
                if (!ifParent) return 0;
                int[] c = PatchCounters();
                if (!SwOn(kSwIfOffspring)) { c[kIfoWould]++; return 0; }
                int n = 0;
                if (p1 != null) { EventTracker.SendEvent(EventTypeId.kCreatedImaginaryFriendOffspring, p1); n++; }
                if (p2 != null && p2 != p1) { EventTracker.SendEvent(EventTypeId.kCreatedImaginaryFriendOffspring, p2); n++; }
                if (n > 0) c[kIfoFixed]++;
                return n;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kIfoErrors]++; return 0; }
        }

        public class IfoHook
        {
            public void MakeHook(SimDescription actor, SimDescription target, bool customized)
            {
                MakeOrig(actor, target, customized);
                bool real;
                try { real = IfoReal(actor) || IfoReal(target); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIfoErrors]++; return; }
                if (real) IfoSend(actor.CreatedSim, target.CreatedSim, true);
            }
            public void MakeOrig(SimDescription actor, SimDescription target, bool customized) { } // receives Hospital.CreateBabyWith.MakeBaby's body
        }
    }
}

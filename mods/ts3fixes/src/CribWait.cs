using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cribwait / cribwaithh (docs/703, default off). Two parts of the walk to a crib (or high chair) whose child a Sim
    // comes to take, both in a blocked cycle of the obstacle stand-and-wait (StandWait.cs SwfCycle):
    //
    // 1. Crib race (docs/703 §3.1): two Sims start a Hold on one crib (both parents answer the baby). The first takes the
    // child (ChildUtils.CarryChild, Crib.RemoveFromUseList(child)); the second stands and waits on the first at the
    // routing slot, and on arrival EA's Hold.Run exits because Crib.Child is null. [verified, decompiled] EA's in-use test
    // of PutCarriedChildInCrib (RouteToSlotAndCheckInUse / "isAutonomous && target.InUse") cannot be copied to Hold: the
    // child in the crib is itself on the crib's use list, so InUse is true whenever there is a child to take, and Hold's
    // StandardEntry(addToUseList: false) never lists the Sim taking it. On: in a blocked cycle of a Hold walk whose
    // destination crib is empty, the wait ends at once (route failed), the outcome EA reaches at the slot. No teleport, no
    // other goal: an order ends where EA would end it, only without the wait. Counters 8780-8783.
    // 2. A held child (a baby / toddler sitting in an object, posture not routing) is never pushed by standwaitfix: it
    // cannot step aside. Counter 8705 (pushes skipped), 8706 errors.
    //
    // Retired 2026-12-12 (docs/703 §7-§8): the replan with the held child ignored (counters 8700-8704). The soaks showed
    // the child is not what empties the destination: that replan failed 4 of 4 (s2801), PutCarriedChildInCrib to the
    // empty crib fails the same way, and the NoPath replans of the same walks name a Sim standing on the crib's routing
    // slot. That Sim is handled by slotwait (SlotWait.cs).
    // Scope: cribwait for NPCs (nanny, babysitter, visitors), cribwaithh for household and selected Sims. Off = counts
    // only (would). Logged in the standwait line (standwaitlog). No swap (StandWait.cs's cycle hook).
    public static partial class Fixes
    {
        const int kCrwPushSkipped = 8705, kCrwErrors = 8706;  // 8700-8704 retired (the replan without the held child, docs/703 §8)
        const int kCrwEmptyCases = 8780, kCrwEmptyEnded = 8781, kCrwEmptyWould = 8782, kCrwEmptyExempt = 8783;
        const string kCrwHoldDef = "Sims3.Gameplay.Objects.Beds.Crib+Hold+Definition";  // private sealed in EA's Crib

        // Is b a held child of an object (any object: a crib / high chair child is never worth a push)? Only with cribwait on.
        static bool CrwNoPush(Sim b)
        {
            if (!ShortcutOn("cribwait") || b == null || b.Posture == null || b.SimDescription == null) return false;
            return b.Posture.Container != null && !b.Posture.AllowsRouting() && b.SimDescription.ToddlerOrBelow;
        }

        // Is ia EA's Crib.Hold on this crib?
        static bool CrwIsHold(InteractionInstance ia, Crib crib)
        {
            return ia != null && ia.InteractionDefinition != null && object.ReferenceEquals(ia.Target, crib)
                && ia.InteractionDefinition.GetType().FullName == kCrwHoldDef;
        }

        // Crib race: the waiter's Hold walks to a crib whose child another Sim already took. true = the wait ends now (route
        // failed), as EA's Hold.Run ends at the slot.
        static bool CrwEmpty(object action, Sim sim, Route path, SwfState st, int[] c)
        {
            Crib crib = path.DestObj as Crib;
            if (crib == null || crib.HasBeenDestroyed || sim.InteractionQueue == null) return false;
            bool hold = CrwIsHold(sim.InteractionQueue.RunningInteraction, crib) || CrwIsHold(sim.InteractionQueue.GetHeadInteraction(), crib);
            int d = CribWaitCore.EmptyCrib(hold, crib.Child != null, ShortcutOn("cribwait"), SwfInScope(sim, ShortcutOn("cribwaithh")));
            if (d == CribWaitCore.kKeep) return false;
            if (!st.CrwEmpty)
            {
                st.CrwEmpty = true;
                c[kCrwEmptyCases]++;
                if (d == CribWaitCore.kWould) { c[kCrwEmptyWould]++; st.CrwText += (st.CrwText.Length > 0 ? "; " : "") + "crib emptied by another Sim, would end the walk"; }
                else if (d == CribWaitCore.kExempt) { c[kCrwEmptyExempt]++; st.CrwText += (st.CrwText.Length > 0 ? "; " : "") + "crib emptied by another Sim, exempt (household)"; }
            }
            if (d != CribWaitCore.kEnd) return false;
            // the game's own end of a cancelled waiter (StandWait.cs's yield): the route fails, Hold.Run returns false
            sSwfReturn.SetValue(action, RouteAction.ActionResult.Terminate);
            ((RouteAction)action).AddFailureExplanation(RouteAction.FailureExplanation.CancelledByScript);
            sSwfElected.SetValue(action, true);
            c[kCrwEmptyEnded]++;
            st.CrwText += (st.CrwText.Length > 0 ? "; " : "") + "crib emptied by another Sim, walk ended at cycle " + st.Blocked;
            return true;
        }

        // A blocked cycle (the game's replan failed). true = the walk to an emptied crib ends here.
        static bool CrwCycle(object action, Sim sim, Route path, SwfState st, int[] c)
        {
            try { return CrwEmpty(action, sim, path, st, c); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCrwErrors]++; }
            return false;
        }

        static string CrwEnd(SwfState st)
        {
            return st.CrwText.Length > 0 ? ", cribwait: " + st.CrwText : "";
        }
    

        // ReflectCall check: the cribs of the selected Sim's lot and the child each holds, the counters 8705-8706 / 8780-8783.
        public static object CribWaitCheck()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            Sim sim = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
            int held = 0, cribs = 0;
            if (sim != null && sim.LotCurrent != null)
                foreach (Crib k in sim.LotCurrent.GetObjects<Crib>())
                {
                    if (k == null || !k.InWorld) continue;
                    cribs++;
                    Sim ch = k.Child;
                    if (ch != null) { held++; d["child"] = ch.FullName; d["in_crib_posture"] = ch.Posture is Crib.InCribPosture; }  // Crib.Hold is offered only through this posture (InCribPosture.PopulateInteractions)
                }
            int[] c = PatchCounters();
            d["cribs"] = cribs; d["child_in_crib"] = held > 0;
            d["push_skipped"] = c[kCrwPushSkipped]; d["errors"] = c[kCrwErrors];
            d["empty_cases"] = c[kCrwEmptyCases]; d["empty_ended"] = c[kCrwEmptyEnded]; d["empty_would"] = c[kCrwEmptyWould]; d["empty_exempt"] = c[kCrwEmptyExempt];
            return d;
        }
    }
}

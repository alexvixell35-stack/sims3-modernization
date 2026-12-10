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
    // cribwait / cribwaithh (docs/703, default off). EA bug: a Sim walking to a crib (or high chair) to pick up the child in
    // it stands and waits up to the stand-and-wait timeout once anything interrupts its walk, replanning
    // FailedBecauseNoDestinationSpecified every cycle.
    //
    // [verified, decompiled] Crib.Hold.Run (the posture transition that takes a baby or toddler out of the crib for
    // GiveBottle, Tickle, Snuggle, ChangeDiaper, FeedOnFloor ...) is RouteToSlot(crib, GetRoutingSlotForContainedSim()).
    // When the walk meets an obstacle, ObstacleEncounteredRouteInterruptAction sets "blocked by people" on that route and
    // replans it every cycle. With people on, the child sitting in the crib is a person at the routing slot: the plan
    // has no destination left. The sibling DestinationObstructedRouteInterruptAction ends its wait when the obstruction
    // is a baby (EA knows babies sit at destinations); the obstacle action has no such case, so it waits to its timeout.
    // [measured, Isla Paradiso Collins soak s2690 / s2691] 26 / 69 such replans on CribCheap 927.4,58.0,1208.0, every one
    // "Replan sync ... NoDestinationSpecified" (also from the floor below, so not a Sim near the waiter); standwait lines
    // of these waits name only the child in the crib near the destination and ran to 13 cycles (21 sim-minutes).
    //
    // Fix, in a blocked cycle of the obstacle wait (StandWait.cs SwfCycle), once per wait: when the replan failed with no
    // destination (or no path with a held child as blocker) and the route's destination object holds a baby / toddler
    // whose posture does not route, the route ignores those children (Route.AddObjectToIgnoreForRoute, as EA's
    // ElevatorInterior does for a Sim on a live route) and replans, still with people on. When that plan works the Sim
    // follows it (EA's own exit after a good replan). The crib itself stays an obstacle, so nobody walks into it; nothing
    // teleports, the goal is the same slot, so a player's order is not redirected. With cribwait on, the held child is
    // also not pushed by standwaitfix (a baby in a crib cannot step aside).
    // Scope: cribwait for NPCs (nanny, babysitter, visitors), cribwaithh for household and selected Sims. Off = counts
    // only (would). Counters 8700-8706. Logged in the standwait line (standwaitlog). No swap (StandWait.cs's cycle hook).
    //
    // Same switches, crib race (docs/703 §5): two Sims start a Hold on one crib (both parents answer the baby). The first
    // takes the child (ChildUtils.CarryChild, Crib.RemoveFromUseList(child)); the second stands and waits on the first at
    // the routing slot (s2690 / s2691: 5 "NoPath blocker Sim" replans), and on arrival EA's Hold.Run exits because
    // Crib.Child is null. [verified, decompiled] EA's in-use test of PutCarriedChildInCrib (RouteToSlotAndCheckInUse /
    // "isAutonomous && target.InUse") cannot be copied to Hold: the child in the crib is itself on the crib's use list
    // (PutCarriedChildInCrib's AddToUseList(child); Crib.Child reads the use list), so InUse is true whenever there is
    // a child to take, and Hold's StandardEntry(addToUseList: false) never lists the Sim taking it. On: in a blocked cycle
    // of a Hold walk whose destination crib is empty, the wait ends at once (route failed), the outcome EA reaches at
    // the slot. No teleport, no other goal: an order ends where EA would end it, only without the wait. Counters 8780-8783.
    public static partial class Fixes
    {
        const int kCrwCases = 8700, kCrwResolved = 8701, kCrwStillFailed = 8702, kCrwWould = 8703, kCrwExempt = 8704,
            kCrwPushSkipped = 8705, kCrwErrors = 8706;
        const int kCrwEmptyCases = 8780, kCrwEmptyEnded = 8781, kCrwEmptyWould = 8782, kCrwEmptyExempt = 8783;
        const int kCrwMaxHeld = 4;
        const string kCrwHoldDef = "Sims3.Gameplay.Objects.Beds.Crib+Hold+Definition";  // private sealed in EA's Crib
        const float kCrwRadius = 2f;  // around the destination object's position: a crib's containment slot is its centre
        static readonly Sim[] sCrwHeld = new Sim[kCrwMaxHeld];

        // The babies / toddlers that sit in the route's destination object. Filled into sCrwHeld; returns the count.
        static int CrwHeldIn(Sim waiter, Route path, out GameObject dest)
        {
            dest = path.DestObj as GameObject;
            if (dest == null || dest.HasBeenDestroyed) return 0;
            int n = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(dest.Position, kCrwRadius))
            {
                if (n >= kCrwMaxHeld) break;
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Posture == null) continue;
                if (CribWaitCore.Held(object.ReferenceEquals(s.Posture.Container, dest), s.Posture.AllowsRouting(), s.SimDescription.ToddlerOrBelow, s == waiter))
                    sCrwHeld[n++] = s;
            }
            return n;
        }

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

        // A blocked cycle (the game's replan failed). true = the wait ends here (the Sim follows the new plan, or the walk to
        // an emptied crib ends).
        static bool CrwCycle(object action, Sim sim, Route path, RoutePlanResult res, SwfState st, int[] c)
        {
            try { if (CrwEmpty(action, sim, path, st, c)) return true; }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCrwErrors]++; }
            if (st.CrwTried) return false;
            bool noDest = res.mType == RoutePlanResultType.FailedBecauseNoDestinationSpecified;
            bool noPath = res.mType == RoutePlanResultType.FailedBecauseNoPathToDestination;
            if (!noDest && !noPath) return false;
            try
            {
                GameObject dest;
                int n = CrwHeldIn(sim, path, out dest);
                bool blockerHeld = false;
                for (int i = 0; i < n; i++) if (sCrwHeld[i].ObjectId.Value == res.mBlockerObjectId) blockerHeld = true;
                bool fixOn = ShortcutOn("cribwait");
                int d = CribWaitCore.Decide(noDest, noPath, blockerHeld, n, false, fixOn, SwfInScope(sim, ShortcutOn("cribwaithh")));
                if (d == CribWaitCore.kKeep) return false;
                st.CrwTried = true;
                c[kCrwCases]++;
                st.CrwText = n + " held in " + dest.GetType().Name;
                if (d == CribWaitCore.kWould) { c[kCrwWould]++; st.CrwText += ", would plan without them"; return false; }
                if (d == CribWaitCore.kExempt) { c[kCrwExempt]++; st.CrwText += ", exempt (household)"; return false; }
                for (int i = 0; i < n; i++) path.AddObjectToIgnoreForRoute(sCrwHeld[i].ObjectId);
                if (!path.Replan().Succeeded())
                {
                    c[kCrwStillFailed]++;
                    st.CrwText += ", plan without them failed " + path.PlanResult.mType;
                    return false;  // the wait goes on as the game (and standwaitfix) run it; the children stay ignored on this route
                }
                // the game's exit after a good replan (DestinationObstructedRouteInterruptAction does the same)
                sSwfReturn.SetValue(action, RouteAction.ActionResult.ContinueAndFollowPath);
                sSwfElected.SetValue(action, true);
                c[kCrwResolved]++;
                st.CrwText += ", walked on at cycle " + st.Blocked;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCrwErrors]++; }
            finally { for (int i = 0; i < kCrwMaxHeld; i++) sCrwHeld[i] = null; }
            return false;
        }

        static string CrwEnd(SwfState st)
        {
            return st.CrwText.Length > 0 ? ", cribwait: " + st.CrwText : "";
        }
    

        // ReflectCall check (repro cribwait-force): the cribs of the selected Sim's lot and the child each holds (the setup
        // gate: a child must sit in one before an arm), the counters 8700-8706 / 8780-8783.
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
            d["cases"] = c[kCrwCases]; d["walked_on"] = c[kCrwResolved]; d["still_failed"] = c[kCrwStillFailed]; d["would"] = c[kCrwWould];
            d["exempt"] = c[kCrwExempt]; d["push_skipped"] = c[kCrwPushSkipped]; d["errors"] = c[kCrwErrors];
            d["empty_cases"] = c[kCrwEmptyCases]; d["empty_ended"] = c[kCrwEmptyEnded]; d["empty_would"] = c[kCrwEmptyWould]; d["empty_exempt"] = c[kCrwEmptyExempt];
            return d;
        }
    }
}

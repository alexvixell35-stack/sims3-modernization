using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Door;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // portalask / portalaskhh / portalasklog (docs/987 §2, tunings kPortalAsk / kPortalAskHousehold / kPortalAskLog, all off).
    // Rule: PortalAskCore.cs. The hook and the DoorMirror / DoorShare changes exist only when one of the three is True in the
    // package (ApplyPortalAsk); portalasklog = census only (counts, never locks).
    // [verified, decompiled 1.67] The route planner's lock ask (event 59 -> LotManager.PortalLockedCallback ->
    // Lot.OnPortalPathPlan -> Sim.OnPortalPathPlan) asks the portal owner's own rule only for Door, FirefighterPole, IBoxStall,
    // IHorseJump and ElevatorDoors (and DivingBoard / Ladder inline). Two script portals refuse Sims at the crossing that the
    // plan lets through:
    //  - StaircaseSpiral.AddPortals gives the human portal HumanAgeMask (HumanToddler and HumanBaby included), but
    //    OnPortalStart frees the lane and returns false for a toddler (PortalAnimateThroughAction: PortalFailure, Terminate),
    //    Use.Test refuses ToddlerOrBelow and StaircaseSpiral.IsAllowedThrough (EA's room flood) refuses ToddlerOrBelow, horses
    //    and wild animals. A toddler upstairs walks to the spiral stair, its route ends there, it replans the same path.
    //  - SlidingBookcase (secret passage): OnPortalStart plays a route failure and returns false for a Sim that comes from the
    //    front side and cannot open it (CanOpenBookcase: not of the lot's household and has not inspected it); a visitor's
    //    plan walks it to the hidden door, which then refuses it (and shows the secret).
    // Fix: the planner answers "locked" for exactly those crossings (StaircaseSpiral: its IsAllowedThrough refuses the Sim;
    // SlidingBookcase: front room -> back room for a Sim CanOpenBookcase refuses). The plan then takes another way (normal
    // stairs, another door) or fails at once with DestinationPortalLocked, where vanilla walked there first and failed. Never
    // unlocks anything; a Sim already behind the bookcase can always leave. Household, selected and unknown-scope Sims only
    // with portalaskhh (HouseholdExempt; portalaskhh alone covers NPCs too). A player's order is not redirected: the refused crossing fails in vanilla too.
    // Native mirrors: with the hook in (the package has one of the three True), DoorMirror no longer sends StaircaseSpiral as rule b ([DoorFast] would predict it
    // "unlocked" and count a mismatch) and DoorShare treats both types as special (the answer depends on the Sim).
    // Counters (while the hook is in, any live switch state): [6660] spiral asks the portal refuses for this Sim, [6661] spiral asks locked,
    // [6662] bookcase front->back asks by a Sim that cannot open it, [6663] bookcase asks locked, [6664] refused asks left
    // as vanilla for a household-scope Sim (portalaskhh off), [6665] errors.
    public static partial class Fixes
    {
        const int kPaSpiral = 6660, kPaSpiralLocked = 6661, kPaBook = 6662, kPaBookLocked = 6663, kPaHhLeft = 6664, kPaErrors = 6665;
        static bool sPaOn, sPaHh, sPaReady;

        // Installed only when the package has kPortalAsk, kPortalAskHousehold or kPortalAskLog True: with all three off the
        // build has no swap and DoorMirror / DoorShare run exactly as upstream (sPaReady stays false, PaOwnRule answers false).
        static void ApplyPortalAsk()
        {
            if (!Instantiator.kPortalAsk && !Instantiator.kPortalAskHousehold && !Instantiator.kPortalAskLog) return;
            sPaReady = Patch(typeof(Sim), "OnPortalPathPlan", new Type[] { typeof(PortalPlanEventArgs) }, typeof(PaPlanHook), "PlanHook", "PlanOrig");
            if (!sPaReady) AppliedLog().Add("portalask: Sim.OnPortalPathPlan not patched");
        }

        // DoorMirror / DoorShare: can portalask give this portal owner a rule of its own? Once the hook is in (the package
        // asked for it), whatever the live switch state (a switch flipped in a load would otherwise meet lot records pushed
        // before it): spiral stairs and secret bookcases are rare, so their asks then go to the managed handler.
        internal static bool PaOwnRule(object portalOwner)
        {
            return sPaReady && (portalOwner is StaircaseSpiral || portalOwner is SlidingBookcase);
        }

        public class PaPlanHook
        {
            public static void PlanHook(PortalPlanEventArgs args)
            {
                PlanOrig(args);
                try
                {
                    if (args == null || args.Locked) return;
                    Sim sim = args.Actor;
                    GameObject p = args.PortalObject;
                    int kind = p is StaircaseSpiral ? PortalAskCore.kSpiral : p is SlidingBookcase ? PortalAskCore.kBookcase : PortalAskCore.kNone;
                    if (kind == PortalAskCore.kNone || sim == null || sim.SimDescription == null) return;
                    bool refused;
                    int front = -1, back = -1;
                    if (kind == PortalAskCore.kSpiral) refused = ((StaircaseSpiral)p).IsAllowedThrough(args.RoomFrom, args.RoomTo, sim) == PortalRestriction.DoorRestriction;
                    else
                    {
                        SlidingBookcase b = (SlidingBookcase)p;
                        refused = b.LotCurrent != null && !b.CanOpenBookcase(sim);
                        if (refused) { front = b.FrontRoomID; back = b.BackRoomID; }
                    }
                    if (!PortalAskCore.Refused(kind, refused, args.RoomFrom, args.RoomTo, front, back)) return;
                    int[] c = PatchCounters();
                    c[kind == PortalAskCore.kSpiral ? kPaSpiral : kPaBook]++;
                    // the switch table is read on the sim thread only; an ask on a worker uses the last value read there
                    if (!OnWorker()) { sPaOn = ShortcutOn("portalask"); sPaHh = ShortcutOn("portalaskhh"); }
                    bool on = sPaOn || sPaHh;
                    bool exempt = on && PortalAskCore.ExemptFor(OnWorker(), OnWorker() ? IsPlayerSim(sim) : false, OnWorker() ? false : HouseholdExempt(sim));
                    if (PortalAskCore.Lock(true, false, exempt, on, sPaHh))
                    {
                        args.Locked = true;
                        c[kind == PortalAskCore.kSpiral ? kPaSpiralLocked : kPaBookLocked]++;
                    }
                    else if (on && exempt) c[kPaHhLeft]++;
                }
                catch (Exception) { PatchCounters()[kPaErrors]++; }
            }

            public static void PlanOrig(PortalPlanEventArgs args) { } // receives Sim.OnPortalPathPlan's original body
        }

        // Harness: counters
        public static string PortalAskCheck(string what)
        {
            int[] c = PatchCounters();
            return "portalask (" + (ShortcutOn("portalask") ? "on" : "off") + ", hh " + (ShortcutOn("portalaskhh") ? "on" : "off") + ", hook " + (sPaReady ? "in" : "MISSING")
                + "): spiral refused asks " + c[kPaSpiral] + " locked " + c[kPaSpiralLocked] + ", bookcase refused asks " + c[kPaBook] + " locked " + c[kPaBookLocked]
                + ", household left vanilla " + c[kPaHhLeft] + ", errors " + c[kPaErrors];
        }
    }
}

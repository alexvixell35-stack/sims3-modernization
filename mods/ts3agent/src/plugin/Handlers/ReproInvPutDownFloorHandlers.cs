using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // repro_invputdownfloor {phase: "start" | "poll" | "clear", target: "@label:<buy_object label>"} (repro-1221; forced repro
    //   invputdownfloor-forced). Builds "an interaction ends at home with an ICarryable ItemComp object in the hand and EA's
    //   put-away PutInInventory is refused":
    //   start: the target (a bought carryable, e.g. PlayCatchObject) gets EA's SetOwnerLot(<another household's home lot>), so
    //     PutInInventory's test (GameObject.SimIsInOwnerHousehold) refuses the active Sim; then the active Sim (at home) gets
    //     ReproHoldEnd pushed: its Run is EA's CarrySystem.PickUp(Actor, target) and it ends with the object still held (what
    //     the leaky interaction in docs/2176 / docs/251 did). EA's InteractionQueue then runs PutDownCarriedObjects at the
    //     end: ItemComp, not ISpoilable, LotHome == LotCurrent -> PutInInventory with PutDownFailed.Callback; AddNext tests it,
    //     the test fails, CallCallbackOnFailure runs PutDownFailed.Callback (ts3fixes' hook). With the switch off EA's
    //     callback throws its "left an object in the Sim's hand" ApplicationException (one script error per OFF arm).
    //     Answer {"phase":"start","carryable":true,"refused":true,"queued":true}.
    //   poll: {"phase":"poll","ended":<ReproHoldEnd ran and has left the queue>,"picked":<PickUp returned true>}.
    //   clear: destroys the target (in the hand or on the floor) and drops a carry state machine left with an empty hand.
    //     Answer {"phase":"clear","picked":..,"in_hand":<still in the hand before the clear>,"destroyed":true}.
    //   The switch is flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproInvPutDownFloor() { Dispatcher.Register("repro_invputdownfloor", ReproInvPutDownFloor); }

        static GameObject sRipTarget;
        static InteractionInstance sRipInst;
        internal static bool sRipPicked, sRipRan;

        public sealed class ReproHoldEnd : Interaction<Sim, GameObject>
        {
            public sealed class Definition : InteractionDefinition<Sim, GameObject, ReproHoldEnd>
            {
                protected override bool Test(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
                protected override string GetInteractionName(Sim actor, GameObject target, InteractionObjectPair iop) { return "Repro: pick up and hold"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();

            protected override bool Run()
            {
                sRipRan = true;
                sRipPicked = CarrySystem.PickUp(Actor, Target as ICarryable);
                return sRipPicked;  // ends holding the object; EA's queue puts it away
            }
        }

        static object ReproInvPutDownFloor(Args a)
        {
            RequireLive();
            string phase = a.Str("phase", "start");
            Dictionary<string, object> r = Util.Obj();
            r["phase"] = phase;
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_invputdownfloor: no active Sim");
            if (phase == "poll")
            {
                r["ended"] = sRipRan && sRipInst != null && !me.InteractionQueue.HasInteraction(sRipInst);
                r["picked"] = sRipPicked;
                return r;
            }
            if (phase == "clear")
            {
                r["picked"] = sRipPicked;
                r["in_hand"] = sRipTarget != null && me.GetObjectInRightHand() == sRipTarget;
                if (sRipTarget != null && !sRipTarget.HasBeenDestroyed) sRipTarget.Destroy();
                if (me.CarryStateMachine != null && me.GetObjectInRightHand() == null) me.CarryStateMachine = null;
                r["destroyed"] = true;
                sRipTarget = null; sRipInst = null;
                return r;
            }
            if (phase != "start") throw new McpException("repro_invputdownfloor: phase start|poll|clear");
            GameObject obj = FindTarget(a, "target") as GameObject;
            if (obj == null) throw new McpException("repro_invputdownfloor: target is not a game object");
            if (me.LotHome == null || me.LotCurrent != me.LotHome) throw new McpException("repro_invputdownfloor: hollow: the active Sim is not at home");
            r["carryable"] = obj is ICarryable && obj.ItemComp != null && !(obj is ISpoilable);
            Lot other = null;
            foreach (Lot lot in LotManager.AllLots)
                if (lot != null && lot != me.LotHome && lot.Household != null && !lot.Household.Contains(me.SimDescription)) { other = lot; break; }
            if (other == null) throw new McpException("repro_invputdownfloor: no other household's lot in this world");
            obj.SetOwnerLot(other);
            r["refused"] = !obj.SimIsInOwnerHousehold(me);
            sRipTarget = obj; sRipPicked = false; sRipRan = false;
            sRipInst = ReproHoldEnd.Singleton.CreateInstance(obj, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            r["queued"] = sRipInst != null && me.InteractionQueue.Add(sRipInst);
            return r;
        }
    }
}

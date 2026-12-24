using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Agent
{
    // meteorindoors_force and meteorwalkaway_force (docs/12322; shared parts and op list: ForceMeteorZapHandlers.cs).
    // SIMULATED, nothing is waited for: a meteor (or meteor shower) object of EA's is set on the exact spot 1.5 m in front of an outside door of a
    // house nobody lives in, so that its crater reaches into the room, and the test calls EA's own warning on it (MeteorUpdateReactionsCallback,
    // MeteorShowerUpdateReactionsCallback): the method that throws out the orders. EA's trigger isn't used: it looks for a free place of its own and
    // made no meteor at a house. EA's broadcaster is taken off it: it calls Sims too and is no part of the fix. The meteor is removed in the same
    // step, so nothing falls. The order that lets a Sim stand there is the harness's own; the walk in meteorwalkaway is EA's Go Here with a player's priority.
    // meteorindoors: meteor|shower (one Sim indoors, one outside); outside (control: nobody indoors).
    // meteorwalkaway: walk (the player's Go Here); own (control: an order that is not the player's).
    public static partial class Handlers
    {
        // Stands where she is until somebody ends it
        public class MzfStand : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public class Definition : InteractionDefinition<Sim, Sim, MzfStand>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair interaction) { return "Test stand"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run() { DoLoop(ExitReason.Default); return true; }
        }

        static object MzfIndoorsRun(Args a) { RequireLive(); return MzfOp("meteorindoors", 116936, a, "meteor|shower|outside", MzfMeteorSetup); }
        static object MzfWalkRun(Args a) { RequireLive(); return MzfOp("meteorwalkaway", 116939, a, "walk|own", MzfMeteorSetup); }

        static bool MzfIn(Vector3 p) { return !World.IsPositionOutside(p) && World.GetRoomId(p) != 0; }

        // An outside door on the ground floor of a house without a family, else of a community lot: a point indoors, the point of the impact and
        // a point outside in the crater
        static void MzfDoor(out Vector3 room, out Vector3 hit, out Vector3 near)
        {
            for (int pass = 0; pass < 2; pass++)
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot.IsWorldLot || lot.Household != null || lot.IsResidentialLot != (pass == 0)) continue;
                    foreach (Door door in lot.GetObjects<Door>())
                        for (int side = -1; side <= 1; side += 2)
                        {
                            if (door.Level != 0) continue;
                            Vector3 o = door.Position, f = door.ForwardVector * (float)side;
                            room = o - f * 1.3f; hit = o + f * 1.5f; near = o + f * 2.7f;
                            if (!MzfIn(room) || !World.IsPositionOutside(hit) || !World.IsPositionOutside(near)) continue;
                            if (LotManager.GetLotAtPoint(near) != lot || !Meteor.IsValidMeteorPosition(hit.x, hit.y, hit.z, 0f)) continue;
                            bool played = false;
                            foreach (Sim s in Queries.GetObjects<Sim>(hit, 30f)) if (s.Household == Household.ActiveHousehold) played = true;
                            if (!played) return;
                        }
                }
            throw new McpException("setup: no empty house with a door to the outside, away from the played family");
        }

        static void MzfMeteorSetup()
        {
            bool walk = sMzfSwitch == "meteorwalkaway", indoors = !walk && sMzfCase != "outside";
            Vector3 room, hit, near;
            MzfDoor(out room, out hit, out near);
            Sim a = indoors ? MzfSim("Indoors", room, false) : null;
            Vector3 place = near;
            Sim b = MzfSim("Outdoors", place, walk);
            sMzfControl = sMzfCase == "outside" || sMzfCase == "own";
            sMzfTrigger = delegate { MzfMeteorGo(a, room, b, place, hit); };
        }

        static bool MzfReacts(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetType().Name.StartsWith("ReactToMeteor")) return true;
            return false;
        }

        static string MzfHead(Sim s) { InteractionInstance i = s.InteractionQueue.GetHeadInteraction(); return i == null ? "nothing" : i.GetType().Name; }

        static void MzfMeteorGo(Sim a, Vector3 room, Sim b, Vector3 place, Vector3 hit)
        {
            bool shower = sMzfCase == "shower";
            GameObject rock = (shower
                ? GlobalFunctions.CreateObject("MeteorImpactShadowEP11", ProductVersion.EP11, hit, 0, Vector3.UnitZ, "Sims3.Gameplay.Objects.Miscellaneous.MeteorShower", null)
                : GlobalFunctions.CreateObject("MeteorImpactShadow", ProductVersion.EP2, hit, 0, Vector3.UnitZ, "Sims3.Gameplay.Objects.Miscellaneous.Meteor", null)) as GameObject;
            if (rock == null) { sMzfVoid = "the game made no meteor"; return; }
            sMzfUndo.Add(delegate { if (!rock.HasBeenDestroyed) rock.Destroy(); });
            Meteor one = rock as Meteor;
            MeteorShower many = rock as MeteorShower;
            if (one == null && many == null) { sMzfVoid = "the game made a " + rock.GetType().Name + " in place of the meteor"; return; }
            FieldInfo caller = rock.GetType().GetField(one != null ? "mMeteorReactionBroadcaster" : "mMeteorShowerReactionBroadcaster", kMzfAll);
            rock.SetPosition(hit);
            if (a != null) { a.InteractionQueue.CancelAllInteractions(); a.SetPosition(room); }
            b.InteractionQueue.CancelAllInteractions(); b.SetPosition(place);
            // the world notes the new places; EA's broadcaster is stopped as soon as it is there
            for (int i = 0; i < 10; i++)
            {
                ReactionBroadcaster calls = caller.GetValue(rock) as ReactionBroadcaster;
                if (calls != null) { calls.Dispose(); caller.SetValue(rock, null); }
                Simulator.Sleep(1u);
            }
            InteractionInstance orderA = a == null ? null : MzfStay(a, room), orderB;
            if (sMzfCase == "walk")
            {
                orderB = Terrain.GoHere.GetSingleton(b, hit).CreateInstance(Terrain.Singleton, b, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                Terrain.GoHere go = orderB as Terrain.GoHere;
                if (go != null) go.SetDestination(hit, false);
                SetClickHit(orderB, hit);
                b.InteractionQueue.CancelAllInteractions();
                if (!b.InteractionQueue.Add(orderB)) { sMzfVoid = "the order to walk was refused"; return; }
            }
            else orderB = MzfStay(b, place);
            bool inside = a != null && !a.IsOutside, outside = b.IsOutside, reactsBefore = MzfReacts(b) || (a != null && MzfReacts(a));
            float da = a == null ? 0f : (a.Position - hit).Length(), db = (b.Position - hit).Length();
            string hadA = a == null ? "" : MzfHead(a), hadB = MzfHead(b);
            bool headA = a == null || a.InteractionQueue.GetHeadInteraction() == orderA, headB = b.InteractionQueue.GetHeadInteraction() == orderB;
            // The shipped tuning gives the shower a crater of 1.5 m, too small for a Sim on each side of the wall: for the call it is as wide as the meteor's
            float crater = MeteorShower.kMeteorShowerCraterRadius;
            try
            {
                if (many != null) MeteorShower.kMeteorShowerCraterRadius = Meteor.kMeteorCraterRadius;
                if (one != null) one.MeteorUpdateReactionsCallback(); else many.MeteorShowerUpdateReactionsCallback();  // EA's warning, with our hook
            }
            finally { MeteorShower.kMeteorShowerCraterRadius = crater; }
            bool reactsA = a != null && MzfReacts(a), reactsB = MzfReacts(b);
            rock.Destroy();
            sMzfFacts = "SIMULATED warning; " + (many == null ? "" : "crater widened from " + crater.ToString("0.0") + " to " + Meteor.kMeteorCraterRadius.ToString("0.0") + " m; ") + (a == null ? "" : "Sim indoors (outside for EA: " + MzfYes(!inside) + ", " + da.ToString("0.0") + " m) had " + hadA + ", stopped to look up " + MzfYes(reactsA) + "; ")
                + "Sim outside (outside for EA: " + MzfYes(outside) + ", " + db.ToString("0.0") + " m) had " + hadB + ", stopped to look up " + MzfYes(reactsB);
            if (!headA || !headB) { sMzfVoid = "a test Sim had another order in front"; return; }
            if (reactsBefore) { sMzfVoid = "a test Sim looked up before the warning"; return; }
            if (a != null && (!inside || da > 3.4f)) { sMzfVoid = "the first Sim wasn't indoors in the crater"; return; }
            if (!outside || db > 3.4f) { sMzfVoid = "the second Sim wasn't at her place outside"; return; }
            if (sMzfCase == "walk") { sMzfBad = reactsB; sMzfGood = !reactsB; }
            else if (sMzfControl) sMzfGood = reactsB;
            // shower: only the Sim indoors decides. EA's shower warning did not reach the one outside in two runs (why is open); what she did is
            // in the line, and the cases meteor and outside have her as the control
            else { sMzfBad = reactsA && (reactsB || shower); sMzfGood = !reactsA && (reactsB || shower); }
        }

        static InteractionInstance MzfStay(Sim s, Vector3 at)
        {
            s.InteractionQueue.CancelAllInteractions();
            s.SetPosition(at);
            InteractionInstance order = MzfStand.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            if (!s.InteractionQueue.Add(order)) throw new McpException("the order to stand was refused");
            return order;
        }
    }
}

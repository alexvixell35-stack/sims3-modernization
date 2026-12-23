using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // For forced repros: the usual reasons why a step is refused before it says anything. The file is the same on every branch that has it.
    static class ForceHelp
    {
        // EA's reason why this action is refused now, null when it is allowed. AddNext and Add only answer no.
        internal static string Refused(InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = i.InteractionDefinition.Test(ref p, ref tip);
            return InteractionDefinitionUtilities.IsPass(why) ? null : why + (tip != null ? " (" + tip() + ")" : "");
        }

        internal static void Push(string sw, Sim s, InteractionInstance i)
        {
            string no = Refused(i);
            if (no != null || !s.InteractionQueue.AddNext(i))
                throw new McpException(sw + "_force: EA refuses " + i.GetType().Name + " for " + s.FullName + ": " + (no ?? "the test passes, the queue does not take it"));
        }

        // EA refuses every order in a room the player's household has never been in. Moves the object to a free spot outside such a room.
        internal static bool Unfog(GameObject o)
        {
            if (!TombRoomManager.IsObjectInAFoggedRoom(o)) return true;
            List<Vector3> from = new List<Vector3>();
            if (o.LotCurrent != null && !o.LotCurrent.IsWorldLot) for (int i = 0; i < 4; i++) from.Add(o.LotCurrent.Corners[i]);
            if (Sim.ActiveActor != null) from.Add(Sim.ActiveActor.Position);
            foreach (Vector3 v in from) if (PutNear(o, v)) return true;
            return false;
        }

        internal static bool PutNear(GameObject o, Vector3 at)
        {
            Vector3 p = at, f = Vector3.UnitZ;
            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(o, ref p, ref f) || TombRoomManager.IsPointInAFoggedRoom(p)) return false;
            o.SetPosition(p); o.SetForward(f);
            return true;
        }

        // Keeps a Sim busy until its queue is cancelled, whatever is ordered behind it. Order it one step before the trigger: only an action
        // that already runs stays in front of what AddNext adds.
        internal static InteractionInstance Hold(Sim s)
        {
            return Held.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        [DoesntRequireTuning]
        internal class Held : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            class Definition : InteractionDefinition<Sim, Sim, Held>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "ts3agent: held for a test"; }
            }

            internal static readonly InteractionDefinition Singleton = new Definition();

            protected override bool Run()
            {
                while (!Actor.HasExitReason(ExitReason.Default)) Simulator.Sleep(10);
                return true;
            }
        }
    }
}

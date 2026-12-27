using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // sandsoncancel_force (docs/2106): the active Sim inspects a hole in the floor that glows from the Sands of Understanding.
    // op start = a new hole beside him, Sands on it, EA's Inspect; op stop = the Sands are off and he is at the hole: the player cancels;
    // op read = does the hole glow again; op done = the same after an inspect that nobody cancelled (the Sands must be gone); op undo.
    public static partial class Handlers
    {
        static void RegisterForceSandsCancel() { Dispatcher.Register("sandsoncancel_force", SandsCancelForce); }
        static SmallHole sScfHole;
        static bool sScfStopped;

        static bool ScfRuns(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.Target == sScfHole) return true;
            return false;
        }

        static object SandsCancelForce(Args a)
        {
            RequireLive();
            Sim s = Sim.ActiveActor;
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo" || op == "start")
            {
                if (sScfHole != null && !sScfHole.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); sScfHole.Destroy(); }
                sScfHole = null;
                if (op == "undo") { r["line"] = "sandsoncancel: the hole is gone"; return r; }
                Vector3 pos, fwd;
                World.FindGoodLocationParams p = new World.FindGoodLocationParams(s.Position);
                p.BooleanConstraints = FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.StayInRoom;
                if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(s, p, out pos, out fwd)) throw new McpException("no free spot beside the Sim yet");
                sScfHole = Sims3.Gameplay.GlobalFunctions.CreateObject(new ResourceKey(0x0000000000989799uL, 0x319E4F1Du, 0x08000000u), pos, s.Level, fwd) as SmallHole;
                if (sScfHole == null) throw new McpException("no hole (World Adventures is not installed)");
                sScfHole.AddComponent<SandsOfUnderstandingComponent>(new object[0]);
                sScfStopped = false;
                s.InteractionQueue.CancelAllInteractions();
                InteractionDefinition d = (InteractionDefinition)typeof(SmallHole).GetNestedType("Inspect", BindingFlags.NonPublic | BindingFlags.Public).GetField("Singleton").GetValue(null);
                bool put = s.InteractionQueue.Add(d.CreateInstance(sScfHole, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                r["line"] = "sandsoncancel: " + sScfHole.GetType().Name + ", glows " + (sScfHole.SandsOfUnderstandingComponent != null) + ", inspect queued " + put;
                return r;
            }
            if (sScfHole == null || sScfHole.HasBeenDestroyed) throw new McpException("sandsoncancel_force: run op start first");
            bool glows = sScfHole.SandsOfUnderstandingComponent != null, runs = ScfRuns(s);
            if (op == "stop")
            {
                if (glows || !runs) throw new McpException(runs ? "the Sim is not at the hole yet" : "the inspect did not run, it has not started");
                s.InteractionQueue.CancelAllInteractions();
                sScfStopped = true;
                r["line"] = "sandsoncancel: at the hole, the Sands are off, cancelled";
                return r;
            }
            if (runs) throw new McpException("the inspect has not ended yet");
            string sw = "(switch " + (ModOn("sandsoncancel") == true ? "on" : "off") + "): ";
            if (op == "done") r["line"] = "sandsoncancel control result " + sw + "nobody cancelled, the hole glows " + glows;
            else r["line"] = "sandsoncancel force " + sw + "cancelled " + sScfStopped + ", the hole glows again " + glows + "; verdict: " + (!sScfStopped ? "NOBUG" : glows ? "FIXED" : "BROKEN");
            return r;
        }
    }
}

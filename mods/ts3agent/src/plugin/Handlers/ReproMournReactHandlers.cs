using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // repro_mournreact {phase: "start" | "poll" | "react"} (repro-1221; forced repro mournreact-forced).
    //   Builds "a Sim mourns at a Grim Reaper grave while the grave's heartbroken broadcaster fires" with EA's own methods:
    //   start: Sim.MakeRandomSim (adult) as the dead Sim, its Sim object destroyed (description kept, as after a death);
    //     Urnstone.CreateGrave(desc, createHeartBrokenBroadcaster: true, false), the call EA's reaping makes, placed 3 m from
    //     the active Sim; a fresh NPC mourner (not in the household) gets EA's Urnstone.Mourn pushed user-directed.
    //     Answer {"phase":"start","grave":true,"broadcaster":true,"queued":true}.
    //   poll: {"phase":"poll","mourning":<the mourner's CurrentInteraction is a Mourn instance>} (for the step's until).
    //   react: calls EA's broadcaster callback Urnstone.UrnstoneHeartBrokenReaction(mourner, grave's broadcaster) once while
    //     the mourn runs (what the broadcaster does on its pulse); ts3fixes' hook judges it there. Then the mourner and the
    //     grave are destroyed. Answer {"phase":"react","mourning":true,"called":true}.
    //   The switch is flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproMournReact() { Dispatcher.Register("repro_mournreact", ReproMournReact); }

        static Urnstone sRmrGrave;
        static Sim sRmrMourner;

        static InteractionDefinition RmrMournDef()
        {
            Type t = typeof(Urnstone).GetNestedType("Mourn", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo f = t == null ? null : t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return f == null ? null : f.GetValue(null) as InteractionDefinition;
        }

        static bool RmrMourning()
        {
            InteractionDefinition def = RmrMournDef();
            InteractionInstance cur = sRmrMourner == null || sRmrMourner.HasBeenDestroyed ? null : sRmrMourner.CurrentInteraction;
            return def != null && cur != null && cur.InteractionDefinition == def;
        }

        static void RmrCleanup()
        {
            try { if (sRmrMourner != null && !sRmrMourner.HasBeenDestroyed) { sRmrMourner.InteractionQueue.CancelAllInteractions(); sRmrMourner.Destroy(); } } catch (Exception) { }
            try { if (sRmrGrave != null && !sRmrGrave.HasBeenDestroyed) sRmrGrave.Destroy(); } catch (Exception) { }
            sRmrMourner = null; sRmrGrave = null;
        }

        static object ReproMournReact(Args a)
        {
            RequireLive();
            string phase = a.Str("phase", "start");
            Dictionary<string, object> r = Util.Obj();
            r["phase"] = phase;
            if (phase == "poll") { r["mourning"] = RmrMourning(); return r; }
            if (phase == "react")
            {
                if (sRmrGrave == null || sRmrMourner == null) throw new McpException("repro_mournreact: run phase start first");
                try
                {
                    bool mourning = RmrMourning();
                    r["mourning"] = mourning;
                    FieldInfo bf = typeof(Urnstone).GetField("mHeartBrokenBroadcaster", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    ReactionBroadcaster bc = bf == null ? null : bf.GetValue(sRmrGrave) as ReactionBroadcaster;
                    if (bc == null) throw new McpException("repro_mournreact: the grave has no heartbroken broadcaster");
                    Urnstone.UrnstoneHeartBrokenReaction(sRmrMourner, bc);
                    r["called"] = true;
                    return r;
                }
                finally { RmrCleanup(); }
            }
            if (phase != "start") throw new McpException("repro_mournreact: phase start|poll|react");
            RmrCleanup();
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_mournreact: no active Sim");
            InteractionDefinition mourn = RmrMournDef();
            if (mourn == null) throw new McpException("repro_mournreact: Urnstone.Mourn.Singleton not found");
            Sim dead = Sim.MakeRandomSim(me.Position + new Vector3(8f, 0f, 8f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
            if (dead == null) throw new McpException("repro_mournreact: the game made no Sim");
            SimDescription desc = dead.SimDescription;
            dead.Destroy();
            Urnstone grave = Urnstone.CreateGrave(desc, true, false);
            if (grave == null) throw new McpException("repro_mournreact: CreateGrave gave no grave");
            sRmrGrave = grave;
            grave.SetPosition(me.Position + new Vector3(3f, 0f, 0f));
            grave.AddToWorld();
            r["grave"] = true;
            FieldInfo bf2 = typeof(Urnstone).GetField("mHeartBrokenBroadcaster", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            r["broadcaster"] = bf2 != null && bf2.GetValue(grave) != null;
            Sim m = Sim.MakeRandomSim(me.Position + new Vector3(3f, 0f, 3f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male);
            if (m == null) { RmrCleanup(); throw new McpException("repro_mournreact: the game made no mourner"); }
            sRmrMourner = m;
            m.InteractionQueue.CancelAllInteractions();
            InteractionInstance inst = mourn.CreateInstance(grave, m, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            r["queued"] = inst != null && m.InteractionQueue.Add(inst);
            return r;
        }
    }
}

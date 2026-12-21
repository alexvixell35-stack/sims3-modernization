using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // repro_photopose {phase: "start" | "join" | "end"} (repro-1221; forced repro photopose-forced).
    //   Builds "a second Sim joins someone already posing for a photo" with EA's own interaction only (no camera needed:
    //   Photography.Pose.Run reads only Definition.PosingForSim):
    //   start: removes Sims left by an earlier call, makes three fresh NPC adults with Sim.MakeRandomSim near the active
    //          Sim (P = the one posed for, A, B; all within Pose.kMaxWaitDistance of P) and queues EA's
    //          new Photography.Pose.Definition(P) on A, user-directed, as Photography.AskToPose does (target = the Sim itself).
    //          Answer {"phase":"start","p":..,"a":..,"b":..,"a_queued":true}.
    //   join:  (A had a few seconds to start posing) reads whether A's CurrentInteraction is a Pose for P, then queues the
    //          same Pose definition on B. B's Run finds A in EA's own query, which is the branch photopose judges
    //          (off: would +1, EA's other.CreateRoute; on: ownroute +1). Answer {"phase":"join","a_posing":<bool>,"b_queued":true};
    //          a_posing false = the repro is hollow.
    //   end:   cancels and destroys the three NPCs. Answer {"phase":"end","removed":n}.
    //   The switch is flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproPhotoPose() { Dispatcher.Register("repro_photopose", ReproPhotoPose); }

        static Sim sPpP, sPpA, sPpB;

        static int PpRemove()
        {
            int n = 0;
            foreach (Sim s in new Sim[] { sPpP, sPpA, sPpB })
            {
                if (s == null || s.HasBeenDestroyed) continue;
                try { s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                s.Destroy();
                n++;
            }
            sPpP = sPpA = sPpB = null;
            return n;
        }

        static InteractionInstance PpPose(Sim actor, Sim forSim)
        {
            return new Photography.Pose.Definition(forSim).CreateInstance(actor, actor,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static object ReproPhotoPose(Args a)
        {
            RequireLive();
            string phase = a.Str("phase", "start");
            Dictionary<string, object> r = Util.Obj();
            r["phase"] = phase;
            if (phase == "end") { r["removed"] = (long)PpRemove(); return r; }
            if (phase == "start")
            {
                PpRemove();
                Sim me = Util.ActiveSim();
                if (me == null) throw new McpException("repro_photopose: no active Sim");
                Vector3 c = me.Position + new Vector3(4f, 0f, 4f);
                sPpP = Sim.MakeRandomSim(c, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
                sPpA = Sim.MakeRandomSim(c + new Vector3(2.5f, 0f, 0f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male);
                sPpB = Sim.MakeRandomSim(c + new Vector3(-3f, 0f, 2.5f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
                if (sPpP == null || sPpA == null || sPpB == null) { PpRemove(); throw new McpException("repro_photopose: the game made no Sim"); }
                r["p"] = sPpP.FullName;
                r["a"] = sPpA.FullName;
                r["b"] = sPpB.FullName;
                r["a_queued"] = sPpA.InteractionQueue.Add(PpPose(sPpA, sPpP));
                return r;
            }
            if (phase != "join") throw new McpException("repro_photopose: phase start|join|end");
            if (sPpP == null || sPpA == null || sPpB == null || sPpP.HasBeenDestroyed || sPpA.HasBeenDestroyed || sPpB.HasBeenDestroyed)
                throw new McpException("repro_photopose: run phase start first");
            Photography.Pose pose = sPpA.CurrentInteraction as Photography.Pose;
            r["a_posing"] = pose != null && pose.mPosingForSim == sPpP;
            r["b_queued"] = sPpB.InteractionQueue.Add(PpPose(sPpB, sPpP));
            return r;
        }
    }
}

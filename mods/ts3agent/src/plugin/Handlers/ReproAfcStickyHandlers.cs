using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro_afcsticky {sim, pick?: 0} (repro-1221; forced repro afcsticky-forced).
    //   Queues one failed autonomous run on a fixed (Sim, interaction, target) row, the way an autonomy pick enters the queue:
    //   EA's Fridge_GetRandomSnack (Test always true) on a fridge of the box_in ring round the Sim, made with
    //   InteractionInstanceParameters(Autonomous priority, AutonomySearchType.Autonomy, InteractionFlags.Autonomous), as
    //   autonomy's own pick is (Fixes.AfcHhCheck "push" does the same with MopBurntTiles). The ring fridges stand with their
    //   backs to the Sim, so Fridge_Have.Run's RouteToOpen fails (ExitReason.RouteFailed) and the queue's DeQueue(false)
    //   reaches AutonomyFailCooldown's recorder with a scored autonomous head.
    //   pick: which ring fridge (fridges within 2 m of the Sim, sorted by object id), so an arm can use a fresh row.
    //   Answer {"sim":..,"fridge":"0x..","ring":<fridges found>,"queued":<bool>}. ring 0 = no box_in ring (hollow).
    //   The switches are flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproAfcSticky() { Dispatcher.Register("repro_afcsticky", ReproAfcSticky); }

        static object ReproAfcSticky(Args a)
        {
            RequireLive();
            Sim sim = a.Has("sim") ? Util.FindSim(a, "sim") : Util.ActiveSim();
            if (sim == null) throw new McpException("repro_afcsticky: no Sim");
            List<Fridge> ring = new List<Fridge>();
            foreach (Fridge f in Sims3.Gameplay.Queries.GetObjects<Fridge>(sim.Position, 2f)) ring.Add(f);
            ring.Sort(delegate(Fridge x, Fridge y) { return x.ObjectId.Value.CompareTo(y.ObjectId.Value); });
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = sim.FullName;
            r["ring"] = (long)ring.Count;
            if (ring.Count == 0) { r["queued"] = false; return r; }
            Fridge t = ring[Math.Min(Math.Max(0, (int)a.Double("pick", 0)), ring.Count - 1)];
            r["fridge"] = "0x" + t.ObjectId.Value.ToString("X");
            InteractionDefinition def = Fridge_GetRandomSnack.GetRandomSnackSingleton;
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, t), sim,
                new InteractionPriority(InteractionPriorityLevel.Autonomous), AutonomySearchType.Autonomy, InteractionFlags.Autonomous,
                new GameObjectHit(GameObjectHitType.Object), null, false);
            InteractionInstance ii = def.CreateInstanceFromParameters(ref p);
            r["queued"] = ii != null && sim.InteractionQueue.Add(ii);
            return r;
        }
    }
}

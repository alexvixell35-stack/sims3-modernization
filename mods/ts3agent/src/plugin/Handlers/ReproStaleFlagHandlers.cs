using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro_staleflag {target: "@label:<sprinkler>", maxS: 60} (repro-1221; forced repro staleflagclear-forced).
    //   Builds the "busy flag left set by a Sim reset during the walk" state with EA's own code only:
    //   1. queues EA's Sprinkler+UpgradeMakeAutoWater for the active Sim on the target sprinkler (straight from its Singleton, as a
    //      player's click would; the skill-gated pie menu is not needed, Run sets the flag before any skill use).
    //   2. a task watches the sprinkler: on the first tick its saved IsBeingUpgraded is true while the Sim is not yet on its use
    //      list (EA's Run set the flag and is in RouteToObjectRadius), the Sim is reset (SetObjectToReset). The reset ends Run
    //      on the route, so none of EA's clears runs; the sprinkler itself is not reset (the Sim is not using it yet).
    //   Answer (first call): {"queued":true,"sprinkler":"..","flag_before":false}. With {"status":true}: {"fired":<reset done>,
    //   "flag_now":<IsBeingUpgraded now>,"ticks":n}; "remove": true then destroys the sprinkler (the Run has ended by then).
    //   ts3fixes' StaleFlagClear hook judges the flag when that Run ends. The switch itself is flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproStaleFlag() { Dispatcher.Register("repro_staleflag", ReproStaleFlag); }

        static int sRsfqGen, sRsfqTicks;
        static bool sRsfqFired;
        static Sprinkler sRsfqTarget;
        static readonly FieldInfo sRsfqFlag = typeof(Sprinkler).GetField("IsBeingUpgraded", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        static bool RsfqFlag(Sprinkler s) { return s != null && sRsfqFlag != null && (bool)sRsfqFlag.GetValue(s); }

        static object ReproStaleFlag(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            if (a.Bool("status", false))
            {
                r["fired"] = sRsfqFired;
                r["flag_now"] = RsfqFlag(sRsfqTarget);
                r["ticks"] = sRsfqTicks;
                if (a.Bool("remove", false) && sRsfqTarget != null && !sRsfqTarget.HasBeenDestroyed) { sRsfqTarget.Destroy(); r["removed"] = true; }
                return r;
            }
            RequireLive();
            if (sRsfqFlag == null) throw new McpException("repro_staleflag: Sprinkler.IsBeingUpgraded not found");
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_staleflag: no active Sim");
            Sprinkler spr = FindTarget(a, "target") as Sprinkler;
            if (spr == null) throw new McpException("repro_staleflag: target is not a Sprinkler (Seasons)");
            r["sprinkler"] = Util.ObjectName(spr);
            r["flag_before"] = RsfqFlag(spr);
            InteractionInstance ii = Sprinkler.UpgradeMakeAutoWater.Singleton.CreateInstance(spr, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (ii == null || !me.InteractionQueue.Add(ii)) throw new McpException("repro_staleflag: the game refused to queue the upgrade");
            int gen = ++sRsfqGen, maxTicks = (int)a.Long("maxS", 60) * 30;
            sRsfqFired = false; sRsfqTicks = 0; sRsfqTarget = spr;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                while (gen == sRsfqGen && !sRsfqFired && sRsfqTicks < maxTicks)
                {
                    sRsfqTicks++;
                    try
                    {
                        if (RsfqFlag(spr) && (spr.ActorsUsingMe == null || !spr.ActorsUsingMe.Contains(me))) { me.SetObjectToReset(); sRsfqFired = true; }
                    }
                    catch (Exception) { }
                    Simulator.Sleep(0);
                }
            }));
            r["queued"] = true;
            return r;
        }
    }
}

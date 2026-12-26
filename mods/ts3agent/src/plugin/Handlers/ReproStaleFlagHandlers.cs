using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro_staleflag {} (forced repro staleflagclear-forced, docs/2326). SIMULATED, one command: a new sprinkler, EA's
    // Sprinkler+UpgradeMakeAutoWater.Run called for the selected Sim, and an exception while EA plans the walk (a temporary
    // Route.AboutToPlanCallback that throws for this Sim only). Run has set the saved IsBeingUpgraded by then and has no exit that clears it.
    //   BROKEN = the flag is still set and would-fix counted; FIXED = the flag is clear and the release counted.
    //   Control: a flag that was set before Run started (another Sim's) stays set and counts nothing.
    // The callback is put back and the sprinkler destroyed in every case. The switches are flipped by the repro's `patches` steps.
    public static partial class Handlers
    {
        delegate bool RsfRunCall();
        const string kRsfStop = "repro_staleflag: planned stop of the walk";

        static void RegisterReproStaleFlag() { Dispatcher.Register("repro_staleflag", ReproStaleFlag); }

        // true = the planned exception ended Run while EA planned the walk
        static bool RsfRun(Sim me, Sprinkler spr, MethodInfo run)
        {
            InteractionInstance ii = Sprinkler.UpgradeMakeAutoWater.Singleton.CreateInstance(spr, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (ii == null) throw new McpException("repro_staleflag: no upgrade interaction");
            Route.AboutToPlanDelegate before = Route.AboutToPlanCallback;
            try
            {
                Route.AboutToPlanCallback = delegate (Route r, string type, Vector3 point)
                {
                    if (r != null && r.Follower != null && ReferenceEquals(r.Follower.Target, me)) throw new InvalidOperationException(kRsfStop);
                    if (before != null) before(r, type, point);
                };
                ((RsfRunCall)Delegate.CreateDelegate(typeof(RsfRunCall), ii, run))();  // bind-ok: harness only, protected in EA's assembly; MethodInfo.Invoke refuses a hooked method
                return false;
            }
            catch (InvalidOperationException x)
            {
                if (x.Message == kRsfStop) return true;
                throw;
            }
            finally { Route.AboutToPlanCallback = before; }
        }

        static object ReproStaleFlag(Args a)
        {
            RequireLive();
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 16320) throw new McpException("repro_staleflag: ts3fixes counters 12647-16320 missing");
            FieldInfo flag = typeof(Sprinkler).GetField("IsBeingUpgraded", all);
            MethodInfo run = typeof(Sprinkler.UpgradeMakeAutoWater).GetMethod("Run", all, null, Type.EmptyTypes, null);
            if (flag == null || run == null) throw new McpException("repro_staleflag: Sprinkler.IsBeingUpgraded or its upgrade's Run not found");
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_staleflag: no active Sim");
            Dictionary<string, object> buy = Util.Obj();
            buy["type"] = "Sprinkler"; buy["free"] = true; buy["must_place"] = true; buy["label"] = "sfcspr";
            BuyObject(new Args(buy));
            Dictionary<string, object> find = Util.Obj();
            find["target"] = "@label:sfcspr";
            Sprinkler spr = FindTarget(new Args(find), "target") as Sprinkler;
            if (spr == null) throw new McpException("repro_staleflag: no new sprinkler (Seasons)");
            try
            {
                if ((bool)flag.GetValue(spr)) throw new McpException("repro_staleflag: the new sprinkler is busy already");
                int w0 = c[16320], f0 = c[12647] + c[12648], e0 = c[12650];
                bool stopped = RsfRun(me, spr, run), set = (bool)flag.GetValue(spr);
                int would = c[16320] - w0, freed = c[12647] + c[12648] - f0;
                flag.SetValue(spr, true);
                int k0 = c[16320] + c[12647] + c[12648];
                bool control = RsfRun(me, spr, run) && (bool)flag.GetValue(spr) && c[16320] + c[12647] + c[12648] == k0;
                int errors = c[12650] - e0;
                string verdict = !stopped || !control || errors > 0 ? "NOBUG" : set && would > 0 && freed == 0 ? "BROKEN" : !set && freed > 0 && would == 0 ? "FIXED" : "NOBUG";
                Dictionary<string, object> r = Util.Obj();
                r["line"] = "staleflagclear force (switch " + (ModOn("staleflagclear") == true ? "on" : "off") + "): walk planning stopped " + stopped + ", busy flag " + (set ? "still set" : "clear")
                    + ", other Sim's flag left alone " + control + "; would " + would + ", freed " + freed + ", errors " + errors + "; verdict: " + verdict;
                return r;
            }
            finally
            {
                flag.SetValue(spr, false);
                spr.Destroy();
            }
        }
    }
}

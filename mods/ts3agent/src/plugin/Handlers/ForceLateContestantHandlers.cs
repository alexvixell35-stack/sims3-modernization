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
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // eatlate_force and showstagegone_force (repros eatlate-force and showstagegone-force, docs/2977). New Sims, removed at the end.
    //   eatlate_force {op: "run"}         a Sim walks to an eating contest that begins before it is there; then the first step of one that comes to a contest that is over
    //   showstagegone_force {op: "run"}   a SimFest stage starts the show of a contestant who has left the world; control: of one who is there
    //   {op: "read"}                      the result
    public static partial class Handlers
    {
        const BindingFlags kLco = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void LcoLoop(StateMachineClient smc, InteractionInstance.LoopData d);
        delegate void LcoShow(Sim actor);
        static Dictionary<string, object> sLco;

        static void RegisterForceLateContestant()
        {
            Dispatcher.Register("eatlate_force", ForceEatLate);
            Dispatcher.Register("showstagegone_force", ForceShowStageGone);
        }

        static Lot LcoHome() { return Household.ActiveHousehold.LotHome; }

        static Vector3 LcoSpot()
        {
            for (int i = 0; i < 60; i++)
            {
                Vector3 p = LcoHome().GetRandomPosition(false, true, TerrainType.LotTerrain | TerrainType.LotFloor, (sbyte)0);
                if (Sim.ActiveActor.IsPointInLotSafelyRoutable(LcoHome(), p)) return p;
            }
            throw new McpException("setup: no free spot on the home lot");
        }

        static Sim LcoSim()
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = "Test"; d.LastName = "Late";
            Household h = Household.Create();
            h.SetName("Late");
            h.Add(d);
            Sim s = d.Instantiate(LcoSpot());
            if (s == null) throw new McpException("setup: the new Sim did not appear");
            s.GreetSimOnLot(LcoHome());  // a stranger who was not asked in finds no route on a home lot
            return s;
        }

        static void LcoGone(Sim s)
        {
            if (s == null) return;
            Household h = s.Household;
            if (!s.HasBeenDestroyed) s.Destroy();
            if (h != null && h != Household.ActiveHousehold) h.Destroy();
        }

        // The hot dog contest of Seasons, with its places for the contestants. It stands only on festival lots and is not in the catalogue.
        static GameObject LcoTable()
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98B057uL, 0x319E4F1Du, 0x78000000u)) as GameObject;
            if (g == null || g.GetType().Name != "HotdogEatingContestStand") throw new McpException("setup: no hot dog eating contest: " + (g == null ? "none" : g.GetType().Name));
            for (int n = 0; n < 20; n++)
            {
                Vector3 pos = LcoSpot(), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(g, ref pos, ref fwd)) continue;
                g.SetPosition(pos); g.SetForward(fwd); g.AddToWorld();
                return g;
            }
            g.Destroy();
            throw new McpException("setup: no room for the contest on the home lot");
        }

        static bool LcoAt(Sim s, InteractionInstance i) { return s.InteractionQueue != null && s.InteractionQueue.HasInteraction(i); }

        static void LcoEat(Dictionary<string, object> r)
        {
            GameObject table = null; Sim late = null;
            try
            {
                table = LcoTable();
                late = LcoSim();
                Ticks(30);
                Type stand = table.GetType().BaseType, t = stand.GetNestedType("ParticipateInContest", kLco);
                FieldInfo state = stand.GetField("CurrentContestState", kLco), ready = t.GetField("mEnteredStateMachine", kLco), eaters = stand.GetField("mEaters", kLco);
                InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kLco).GetValue(null);
                late.InteractionQueue.CancelAllInteractions();
                InteractionInstance i = d.CreateInstance(table, late, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                if (!late.InteractionQueue.AddNext(i)) throw new McpException("setup: the Sim may not enter the contest");
                if (!WaitReady(delegate { return eaters.GetValue(table) != null && Array.IndexOf((Sim[])eaters.GetValue(table), late) >= 0; }, 3000)) throw new McpException("setup: the Sim did not set out for the contest");
                state.SetValue(table, Enum.ToObject(state.FieldType, 3));  // Active: the others have begun
                WaitReady(delegate { return (bool)ready.GetValue(i) || !LcoAt(late, i); }, 6000);
                bool got = (bool)ready.GetValue(i);
                Ticks(300);
                bool eats = LcoAt(late, i);
                r["late"] = "comes to a contest that has begun: got ready " + got + ", still at the table later " + eats + (late.HasBeenDestroyed ? ", reset and gone" : "");
                state.SetValue(table, Enum.ToObject(state.FieldType, 4));  // Ended
                r["control"] = "leaves when the contest ends " + (!eats || WaitReady(delegate { return !LcoAt(late, i); }, 3000));

                if (late.HasBeenDestroyed) { LcoGone(late); late = LcoSim(); Ticks(30); }  // the reset of a Sim without a home takes it out of the world
                InteractionInstance over = d.CreateInstance(table, late, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                MethodInfo m = t.GetMethod("Loop", kLco, null, new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, null);
                LcoLoop loop = (LcoLoop)Delegate.CreateDelegate(typeof(LcoLoop), over, m);  // bind-ok: EA's method, swapped or not
                string error = null;
                try { loop(null, new InteractionInstance.LoopData()); }
                catch (ResetException) { throw; }
                catch (Exception e) { error = e.GetType().Name; }
                late.ClearExitReasons();
                r["over"] = "comes to a contest that is over: " + (error ?? "leaves");
                r["ok"] = got && eats && error == null;
            }
            finally
            {
                LcoGone(late);
                if (table != null) table.Destroy();
            }
        }

        static string LcoTry(LcoShow show, Sim s)
        {
            try { show(s); return null; }
            catch (ResetException) { throw; }
            catch (Exception e) { return e.GetType().Name; }
        }

        static void LcoStage(Dictionary<string, object> r)
        {
            GameObject stage = null; Sim gone = null, here = null;
            try
            {
                stage = GlobalFunctions.CreateObject("BookWritten", ProductVersion.BaseGame, LcoSpot(), 0, Vector3.UnitZ, typeof(ShowStageSmall).FullName, null) as GameObject;
                if (!(stage is ShowStage)) throw new McpException("setup: no stage");
                gone = LcoSim(); here = LcoSim();
                Ticks(30);
                LcoShow show = (LcoShow)Delegate.CreateDelegate(typeof(LcoShow), stage, typeof(ShowStage).GetMethod("StartAutonomousShow", kLco));  // bind-ok: EA's method, swapped or not
                r["control"] = "a contestant who is there: " + (LcoTry(show, here) ?? "no error");
                gone.Destroy();
                if (!WaitReady(delegate { return gone.InteractionQueue == null; }, 600)) throw new McpException("setup: the Sim who left still has a queue");
                string error = LcoTry(show, gone);
                r["gone"] = "a contestant who left the world during the introduction: " + (error ?? "no show is started");
                r["ok"] = error == null;
            }
            finally
            {
                LcoGone(gone); LcoGone(here);
                if (stage != null) stage.Destroy();
            }
        }

        delegate void LcoRun(Dictionary<string, object> r);
        static object LcoCommand(Args a, string name, LcoRun run)
        {
            if (a.Str("op", "read") == "run")
            {
                if (sLco != null && !sLco.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sLco = Util.Obj();
                r["test"] = name;
                RunAsync(name + "_force", delegate
                {
                    try { run(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sLco == null || (string)sLco["test"] != name) throw new McpException("not started");
            if (!sLco.ContainsKey("done")) throw new McpException("still running");
            if (sLco.ContainsKey("error")) throw new McpException((string)sLco["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sLco) if (k.Key != "ok" && k.Key != "done" && k.Key != "test") o[k.Key] = k.Value;
            o["line"] = name + " force (switch " + (ModOn(name) == true ? "on" : "off") + "); verdict: " + ((bool)sLco["ok"] ? "FIXED" : "BROKEN");
            return o;
        }

        static object ForceEatLate(Args a)
        {
            RequireLive();
            return LcoCommand(a, "eatlate", LcoEat);
        }

        static object ForceShowStageGone(Args a)
        {
            RequireLive();
            return LcoCommand(a, "showstagegone", LcoStage);
        }
    }
}

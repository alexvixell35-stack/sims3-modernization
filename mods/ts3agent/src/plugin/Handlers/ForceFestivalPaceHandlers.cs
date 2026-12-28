using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // festivalpace_force (repro festivalpace-force, docs/2980). Counts the work, not the time, but for the search of a fight's ground.
    //   {op: "run"}    a stage with a prop, a crowd, a snowboard ramp and a borrowed snowboard, all new and removed at the end; the ground of a snowball fight
    //   {op: "read"}   what each of the five did
    public static partial class Handlers
    {
        const BindingFlags kFpc = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FpcDo();
        delegate bool FpcAsk();
        delegate bool FpcJig(Vector3 start, string jig, ProductVersion version, ref SnowWaterFight made);
        static Dictionary<string, object> sFpc;
        static int sFpcCalls;

        public class FpcCount
        {
            public void Model(string name, ProductVersion version) { sFpcCalls++; }
        }

        static void RegisterForceFestivalPace() { Dispatcher.Register("festivalpace_force", ForceFestivalPace); }

        static GameObject FpcMake(ulong key, uint group, Vector3 at)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(key, 0x319E4F1Du, group)) as GameObject;
            if (g == null) throw new McpException("setup: no object " + key.ToString("x"));
            g.SetPosition(at);
            g.AddToWorld();
            return g;
        }

        static int FpcCountIn(MethodInfo ea, string counter, FpcDo work)
        {
            if (ea == null) throw new McpException("setup: no method for " + counter);
            sFpcCalls = 0;
            byte[] saved = SwapMethod(ea, typeof(FpcCount).GetMethod(counter));
            try { work(); }
            finally { RestoreMethod(ea, saved); }
            return sFpcCalls;
        }

        // Building the stage again shows a prop that was hidden.
        static bool FpcRebuilt(ShowStage stage, GameObject prop)
        {
            prop.SetHiddenFlags(HiddenFlags.Model);
            stage.PostShowCleanUp();
            return prop.GetHiddenFlags() == HiddenFlags.Nothing;
        }

        // Whether a closing venue builds its unchanged stage again; control: a stage with a turned prop.
        static bool FpcStage(Vector3 at, Dictionary<string, object> r)
        {
            ShowStage stage = null;
            GameObject prop = null;
            try
            {
                stage = (ShowStage)FpcMake(0x98D191uL, 0x58000000u, at);
                prop = FpcMake(0x98D237uL, 0x58000000u, at);
                Ticks(5);
                Slot slot = (Slot)ResourceUtils.HashString32("ContainmentSlot_13");
                prop.ParentToSlot(stage, slot);
                stage.PostShowCleanUp();  // saves the stage as it is
                if (stage.GetContainedObject(slot) != prop) throw new McpException("setup: the prop is not on the stage");
                bool same = FpcRebuilt(stage, prop);
                prop.SetForward(new Vector3(prop.ForwardVector.z, 0f, -prop.ForwardVector.x));
                bool turned = FpcRebuilt(stage, prop);
                r["stagekeep"] = "unchanged stage built again " + same + ", stage with a turned prop " + turned;
                return !same && turned;
            }
            finally { if (prop != null) prop.Destroy(); if (stage != null) stage.Destroy(); }
        }

        // In how many steps of the game a crowd is made and removed.
        static bool FpcCrowd(Vector3 at, Dictionary<string, object> r)
        {
            CrowdMonsterBase crowd = null;
            try
            {
                crowd = (CrowdMonsterBase)FpcMake(0x98D19CuL, 0x58000000u, at);
                Ticks(5);
                int before = Sims3.Gameplay.Queries.GetObjects<CrowdMonsterSACSSlave>().Length;
                long t = Simulator.TicksElapsed();
                crowd.CreateAndAttachAllSlaves();
                long made = Simulator.TicksElapsed() - t;
                Ticks(5);
                int members = Sims3.Gameplay.Queries.GetObjects<CrowdMonsterSACSSlave>().Length - before;
                t = Simulator.TicksElapsed();
                crowd.DestroyAllSlaves();
                long gone = Simulator.TicksElapsed() - t;
                Ticks(5);
                int left = Sims3.Gameplay.Queries.GetObjects<CrowdMonsterSACSSlave>().Length - before;
                r["crowdpace"] = "a crowd of " + members + " made over " + made + " pause(s), removed over " + gone + ", left over " + left;
                return members > 0 && left == 0 && made + gone > 0;
            }
            finally { if (crowd != null) crowd.Destroy(); }
        }

        // The large ground of a snowball fight where it does not fit: how long the second search takes.
        static bool FpcFight(Dictionary<string, object> r)
        {
            Type t = typeof(SnowWaterFight);
            string jig = ((string[])t.GetField("kLargeJigMedatorName", kFpc).GetValue(null))[0];
            ProductVersion version = ((ProductVersion[])t.GetField("kEPVersions", kFpc).GetValue(null))[0];
            FpcJig ask = (FpcJig)Delegate.CreateDelegate(typeof(FpcJig), t.GetMethod("TryCreateJig", kFpc));  // bind-ok: EA's method, swapped or not
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            try
            {
                int asked = 0;
                uint first = 0, second = 0;
                bool found = true;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l.IsWorldLot || l.Household == null) continue;
                    if (++asked > 12) break;
                    Vector3 p = l.GetCenterPosition();
                    uint[] us = new uint[2];
                    for (int i = 0; i < 2; i++)
                    {
                        SnowWaterFight made = null;
                        w.Restart();
                        found = ask(p, jig, version, ref made);
                        us[i] = (uint)w.GetElapsedTime();
                        if (made != null) made.Destroy();
                        Ticks(2);
                    }
                    first = us[0]; second = us[1];
                    if (!found) break;
                }
                r["fightarea"] = "lot " + asked + ", large ground found " + found + ", first search " + first + " us, second " + second + " us";
                return !found && second * 10 < first;
            }
            finally { w.Dispose(); }
        }

        // The ramp's exits after a ride, and how often a borrowed board changes its model.
        static bool FpcRamp(Vector3 at, Dictionary<string, object> r)
        {
            HalfPipe ramp = null;
            Snowboard board = null;
            try
            {
                ramp = (HalfPipe)FpcMake(0x98B016uL, 0x78000000u, at);
                Ticks(5);
                Type use = typeof(HalfPipe).GetNestedType("UseHalfPipe", kFpc);
                InteractionDefinition d = (InteractionDefinition)use.GetField("Singleton", kFpc).GetValue(null);
                InteractionInstance ride = d.CreateInstance(ramp, Sim.ActiveActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                uint a = ResourceUtils.HashString32("snowboardHalfpipe_placementPathing_exit_Shape4"), b = ResourceUtils.HashString32("snowboardHalfpipe_placementPathing_exit_Shape2");
                ((FpcDo)Delegate.CreateDelegate(typeof(FpcDo), ride, use.GetMethod("PushSimsFromExit", kFpc)))();  // bind-ok: EA's method, swapped or not
                bool closed = ramp.IsFootprintEnabled(a) || ramp.IsFootprintEnabled(b);
                ((FpcDo)Delegate.CreateDelegate(typeof(FpcDo), ramp, typeof(HalfPipe).GetMethod("DisableExitFootprints", kFpc)))();  // bind-ok: EA's method, swapped or not
                bool open = !ramp.IsFootprintEnabled(a) && !ramp.IsFootprintEnabled(b);
                r["rampfence"] = "exits closed at the end of a ride " + closed + ", open afterwards " + open;

                MethodInfo model = typeof(GameObject).GetMethod("SetModel", kFpc, null, new Type[] { typeof(string), typeof(ProductVersion) }, null);
                FpcAsk get = (FpcAsk)Delegate.CreateDelegate(typeof(FpcAsk), ride, use.GetMethod("TryCreateOrGetBoardFromInventory", kFpc));  // bind-ok: EA's method, swapped or not
                int models = FpcCountIn(model, "Model", delegate
                {
                    get();
                    board = use.GetField("mSnowboard", kFpc).GetValue(ride) as Snowboard;
                    if (board != null) board.SetModelAndSlurp(Snowboard.SnowboardModelState.InUse);
                });
                if (board == null || board.IsOwned) throw new McpException("setup: the active Sim has a snowboard of its own");
                object state = typeof(Snowboard).GetField("mCurrentModelState", kFpc).GetValue(board);
                r["boardonce"] = "a borrowed board got a model " + models + " time(s), at the ride: " + state;
                r["ramp ok"] = !closed && open;
                return models == 1 && (Snowboard.SnowboardModelState)state == Snowboard.SnowboardModelState.InUse;
            }
            finally { if (board != null && !board.IsOwned) board.Destroy(); if (ramp != null) ramp.Destroy(); }
        }

        static object ForceFestivalPace(Args a)
        {
            RequireLive();
            if (a.Str("op", "read") == "run")
            {
                if (sFpc != null && !sFpc.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sFpc = Util.Obj();
                RunAsync("festivalpace_force", delegate
                {
                    try
                    {
                        Vector3 at = Sim.ActiveActor.Household.LotHome.GetCenterPosition();
                        bool stage = FpcStage(at, r), crowd = FpcCrowd(at, r), fight = FpcFight(r), board = FpcRamp(at, r);
                        r["ok"] = stage && crowd && fight && board && (bool)r["ramp ok"];
                        r["passed"] = "stagekeep " + stage + ", crowdpace " + crowd + ", fightarea " + fight + ", rampfence " + r["ramp ok"] + ", boardonce " + board;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sFpc == null) throw new McpException("not started");
            if (!sFpc.ContainsKey("done")) throw new McpException("still running");
            if (sFpc.ContainsKey("error")) throw new McpException((string)sFpc["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sFpc) if (k.Key != "ok" && k.Key != "done" && k.Key != "ramp ok") o[k.Key] = k.Value;
            o["line"] = "festivalpace force (switch " + (ModOn("crowdpace") == true ? "on" : "off") + "); verdict: " + ((bool)sFpc["ok"] ? "FIXED" : "BROKEN");
            return o;
        }
    }
}

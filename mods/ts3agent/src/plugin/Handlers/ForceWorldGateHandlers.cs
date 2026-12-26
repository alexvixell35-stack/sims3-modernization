using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // worldgate_force (repro worldgate-force, docs/3201): times the tomb / fog / scuba checks on the active Sim and the
    // objects of its lot, the way autonomy asks them, and reads the gate counters.
    //   {op: "probe", n: 200}  per object (up to 64 on the active lot, plus the Sim): IsObjectInATombRoom, IsObjectInAFoggedRoom
    //       (cached values, as CommonTests asks), IsPointInAFoggedRoom on its position, and ScubaLotTests by reflection with a
    //       pie-menu definition; n rounds. Line "worldgate force (switches off|on, off|on): calls <k>, us <t>, us per 1000 <r>,
    //       answers <tomb true>/<fog true>/<scuba refusals>, tomb skipped +<a>, would +<b>, scuba skipped +<c>, would +<d>,
    //       errors +<e>; verdict: BROKEN|FIXED|NOBUG". BROKEN (off) = would counters rose and every call ran EA's path;
    //       FIXED (on) = skipped counters rose by the call count. The answers must be the same in both arms.
    //       NOCASE = the world has a tomb or hidden room (Bridgeport's apartment buildings do) or a diving lot, so that gate must
    //       stay out and counts nothing: run it in a world without them (Sunset Valley).
    public static partial class Handlers
    {
        static void RegisterForceWorldGate() { Dispatcher.Register("worldgate_force", ForceWorldGate); }

        static object ForceWorldGate(Args a)
        {
            RequireLive();
            int n = Math.Max(1, Math.Min(2000, (int)a.Long("n", 200)));
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.LotCurrent == null) throw new McpException("worldgate_force: no active Sim on a lot");
            int[] c0 = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c0 == null || c0.Length <= 32816) throw new McpException("ts3fixes counters missing or too short");
            c0 = (int[])c0.Clone();
            List<IGameObject> objs = new List<IGameObject>();
            objs.Add(sim);
            foreach (GameObject o in sim.LotCurrent.GetObjects<GameObject>()) { if (objs.Count >= 65) break; if (o != null && !o.HasBeenDestroyed && !(o is Sim)) objs.Add(o); }
            MethodInfo scuba = typeof(InteractionDefinitionUtilities).GetMethod("ScubaLotTests", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (scuba == null) throw new McpException("worldgate_force: ScubaLotTests not found");
            InteractionDefinition def = Sims3.Gameplay.Objects.Plumbing.Sink.WashHands.Singleton;
            int tombs = 0, fogs = 0, refusals = 0, calls = 0;
            StopWatch sw = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            sw.Restart();
            for (int r = 0; r < n; r++)
            {
                foreach (IGameObject o in objs)
                {
                    if (TombRoomManager.IsObjectInATombRoom(o)) tombs++;
                    if (TombRoomManager.IsObjectInAFoggedRoom(o, true)) fogs++;
                    if (TombRoomManager.IsPointInAFoggedRoom(o.Position)) fogs++;
                    calls += 3;
                }
            }
            sw.Stop();
            float tombUs = sw.GetElapsedTimeFloat();
            object[] args = new object[4];
            sw.Restart();
            for (int r = 0; r < Math.Max(1, n / 10); r++)
            {
                foreach (IGameObject o in objs)
                {
                    args[0] = def; args[1] = sim; args[2] = o; args[3] = default(InteractionInstanceParameters);
                    if (scuba.Invoke(null, args).ToString() != "Pass") refusals++;
                    calls++;
                }
            }
            sw.Stop();
            float scubaUs = sw.GetElapsedTimeFloat();
            int[] c1 = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int tSkip = c1[32810] - c0[32810], tWould = c1[32811] - c0[32811], sSkip = c1[32813] - c0[32813], sWould = c1[32814] - c0[32814];
            int err = c1[32812] - c0[32812] + c1[32815] - c0[32815] + c1[32816] - c0[32816];
            bool? tf = ModOn("tombfogskip"), sl = ModOn("scubalotskip");
            bool on = tf == true && sl == true;
            int content = c1[32809];  // the last scan's bits: 1 tomb or hidden rooms, 2 diving lots
            string v = err == 0 && content != 0 ? "NOCASE" : err > 0 ? "NOBUG" : !on && tWould > 0 && sWould > 0 && tSkip == 0 && sSkip == 0 ? "BROKEN"
                : on && tSkip > 0 && sSkip > 0 && tWould == 0 && sWould == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "worldgate force (switches " + (tf == true ? "on" : "off") + ", " + (sl == true ? "on" : "off") + "): objects " + objs.Count + ", calls " + calls
                + ", tomb/fog us " + tombUs.ToString("F0") + ", scuba us " + scubaUs.ToString("F0") + ", answers " + tombs + "/" + fogs + "/" + refusals
                + ", tomb skipped +" + tSkip + ", would +" + tWould + ", scuba skipped +" + sSkip + ", would +" + sWould + ", errors +" + err + ", world content " + content + "; verdict: " + v;
            res["tomb_us"] = tombUs; res["scuba_us"] = scubaUs; res["answers"] = tombs + "/" + fogs + "/" + refusals;
            return res;
        }
    }
}

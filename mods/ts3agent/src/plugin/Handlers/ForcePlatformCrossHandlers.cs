using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // platformcross_force (repro platformcross-force, docs/2971): does a Sim on a platform's edge still make the game rebuild the routing map?
    //   {op: "run"}    times the switch of a lane's footprint; then the active Sim walks up and down over that lane, and every tick looks
    //                  whether the footprint is on
    //   {op: "read"}   the result
    public static partial class Handlers
    {
        static Dictionary<string, object> sPcf;

        static void RegisterForcePlatformCross() { Dispatcher.Register("platformcross_force", ForcePlatformCross); }

        static bool PcfPlan(Sim s, Vector3 from, Vector3 to)
        {
            RoutePlanResult r = s.CreateRoute().PlanToPointFromPoint(from, to);
            return r.Succeeded() && r.mDistanceTotal < 6f;
        }

        // the nearest lane on a community lot that a Sim can use both ways
        static bool PcfLane(Sim s, out Platform best, out Slot[] slots, out Vector3[] at)
        {
            best = null; slots = null; at = null;
            float near = float.MaxValue;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (!lot.IsCommunityLot) continue;
                foreach (Platform p in lot.GetObjects<Platform>())
                {
                    PlatformPortalComponent c = p.PlatformPortalComponent;
                    if (c == null || (p.Position - s.Position).LengthSqr() >= near) continue;
                    Slot[] o = c.GetRoutingSlotsForGroupSide(PlatformPortalComponent.RoutingSlotGroupSide.Outside);
                    Slot[] i = c.GetRoutingSlotsForGroupSide(PlatformPortalComponent.RoutingSlotGroupSide.Inside);
                    for (int k = 0; k < o.Length; k++)
                    {
                        if (o[k] == Slot.None || i[k] == Slot.None) continue;
                        Vector3 low = p.GetPositionOfSlot(o[k]) - p.GetForwardOfSlot(o[k]) * 0.4f, high = p.GetPositionOfSlot(i[k]) - p.GetForwardOfSlot(i[k]) * 0.4f;
                        if (!PcfPlan(s, low, high) || !PcfPlan(s, high, low)) continue;
                        best = p; near = (p.Position - s.Position).LengthSqr();
                        slots = new Slot[] { o[k], i[k] }; at = new Vector3[] { low, high };
                        break;
                    }
                }
            }
            return best != null;
        }

        static bool PcfFootprint(Platform p)
        {
            uint n = p.PlatformPortalComponent.GetNumLanes();
            for (uint k = 0; k < n; k++)
                foreach (Slot x in p.PlatformPortalComponent.GetSlotsForLaneIndex(k)) if (p.IsFootprintEnabled((uint)x)) return true;
            return false;
        }

        static void PcfRun(Dictionary<string, object> r)
        {
            Sim s = Sim.ActiveActor;
            Platform p; Slot[] slots; Vector3[] at;
            if (!PcfLane(s, out p, out slots, out at)) throw new McpException("no platform lane that works both ways on a community lot of this town");
            float worst = 0f, sum = 0f;
            StopWatch sw = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    Simulator.Sleep(0u);
                    sw.Restart();
                    if ((i & 1) == 0) p.EnableFootprint((uint)slots[0]); else p.DisableFootprint((uint)slots[0]);
                    float ms = sw.GetElapsedTimeFloat() / 1000f;
                    sum += ms; if (ms > worst) worst = ms;
                }
            }
            finally { sw.Dispose(); }
            Vector3 home = s.Position;
            s.Autonomy.IncrementAutonomyDisabled();
            try
            {
                s.SetObjectToReset();
                Simulator.Sleep(30u);
                s.SetPosition(at[0]);
                int[] seen = new int[2]; bool[] there = new bool[2];
                for (int d = 0; d < 2; d++)
                {
                    Vector3 to = at[1 - d];
                    Terrain.GoHere go = (Terrain.GoHere)Terrain.GoHere.GetSingleton(s, to).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    go.SetDestination(to, false);
                    s.InteractionQueue.Add(go);
                    for (int t = 0; t < 1500 && !there[d]; t++)
                    {
                        Simulator.Sleep(1u);
                        if (PcfFootprint(p)) seen[d]++;
                        there[d] = World.IsOnPlatform(s.Position) == (d == 0) && s.InteractionQueue.Count == 0;
                    }
                }
                r["line"] = "platform on " + p.LotCurrent.Name + ": one footprint switch " + (sum / 6f).ToString("F1") + " ms, worst " + worst.ToString("F1") + " ms; up " + (there[0] ? "ok" : "FAILED") + ", down "
                    + (there[1] ? "ok" : "FAILED") + "; ticks with the footprint on: up " + seen[0] + ", down " + seen[1];
                if (!there[0] || !there[1]) throw new McpException("the Sim did not cross: " + r["line"]);
                r["ok"] = seen[0] + seen[1] == 0;
            }
            finally
            {
                s.Autonomy.DecrementAutonomyDisabled();
                s.SetPosition(home);
            }
        }

        static object ForcePlatformCross(Args a)
        {
            if (a.Str("op", "read") == "run")
            {
                RequireLive();
                if (sPcf != null && !sPcf.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sPcf = Util.Obj();
                RunAsync("platformcross_force", delegate
                {
                    try { PcfRun(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sPcf == null) throw new McpException("not started");
            if (!sPcf.ContainsKey("done")) throw new McpException("still running");
            if (sPcf.ContainsKey("error")) throw new McpException((string)sPcf["error"]);
            return "platformfpskip force (switch " + (ModOn("platformfpskip") == true ? "on" : "off") + "): " + sPcf["line"] + "; verdict: " + ((bool)sPcf["ok"] ? "FIXED" : "BROKEN");
        }
    }
}

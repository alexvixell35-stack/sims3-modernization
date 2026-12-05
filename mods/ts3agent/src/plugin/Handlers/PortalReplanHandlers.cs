using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // portal_replan: forces the replan request that ladderkeep / spiralkeep / stairkeep (ts3fixes LadderKeep.cs) keep.
    // In normal play it comes from EA's PathAdaptor (the route's destination object changed its footprint or the
    // destination part), ScriptAdaptor (ExitReason.Replan) or RoutingComponent.OnRoutingDataChanged (options change,
    // edit town, Punishment); Go Here walks to a point (stair_trial, stair_force trials) have no destination object, so
    // they never get one.
    //   portal_replan {start: true, near?: 1.5, cool_s?: 8, max?: 40, kinds?: ["stairs","ladder","spiral"]}
    //     Every frame: a Sim whose current route action is a PortalAnimateThroughAction of one of those portals, before
    //     its animation began and within `near` m (flat, same level) of its lane start, gets EA's
    //     RoutingComponent.OnRoutingDataChanged() (ForceRouteReplan(false) -> the action's ForceReplan(false)). At most
    //     once per Sim per cool_s wall-clock seconds and `max` in all, so the compare arm's stop-replan-walk is not looped.
    //   portal_replan {stop: true} / {result: true} -> fired per kind, skipped (route without replan), last line.
    public static partial class Handlers
    {
        static void RegisterPortalReplan() { Dispatcher.Register("portal_replan", PortalReplan); }

        static int sPrpGen, sPrpMax, sPrpCoolMs, sPrpFired, sPrpNoReplan, sPrpErrors, sPrpTicks;
        static float sPrpNear = 1.5f;
        static bool sPrpStairs, sPrpLadder, sPrpSpiral;
        static string sPrpLast = "";
        static readonly Dictionary<string, int> sPrpByKind = new Dictionary<string, int>();
        static readonly Dictionary<ulong, int> sPrpLastMs = new Dictionary<ulong, int>();

        static object PortalReplan(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            if (a.Bool("start", false))
            {
                RequireLive();
                int gen = ++sPrpGen;
                sPrpNear = (float)a.Double("near", 1.5);
                sPrpCoolMs = (int)(a.Double("cool_s", 8) * 1000);
                sPrpMax = (int)a.Long("max", 40);
                List<object> kinds = a.List("kinds");
                sPrpStairs = kinds == null || kinds.Contains("stairs");
                sPrpLadder = kinds == null || kinds.Contains("ladder");
                sPrpSpiral = kinds == null || kinds.Contains("spiral");
                sPrpFired = sPrpNoReplan = sPrpErrors = sPrpTicks = 0;
                sPrpLast = "";
                sPrpByKind.Clear();
                sPrpLastMs.Clear();
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    while (gen == sPrpGen && sPrpFired < sPrpMax)
                    {
                        sPrpTicks++;
                        try { PrpScan(); } catch (ResetException) { throw; } catch (Exception) { sPrpErrors++; }
                        Simulator.Sleep(0);
                    }
                }));
                r["started"] = true;
                return r;
            }
            if (a.Bool("stop", false)) { sPrpGen++; r["stopped"] = true; }
            List<string> by = new List<string>();
            foreach (KeyValuePair<string, int> kv in sPrpByKind) by.Add(kv.Key + " " + kv.Value);
            r["summary"] = "portal_replan: fired " + sPrpFired + " (" + string.Join(", ", by.ToArray()) + "), route without replan "
                + sPrpNoReplan + ", scans " + sPrpTicks + ", errors " + sPrpErrors + (sPrpLast.Length > 0 ? "; last: " + sPrpLast : "");
            return r;
        }

        static string PrpKind(PortalComponent pc)
        {
            if (pc == null) return null;
            string n = pc.GetType().Name;  // exact types, as LadderKeep.cs (no Sims3GameplayObjects type refs needed)
            if (n == "StairsPortalComponent") return sPrpStairs ? "stairs" : null;
            if (n == "LadderPortalComponent") return sPrpLadder ? "ladder" : null;
            if (n == "StaircaseSpiralPortalComponent") return sPrpSpiral ? "spiral" : null;
            return null;
        }

        static void PrpScan()
        {
            int now = System.Environment.TickCount;
            foreach (Sim sim in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (sPrpFired >= sPrpMax) return;
                if (sim == null || sim.HasBeenDestroyed || sim.RoutingComponent == null) continue;
                PortalAnimateThroughAction act = sim.RoutingComponent.GetCurrentRouteAction() as PortalAnimateThroughAction;
                if (act == null || act.AnimationStarted) continue;
                GameObject portal = act.PortalObject;
                if (portal == null || portal.HasBeenDestroyed) continue;
                string kind = PrpKind(portal.PortalComponent);
                if (kind == null) continue;
                int last;
                if (sPrpLastMs.TryGetValue(sim.ObjectId.Value, out last) && now - last < sPrpCoolMs) continue;
                PortalComponent.LaneInfo lane;
                if (!portal.PortalComponent.GetLaneInfo(sim, out lane) || lane.mLaneSlots == null || lane.mLaneSlots.Length < 2) continue;
                Vector3 d = sim.Position - portal.GetPositionOfSlot(lane.mLaneSlots[0]);
                if (d.y > 1.5f || d.y < -1.5f || d.x * d.x + d.z * d.z > sPrpNear * sPrpNear) continue;
                sPrpLastMs[sim.ObjectId.Value] = now;
                Route route = sim.RoutingComponent.GetCurrentRoute();
                if (route != null && !route.ReplanAllowed) { sPrpNoReplan++; continue; }
                sim.RoutingComponent.OnRoutingDataChanged();  // EA's own entry: ForceRouteReplan(false) on the current follow action
                sPrpFired++;
                int n;
                sPrpByKind.TryGetValue(kind, out n);
                sPrpByKind[kind] = n + 1;
                sPrpLast = kind + " " + sim.FullName + " " + Math.Sqrt(d.x * d.x + d.z * d.z).ToString("0.00") + " m from the lane start";
            }
        }
    }
}

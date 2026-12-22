using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Agent
{
    // swimherewide_force (repro swimherewide-force, docs/2660): EA's SwimHere pool branch plans one 1 m ring around the
    // clicked point; when every goal there is blocked it walks to the edge and fails, although the pool is free further away.
    //   {op: "setup"}   picks a pool with Inside and Outside lanes, a point D in it (centroid of its Inside slots, else the
    //                   first Inside slot) and an NPC Sim (not selectable, not in the active household, human, teen or older,
    //                   not swimming); puts the Sim at an Outside slot (repro setup, as setup_sims does) and blocks a
    //                   2.6 m square around D with EA's own impassable footprint (a hidden "DynamicSlot" object and
    //                   Route.AddDiscourageFootprint(highImpassable), the way LotManager reserves a Sim's spot). Then it
    //                   plans EA's 1 m ring and the 1-4 m ring from the Sim (plans only, no walk) and reports whether the
    //                   bug state holds: 1 m fails on the goal side, the wide ring reaches the same pool.
    //   {op: "trigger"} queues EA's own SwimHere (SwimHere.Singleton, destination D) on the Sim; counters taken right before.
    //   {op: "read"}    line "swimherewide force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas.
    //                   BROKEN = would 28761 up, nothing fixed; FIXED = fixed 28760 up, no would.
    //   {op: "undo"}    removes the footprint and the hidden object.
    public static partial class Handlers
    {
        static void RegisterForceSwimHereWide() { Dispatcher.Register("swimherewide_force", ForceSwimHereWide); }

        const int kShwFixed = 28760, kShwWould = 28761, kShwNone = 28762, kShwErr = 28763;
        static Sim sShwSim;
        static Pool sShwPool;
        static Vector3 sShwDest;
        static GameObject sShwBlock;
        static int[] sShwBase;
        static string sShwState = "";

        static int[] ShwCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kShwErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool ShwGoalSide(RoutePlanResultType t)
        {
            return t == RoutePlanResultType.FailedBecauseDestinationPointsAreAllObstructed || t == RoutePlanResultType.FailedDestinationBlockedBySim
                || t == RoutePlanResultType.FailedBecauseNoDestinationSpecified;
        }

        // The options SwimHere.SetSpecialRouteOptions sets (GoHere's mermaid option off for a land Sim), for the probe plans.
        static RoutePlanResult ShwProbe(Sim s, float min, float max, float spacing, out Vector3 end)
        {
            Route r = s.CreateRoute();
            r.SetOption2(Route.RouteOption2.RouteAsMermaid, false);
            r.SetOption(Route.RouteOption.EnableWaterPlanning, true);
            r.SetOption(Route.RouteOption.DoNotEmitDegenerateRoutesForRadialRangeGoals, true);
            r.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, false);
            r.SetOption(Route.RouteOption.CheckForFootprintsNearGoals, true);
            r.SetOption2(Route.RouteOption2.EnablePlanningAsBoat, false);
            RadialRangeDestination d = new RadialRangeDestination();
            d.mCenterPoint = sShwDest;
            d.mfMinRadius = min;
            d.mfMaxRadius = max;
            d.mfPreferredSpacing = spacing;
            d.ScoreFunctionWeights[2] = 1f;
            r.AddDestination(d);
            RoutePlanResult res = r.Plan();
            end = Vector3.Invalid;
            if (res.Succeeded()) r.GetDestPoint(out end);
            return res;
        }

        static object ForceSwimHereWide(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sShwBlock != null; ShwUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                ShwUndo();
                Pool pool = null; Vector3 dest = Vector3.Invalid, edge = Vector3.Invalid;
                foreach (Pool p in Sims3.Gameplay.Queries.GetObjects<Pool>())
                {
                    if (p == null || p.HasBeenDestroyed || !p.InWorld || p.PoolPortalComponent == null) continue;
                    List<Vector3> inside = new List<Vector3>();
                    foreach (Slot s in p.PoolPortalComponent.GetRoutingSlotsForGroup(PoolPortalComponent.RoutingSlotGroup.Inside))
                        if (s != Slot.None) inside.Add(p.GetMatrixOfSlot(s).pos.V3);
                    Vector3 out0 = Vector3.Invalid;
                    foreach (Slot s in p.PoolPortalComponent.GetRoutingSlotsForGroup(PoolPortalComponent.RoutingSlotGroup.Outside))
                        if (s != Slot.None) { out0 = p.GetMatrixOfSlot(s).pos.V3; break; }
                    if (inside.Count == 0 || out0 == Vector3.Invalid) continue;
                    Vector3 sum = Vector3.Zero;
                    foreach (Vector3 v in inside) sum += v;
                    Vector3 mid = sum * (1f / inside.Count);
                    Pool at = Pool.GetPoolNearestPoint(mid);
                    Vector3 pick = at == p ? mid : inside[0];
                    if (Pool.GetPoolNearestPoint(pick) != p) continue;
                    pool = p; dest = pick; edge = out0;
                    break;
                }
                if (pool == null) throw new McpException("swimherewide_force: no pool with Inside and Outside lanes in the world");
                Sim pickSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.TeenOrAbove || s.SimDescription.IsPregnant || s.Posture is SwimmingInPool) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    pickSim = s;
                    break;
                }
                if (pickSim == null) throw new McpException("swimherewide_force: no NPC Sim in the world");
                sShwSim = pickSim; sShwPool = pool; sShwDest = dest;
                pickSim.InteractionQueue.CancelAllInteractions();
                pickSim.SetPosition(edge);
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld("DynamicSlot") as GameObject;
                if (g == null) throw new McpException("swimherewide_force: DynamicSlot not created");
                sShwBlock = g;
                g.SetHiddenFlags(HiddenFlags.Model);
                g.SetPosition(dest);
                const float h = 1.3f;
                Vector3[] sq = { new Vector3(dest.x - h, dest.y, dest.z - h), new Vector3(dest.x + h, dest.y, dest.z - h),
                    new Vector3(dest.x + h, dest.y, dest.z + h), new Vector3(dest.x - h, dest.y, dest.z + h) };
                Route.AddDiscourageFootprint(g.ObjectId.Value, sq, true, true, true);
                Vector3 e1, e2;
                RoutePlanResult near = ShwProbe(pickSim, 0f, 1f, 0.15f, out e1);
                RoutePlanResult wide = ShwProbe(pickSim, 1f, 4f, 0.5f, out e2);
                Pool wp = wide.Succeeded() ? Pool.GetPoolNearestPoint(e2) : null;
                bool state = !near.Succeeded() && ShwGoalSide(near.mType) && wp == pool;
                sShwState = "EA 1 m plan " + near.mType + ", 1-4 m plan " + wide.mType + (wp == pool ? " in the same pool" : " not in the pool") + ", bug state " + (state ? "yes" : "no");
                sShwBase = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pickSim.FullName; r["pool"] = "0x" + pool.ObjectId.Value.ToString("X"); r["lot"] = Util.LotName(pool.LotCurrent);
                r["state"] = sShwState; r["bug_state"] = state;
                return r;
            }
            if (sShwSim == null || sShwPool == null) throw new McpException("swimherewide_force: run op setup first");
            if (op == "trigger")
            {
                Type t = typeof(Pool).Assembly.GetType("Sims3.Gameplay.Pools.SwimHere");
                FieldInfo f = t == null ? null : t.GetField("Singleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                InteractionDefinition def = f == null ? null : f.GetValue(null) as InteractionDefinition;
                if (def == null) throw new McpException("swimherewide_force: SwimHere.Singleton not found");
                InteractionInstance ii = def.CreateInstance(Terrain.Singleton, sShwSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                Terrain.GoHere gh = ii as Terrain.GoHere;
                if (gh == null) throw new McpException("swimherewide_force: SwimHere instance not created");
                gh.SetDestination(sShwDest, false);
                SetClickHit(ii, sShwDest);
                sShwBase = (int[])ShwCounters().Clone();
                bool queued = sShwSim.InteractionQueue.Add(ii);
                Dictionary<string, object> q = Util.Obj();
                q["queued"] = queued;
                return q;
            }
            if (op != "read") throw new McpException("swimherewide_force: op setup|trigger|read|undo");
            if (sShwBase == null) throw new McpException("swimherewide_force: run op trigger before read");
            int[] c = ShwCounters();
            int would = c[kShwWould] - sShwBase[kShwWould], fixd = c[kShwFixed] - sShwBase[kShwFixed], none = c[kShwNone] - sShwBase[kShwNone], err = c[kShwErr] - sShwBase[kShwErr];
            bool? on = ModOn("swimherewide");
            bool swimming = sShwSim.Posture is SwimmingInPool;
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "swimherewide force (switch " + (on == true ? "on" : "off") + "): " + sShwSim.FullName + ", pool 0x" + sShwPool.ObjectId.Value.ToString("X")
                + "; setup: " + sShwState + "; would " + would + ", fixed " + fixd + ", no spot " + none + ", errors " + err + ", swimming " + swimming + "; verdict: " + verdict;
            res["would_28761"] = would; res["fixed_28760"] = fixd; res["nospot_28762"] = none; res["errors_28763"] = err;
            return res;
        }

        static void ShwUndo()
        {
            if (sShwBlock != null)
            {
                try { Route.RemoveDiscourageFootprint(sShwBlock.ObjectId.Value); } catch (Exception) { }
                try { sShwBlock.Destroy(); } catch (Exception) { }
            }
            sShwBlock = null;
        }
    }
}

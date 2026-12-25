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
    // swimherewide_force (repro swimherewide-force, docs/2692): EA's SwimHere pool branch plans one 1 m ring around the
    // clicked point; when every goal there is blocked it walks to the edge and fails, although the pool is free further away.
    //   {op: "setup"}   puts an NPC Sim at the edge of each pool in turn (repro setup) and takes the first point in it (middle, then the Inside
    //                   slots) where EA's 1 m ring can be planned while free, fails on the goal side once a 2.6 m square is blocked with EA's own
    //                   impassable footprint (Route.AddDiscourageFootprint, as LotManager reserves a Sim's spot), and the 1-4 m ring still reaches
    //                   the same pool. Plans only, no walk. bug_state false: the answer says how many points were tried and what the last plan said.
    //   {op: "trigger"} queues EA's own SwimHere (SwimHere.Singleton, destination D) on the Sim; counters taken right before.
    //   {op: "read"}    line "swimherewide force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas.
    //                   BROKEN = would 29171 up, nothing fixed; FIXED = fixed 29170 up, no would.
    //   {op: "undo"}    removes the footprint and the hidden object.
    public static partial class Handlers
    {
        static void RegisterForceSwimHereWide() { Dispatcher.Register("swimherewide_force", ForceSwimHereWide); }

        const int kShwFixed = 29170, kShwWould = 29171, kShwNone = 29172, kShwErr = 29173;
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

        static List<Vector3> ShwSlots(Pool p, PoolPortalComponent.RoutingSlotGroup group)
        {
            List<Vector3> l = new List<Vector3>();
            foreach (Slot s in p.PoolPortalComponent.GetRoutingSlotsForGroup(group))
                if (s != Slot.None) l.Add(p.GetMatrixOfSlot(s).pos.V3);
            return l;
        }

        static void ShwBlock(Vector3 dest)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("DynamicSlot") as GameObject;
            if (g == null) throw new McpException("swimherewide_force: DynamicSlot not created");
            sShwBlock = g;
            g.SetHiddenFlags(HiddenFlags.Model);
            g.SetPosition(dest);
            const float h = 1.3f;
            Vector3[] sq = { new Vector3(dest.x - h, dest.y, dest.z - h), new Vector3(dest.x + h, dest.y, dest.z - h),
                new Vector3(dest.x + h, dest.y, dest.z + h), new Vector3(dest.x - h, dest.y, dest.z + h) };
            Route.AddDiscourageFootprint(g.ObjectId.Value, sq, true, true, true);
        }

        static object ForceSwimHereWide(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sShwBlock != null; ShwUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                ShwUndo(); sShwPool = null;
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
                sShwSim = pickSim;
                pickSim.InteractionQueue.CancelAllInteractions();
                Vector3 was = pickSim.Position;
                int pools = 0, points = 0, free = 0;
                string last = "no point tried";
                Dictionary<string, object> r = Util.Obj();
                foreach (Pool p in Sims3.Gameplay.Queries.GetObjects<Pool>())
                {
                    if (p == null || p.HasBeenDestroyed || !p.InWorld || p.PoolPortalComponent == null || points >= 40) continue;
                    List<Vector3> inside = ShwSlots(p, PoolPortalComponent.RoutingSlotGroup.Inside), outside = ShwSlots(p, PoolPortalComponent.RoutingSlotGroup.Outside);
                    if (inside.Count == 0 || outside.Count == 0) continue;
                    pools++;
                    pickSim.SetPosition(outside[0]);
                    Vector3 sum = Vector3.Zero;
                    foreach (Vector3 v in inside) sum += v;
                    inside.Insert(0, sum * (1f / inside.Count));
                    for (int n = 0; n < inside.Count && n < 5; n++)
                    {
                        Vector3 dest = inside[n], end;
                        if (Pool.GetPoolNearestPoint(dest) != p) continue;
                        points++;
                        sShwDest = dest;
                        RoutePlanResult open = ShwProbe(pickSim, 0f, 1f, 0.15f, out end);  // control: EA's own ring with nothing in the way
                        if (!open.Succeeded()) { last = "unblocked 1 m plan " + open.mType; continue; }
                        free++;
                        ShwBlock(dest);
                        RoutePlanResult near = ShwProbe(pickSim, 0f, 1f, 0.15f, out end);
                        RoutePlanResult wide = ShwProbe(pickSim, 1f, 4f, 0.5f, out end);
                        Pool wp = wide.Succeeded() ? Pool.GetPoolNearestPoint(end) : null;
                        last = "blocked: EA 1 m plan " + near.mType + ", 1-4 m plan " + wide.mType + (wp == p ? " in the same pool" : " not in the pool");
                        if (!near.Succeeded() && ShwGoalSide(near.mType) && wp == p)
                        {
                            sShwPool = p; sShwState = last + ", bug state yes"; sShwBase = null;
                            r["pool"] = "0x" + p.ObjectId.Value.ToString("X"); r["lot"] = Util.LotName(p.LotCurrent); r["state"] = sShwState; r["bug_state"] = true;
                            return r;
                        }
                        ShwUndo();
                    }
                }
                pickSim.SetPosition(was);
                sShwSim = null;
                r["bug_state"] = false;
                r["state"] = pools + " pools, " + points + " points tried, " + free + " reachable while free; last: " + last;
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
            res["line"] = "swimherewide force (switch " + (on == true ? "on" : "off") + "): pool 0x" + sShwPool.ObjectId.Value.ToString("X")
                + "; setup: " + sShwState + "; would " + would + ", fixed " + fixd + ", no spot " + none + ", errors " + err + ", swimming " + swimming + "; verdict: " + verdict;
            res["would_29171"] = would; res["fixed_29170"] = fixd; res["nospot_29172"] = none; res["errors_29173"] = err;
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

using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // reachcensus (docs/904 §3; tuning kReachCensus, off). Read-only: it never changes a plan, a route, a door or autonomy.
    // For every Route.Plan / Replan of a Sim on the sim thread (RouteBackoff.cs PlanHook / ReplanHook, through ReachCache.cs
    // RcBefore / RcAfter) it asks the one shared reach key of docs/904 §2 before the plan and compares with EA's result
    // after it, per caller (the Sim's current interaction and its target type, RouteFailLog.cs RflIa) and per scope
    // (household / NPC):
    //  key = (Sim rights and species, start room, target room, door generation): a flood over the lot's
    //  IPortalConnectionObject cache from the Sim's room (EA's Sim.RecalculateAllowedRooms walk) where a portal is shut
    //  when the planner's own callback Lot.OnPortalPathPlan (every portal object, not only doors: Sim.OnPortalPathPlan,
    //  every PrivacySituation, with this Sim's current interaction) answers PortalLocked, or its IsAllowedThrough has the
    //  DoorRestriction bit (stairs refuse toddlers, horses and wild animals; doors read lock owner, household, horse,
    //  stray, service); kept per Sim while lot, start room, the lot's portal cache version (EA bumps it on every lock
    //  change, privacy start / end, build / buy) and interaction are the same, 5 s at most.
    //  target rooms = the route's own goal rooms (RccRooms, docs/904 §5.1): point / slot destination rooms, a radial range's
    //  rooms (centre + 8 directions at the mid and max radius); lot destinations stay unknown (s1380: the inside point was
    //  wrong for 37 of 41 answers, the planner ends in the yard).
    //  No fallback to the interaction target's room (s1331: all 8 WRONG were UseToilet waiting in the adjacent room).
    //  interaction = the route's own (RccRouteIa, §5.2): current, else transition (what EA's privacy callback reads), else
    //  the one the same route handle was last planned with; with no live interaction the flood is not cached.
    //  predicted = every target room is placed, indoors and not reached.
    // Counted per caller: plans, plans with a key answer, of them from the target room, predicted, fails (all, locked,
    // no path), right (predicted and failed; with DestinationPortalLocked), WRONG (predicted and the plan succeeded: one
    // capped line each), EA locked fails missed (key unknown / key said reachable: re-asked after the plan, one capped line
    // with the Sim's interactions then), player orders among the predicted.
    // Counters [97910] plans / [97911] key answers / [97912] predicted / [97913] fails / [97914] locked fails / [97915] right /
    // [97916] right locked / [97917] WRONG / [97918] WRONG household / [97919] missed locked / [97920] answers with a radial /
    // [97921] errors / [97922] floods / [97923] flood cache hits / [97924] caller rows overflow / [97925] answers with a lot
    // destination (unknown) / [97926] answers with the route-memo interaction / [97927] missed-reach re-asked after = refuse / [97928] right plans' wall time (us) / [97929] right plans timed.
    // A plan reachcache itself refused (FailFast) is not seen here: run the census with reachcache off.
    // Check: reflect_call Ts3Fixes.Fixes.ReachCensusCheck result | reset.
    public static partial class Fixes
    {
        sealed class RccRow { public int Plans, Known, Radial, LotD, IaMemo, Pred, Skipped, Fail, Locked, NoPath, Right, RightLocked, Wrong, MissUnknown, MissReach, Orders; }
        sealed class RccPend { public uint T0; public int Verdict, Kind, Start, N; public bool Hh, Order, IaMemo; public string Caller, Text; public Sim Sim; public Lot Lot; public int[] Rooms; public Dictionary<int, bool> Reached; }
        sealed class RccFlood { public ulong Lot; public int Start, Version, Ia, Tick; public Dictionary<int, bool> Reached; }

        const int kRccMaxRows = 400;
        static readonly Dictionary<string, RccRow> sRccRows = new Dictionary<string, RccRow>();
        static readonly Dictionary<uint, RccPend> sRccPend = new Dictionary<uint, RccPend>();
        static readonly Dictionary<ulong, RccFlood> sRccFloods = new Dictionary<ulong, RccFlood>();
        static readonly LineCapCore sRccCap = new LineCapCore(20, 60000, 200);
        static bool sRccOn;
        static int sRccSumTick;

        // the shared key's room graph: the planner's portal callback for every portal object + EA's IsAllowedThrough
        sealed class RccGraph : IRcRooms
        {
            public Lot L; public Sim S;
            public void Edges(int room, List<RcEdge> into)
            {
                List<IPortalConnectionObject> ps = L.GetObjectsInRoom<IPortalConnectionObject>(room);
                if (ps == null) return;
                for (int i = 0; i < ps.Count; i++)
                {
                    IPortalConnectionObject p = ps[i];
                    if (p == null) continue;
                    if (p is ElevatorInterior)
                    {
                        int[] rc = p.GetRoomConnections();
                        if (rc != null) for (int k = 0; k < rc.Length; k++) if (rc[k] != room && rc[k] != ReachCacheCore.kNoRoom) into.Add(new RcEdge(rc[k], Shut(p, room, rc[k])));
                        continue;
                    }
                    int to = p.GetAdjoiningRoom(room);
                    if (to == ReachCacheCore.kNoRoom) continue;
                    into.Add(new RcEdge(to, Shut(p, room, to)));
                }
            }
            bool Shut(IPortalConnectionObject p, int from, int to)
            {
                if ((p.IsAllowedThrough(from, to, S) & PortalRestriction.DoorRestriction) != 0) return true;
                GameObject g = p as GameObject;
                return g != null && L.OnPortalPathPlan(S, g, from, to, false) == PortalLockedCallbackResults.PortalLocked;
            }
        }

        static Dictionary<int, bool> RccReached(Sim sim, Lot lot, int start, int iaHash, int[] c)
        {
            int version = lot.GetObjectCacheVersion<IPortalConnectionObject>();
            int now = System.Environment.TickCount;
            RccFlood f;
            if (sRccFloods.TryGetValue(sim.ObjectId.Value, out f) && f.Lot == lot.LotId && f.Start == start && f.Version == version
                && f.Ia == iaHash && NoStartCore.Within(now, f.Tick, 5000))
            {
                c[97923]++;
                return f.Reached;
            }
            c[97922]++;
            List<Door> locked = sim.SimRoutingComponent != null ? sim.SimRoutingComponent.LockedDoorsDuringPlan : null;
            int keep = locked != null ? locked.Count : 0;
            Dictionary<int, bool> reached;
            try { RccGraph g = new RccGraph(); g.L = lot; g.S = sim; reached = ReachCacheCore.Flood(start, g); }
            finally { if (locked != null && locked.Count > keep) locked.RemoveRange(keep, locked.Count - keep); }  // the callback's side list
            if (sRccFloods.Count >= 256) sRccFloods.Clear();
            f = new RccFlood();
            f.Lot = lot.LotId; f.Start = start; f.Version = version; f.Ia = iaHash; f.Tick = now; f.Reached = reached;
            sRccFloods[sim.ObjectId.Value] = f;
            return reached;
        }

        // the route's goal rooms (docs/904 §5.1; no target-room fallback): point and slot destinations (their points' rooms),
        // radial ranges (centre + 8 directions at the mid and max radius: a disc that reaches into another room counts that
        // room too, so a "wait outside the door" radial is never refused), lot destinations (PlanToLotCore: the lot's inside
        // point, World.LotGetPtInside). Unknown (false) when any destination has an outdoor, unplaced or off-lot point, a
        // radial has no max radius, or the rooms overflow. kind: bit 1 radial, bit 2 lot.
        static bool RccRooms(RcDests rec, out Lot lot, int[] rooms, out int n, out int kind)
        {
            lot = null; n = 0; kind = 0;
            if (rec == null || rec.Unknown || rec.N == 0) return false;
            for (int i = 0; i < rec.N; i++)
            {
                RouteDestination d = rec.D[i];
                PointDestination p = d as PointDestination;
                if (p != null) { if (!RccAdd(p.mPoint, ref lot, rooms, ref n)) return false; continue; }
                SlotArrayDestination s = d as SlotArrayDestination;
                if (s != null)
                {
                    GameObject o = s.mTargetObject as GameObject;
                    if (o == null || s.mSlotTargets == null || s.mSlotTargets.Length == 0) return false;
                    for (int j = 0; j < s.mSlotTargets.Length; j++)
                    {
                        SlotArrayDestination.SlotTarget st = s.mSlotTargets[j];
                        if (st == null || !RccAdd(o.GetPositionOfSlot(st.mSlot), ref lot, rooms, ref n)) return false;
                    }
                    continue;
                }
                RadialRangeDestination rd = d as RadialRangeDestination;
                if (rd != null)
                {
                    Vector3 c = rd.mCenterPoint;
                    if (c == Vector3.Origin) { GameObject t = rd.mTargetObject as GameObject; if (t == null || t.HasBeenDestroyed) return false; c = t.Position; }
                    float max = rd.mfMaxRadius;
                    if (max < 0f || max > 30f) return false;  // unbounded or lot-sized: no room
                    if (rd.mfMinRadius <= 0.01f && !RccAdd(c, ref lot, rooms, ref n)) return false;
                    for (int ring = 1; ring <= 2; ring++)
                    {
                        float rad = ring == 1 ? (Math.Max(0f, rd.mfMinRadius) + max) * 0.5f : max;
                        for (int k = 0; k < 8; k++)
                        {
                            double a = k * Math.PI / 4.0;
                            Vector3 q = new Vector3(c.x + rad * (float)Math.Cos(a), c.y, c.z + rad * (float)Math.Sin(a));
                            if (!RccAdd(q, ref lot, rooms, ref n)) return false;
                        }
                    }
                    kind |= 1;
                    continue;
                }
                LotDestination ld = d as LotDestination;
                if (ld != null)
                {
                    // s1380: the planner takes any routable point of the lot (yard, porch), not its inside point: 37 of 41 lot
                    // answers were WRONG (GoHome, GoToGarden). A lot destination stays unknown.
                    kind |= 2;
                    return false;
                }
                return false;
            }
            return n > 0;
        }

        static bool RccAdd(Vector3 pt, ref Lot lot, int[] rooms, ref int n)
        {
            if (pt == Vector3.Invalid || pt == Vector3.OutOfWorld || pt == Vector3.Origin) return false;
            Lot l = LotManager.GetLotAtPoint(pt);
            if (l == null || l.IsWorldLot) return false;
            if (lot == null) lot = l;
            else if (l != lot) return false;
            int room = World.GetRoomId(l.LotId, pt, eRoomDefinition.PlacementBlocking);
            if (room <= 0 || room == ReachCacheCore.kNoRoom) return false;  // outdoors or unplaced: no refusal
            for (int i = 0; i < n; i++) if (rooms[i] == room) return true;
            if (n >= rooms.Length) return false;
            rooms[n++] = room;
            return true;
        }

        // the route's own interaction (docs/904 §5.2): what EA's privacy callback reads (current, else the transition
        // interaction), else the one this route handle was last planned with (a replan between interactions)
        static readonly Dictionary<uint, InteractionInstance> sRccIa = new Dictionary<uint, InteractionInstance>();
        static InteractionInstance RccRouteIa(Sim sim, uint handle, out bool fromMemo)
        {
            fromMemo = false;
            InteractionInstance ia = sim.CurrentInteraction;
            if (ia == null && sim.InteractionQueue != null) ia = sim.InteractionQueue.TransitionInteraction;
            if (ia != null)
            {
                if (sRccIa.Count >= 256) sRccIa.Clear();
                sRccIa[handle] = ia;
                return ia;
            }
            InteractionInstance m;
            if (sRccIa.TryGetValue(handle, out m) && m != null) { fromMemo = true; return m; }
            return null;
        }

        // before the plan (sim thread; RcBefore calls it when the switch is on)
        // true = reachskip acted: the caller returns FailFast(DestinationPortalLocked) without planning
        static bool RccBefore(ScriptCore.Route r, object destRec)
        {
            int[] c = PatchCounters();
            int now0 = System.Environment.TickCount;
            if (sRccOn && !NoStartCore.Within(now0, sRccSumTick, 600000)) { sRccSumTick = now0; if (c[97910] > 0) DiagLine(RccTotals()); }  // a totals line every 10 min
            try
            {
                IScriptProxy fp = r.Follower;
                Sim sim = fp != null ? fp.Target as Sim : null;
                if (sim == null || sim.HasBeenDestroyed) return false;
                bool fromMemo;
                InteractionInstance ia = RccRouteIa(sim, r.Handle, out fromMemo);
                RccPend p = new RccPend();
                p.IaMemo = fromMemo;
                p.Hh = IsPlayerSim(sim);
                p.Order = ia != null && ia.GetPriority().Level >= InteractionPriorityLevel.UserDirected;
                p.Caller = RflIa(ia);
                p.Verdict = ReachCacheCore.kUnknown;
                Lot lot; int n, kind; int[] rooms = new int[64];
                bool known = RccRooms(destRec as RcDests, out lot, rooms, out n, out kind);
                p.Kind = kind;
                if (known)
                {
                    Lot cur = sim.LotCurrent;
                    int start = 0;
                    bool placed = true;
                    if (cur == lot)
                    {
                        start = sim.RoomId;
                        placed = start >= 0 && start != ReachCacheCore.kNoRoom
                            && World.GetRoomId(lot.LotId, sim.Position, eRoomDefinition.PlacementBlocking) == start;
                    }
                    if (placed)
                    {
                        // the flood asks EA's callback, which reads the Sim's live queue: with no live interaction the flood
                        // is not cached (a replan between interactions must not reuse another moment's privacy answer)
                        InteractionInstance live = sim.CurrentInteraction ?? (sim.InteractionQueue != null ? sim.InteractionQueue.TransitionInteraction : null);
                        int iaHash = live != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(live) : 0;
                        if (live == null) sRccFloods.Remove(sim.ObjectId.Value);
                        p.Reached = RccReached(sim, lot, start, iaHash, c);
                        p.Verdict = ReachCacheCore.Verdict(p.Reached, rooms, n, true);
                        p.Sim = sim; p.Lot = lot; p.Start = start; p.Rooms = rooms; p.N = n;
                        if (p.Verdict == ReachCacheCore.kRefuse)
                            p.Text = sim.FullName + (p.Hh ? " household" : " npc") + ", " + p.Caller + ", rooms " + n + " (first " + rooms[0]
                                + ((kind & 2) != 0 ? ", lot dest" : (kind & 1) != 0 ? ", radial" : ", dest rooms") + (fromMemo ? ", route ia" : "") + ") from room " + start + (cur == lot ? "" : " (outside)") + ", lot 0x" + lot.LotId.ToString("X");
                    }
                }
                // RskAct also runs with only reachcensus on (read-only up to its scope test): a refusal the skip would have
                // taken counts as would [5704] with the skip switch off at runtime, and EA plans as before
                if (p.Verdict == ReachCacheCore.kRefuse && (sRskOn || sRccOn) && RskAct(sim, ia, fromMemo, p, c)) return true;
                if (!sRccOn) return false;
                p.T0 = SrcNowUs();
                if (sRccPend.Count >= 64) sRccPend.Clear();
                sRccPend[r.Handle] = p;
            }
            catch (Exception e) { c[97921]++; if (sRccCap.Take(System.Environment.TickCount)) DiagLine("reachcensus: error " + e.GetType().Name + ": " + e.Message); }
            return false;
        }

        // reachskip / reachskiphh (docs/904 §6, default off): a plan the key refuses is not run; the route gets EA's own
        // DestinationPortalLocked result at once, so the interaction fails and the Sim picks something else exactly as after
        // EA's failed plan (the RouteFail balloon included). Never for a direct player order (priority UserDirected or
        // higher), never without a live interaction (a replan between interactions), never for a lot destination (always
        // unknown). Nothing opens a door: a player-set lock or privacy is read through EA's own callbacks, never changed.
        // Counters [5700] skipped / [5701] skipped household / [5702] refused but a player order (planned) / [5703] refused
        // but no live interaction (planned) / [5704] refused, scope off (planned) / [5705] pair memo records / [5706] autonomy
        // pairs left out by a reachskip memo / [5707] of them household / [5708] skips handed locked doors (EA's walk to the door) / [5709] skips with no door found.
        static bool sRskOn;
        static readonly LineCapCore sRskCap = new LineCapCore(20, 60000, 200);
        static bool RskAct(Sim sim, InteractionInstance ia, bool fromMemo, RccPend p, int[] c)
        {
            if (p.Order) { c[5702]++; return false; }
            if (ia == null || fromMemo) { c[5703]++; return false; }
            if (!ShortcutOn(p.Hh ? "reachskiphh" : "reachskip")) { c[5704]++; return false; }
            c[5700]++;
            if (p.Hh) c[5701]++;
            if (sRccOn)
            {
                RccRow row = RccRowFor(p);
                row.Plans++; row.Known++; row.Pred++; row.Skipped++;
                c[97910]++; c[97911]++; c[97912]++;
            }
            // the pair memo (docs/904 §8): an instant refusal must not make autonomy pick the same doomed pair sooner than
            // after EA's real failed plan. The (Sim, target, interaction kind) pair is left out of autonomy (ReachCache.cs
            // RcRefusePair, before EA scores it) while the lot's portal cache version is unchanged (any lock change, privacy
            // start / end, build or buy frees it), 1 sim-hour at most. Autonomy searches only: a player's pie menu never.
            if (ia.Target != null && ia.InteractionDefinition != null && p.Lot != null)
            {
                sRcMemo.Record(sim.ObjectId.Value, ia.Target.ObjectId.Value, ia.InteractionDefinition.GetType().GetHashCode(), p.Lot.LotId,
                    p.Lot.GetObjectCacheVersion<IPortalConnectionObject>(), SimClock.CurrentTicks + SimClock.ConvertToTicks(1f, TimeUnit.Hours));
                c[5705]++;
            }
            RskDoors(sim, p, c);
            if (sRskCap.Take(System.Environment.TickCount)) DiagLine("reachskip: skipped " + p.Text);
            return true;
        }

        // EA's failure behaviour for a locked destination (SimRoutingComponent.DoRouteFailureBehavior) reads the doors the
        // planner's callback answered locked (LockedDoorsDuringPlan, filled by Sim.OnPortalPathPlan during the plan): the Sim
        // walks to the nearest such door of the goal room and plays the route failure there (DoRouteFailForDoor). A skipped
        // plan never ran the callback, so without this the Sim failed on the spot and autonomy picked again at once (s1382 /
        // s1383: 3.6 / 6.1 attempts per doomed pair against EA's 3.3). Here the same callback is asked for every door of the
        // goal rooms from a room the Sim reaches, and the doors it locks are the list EA reads: the walk to the door and the
        // balloon play as after EA's own plan. Counters [5708] skips with doors / [5709] skips with none (EA's plain balloon).
        static void RskDoors(Sim sim, RccPend p, int[] c)
        {
            SimRoutingComponent rc = sim.SimRoutingComponent;
            if (rc == null || rc.LockedDoorsDuringPlan == null || p.Lot == null || p.Rooms == null || p.Reached == null) return;
            List<Door> list = rc.LockedDoorsDuringPlan;
            list.Clear();
            for (int i = 0; i < p.N; i++)
            {
                int room = p.Rooms[i];
                List<Door> ds = p.Lot.GetObjectsInRoom<Door>(room);
                if (ds == null) continue;
                for (int k = 0; k < ds.Count; k++)
                {
                    Door d = ds[k];
                    if (d == null || d.HasBeenDestroyed) continue;
                    int other = d.GetAdjoiningRoom(room);
                    if (other == ReachCacheCore.kNoRoom || other == room || !(other == 0 || p.Reached.ContainsKey(other))) continue;
                    bool locked = (d.IsAllowedThrough(other, room, sim) & PortalRestriction.DoorRestriction) != 0
                        || p.Lot.OnPortalPathPlan(sim, d, other, room, false) == PortalLockedCallbackResults.PortalLocked;
                    if (locked && !list.Contains(d)) list.Add(d);
                }
            }
            if (list.Count > 0) c[5708]++; else c[5709]++;
        }

        static RccRow RccRowFor(RccPend p)
        {
            int[] c = PatchCounters();
            string key = (p.Hh ? "hh " : "npc ") + p.Caller;
            RccRow row;
            if (!sRccRows.TryGetValue(key, out row))
            {
                if (sRccRows.Count >= kRccMaxRows) { c[97924]++; key = p.Hh ? "hh (other)" : "npc (other)"; }
                if (!sRccRows.TryGetValue(key, out row)) { row = new RccRow(); sRccRows[key] = row; }
            }
            return row;
        }

        // after the plan: EA's result against the key's answer
        static void RccAfter(ScriptCore.Route r, RoutePlanResult res)
        {
            RccPend p;
            if (sRccPend.Count == 0 || !sRccPend.TryGetValue(r.Handle, out p)) return;
            sRccPend.Remove(r.Handle);
            int[] c = PatchCounters();
            try
            {
                RccRow row = RccRowFor(p);
                bool ok = res.mType == RoutePlanResultType.Succeeded;
                bool locked = res.mType == RoutePlanResultType.FailedBecauseDestinationPortalLocked;
                bool pred = p.Verdict == ReachCacheCore.kRefuse;
                row.Plans++; c[97910]++;
                if ((p.Kind & 2) != 0) { row.LotD++; c[97925]++; }  // lot destinations (always unknown)
                if (p.Verdict != ReachCacheCore.kUnknown)
                {
                    row.Known++; c[97911]++;
                    if ((p.Kind & 1) != 0) { row.Radial++; c[97920]++; }
                    if (p.IaMemo) { row.IaMemo++; c[97926]++; }
                }
                if (pred) { row.Pred++; c[97912]++; if (p.Order) row.Orders++; }
                if (!ok) { row.Fail++; c[97913]++; }
                if (locked) { row.Locked++; c[97914]++; }
                if (res.mType == RoutePlanResultType.FailedBecauseNoPathToDestination) row.NoPath++;
                if (pred && !ok)
                {
                    row.Right++; c[97915]++; if (locked) { row.RightLocked++; c[97916]++; }
                    long us = unchecked(SrcNowUs() - p.T0);  // RouteSources.cs clock (us, wraps after ~71 min)
                    c[97928] += (int)Math.Min(us, 10000000L); c[97929]++;  // what a skip would save: the plan's wall time
                }
                if (pred && ok)
                {
                    row.Wrong++; c[97917]++;
                    if (p.Hh) c[97918]++;
                    if (sRccCap.Take(System.Environment.TickCount)) DiagLine("reachcensus: WRONG (plan succeeded) " + p.Text);
                }
                if (locked && !pred)
                {
                    c[97919]++;
                    if (p.Verdict == ReachCacheCore.kUnknown) row.MissUnknown++;
                    else
                    {
                        row.MissReach++;
                        // diagnosis: ask the key again now, uncached, with the Sim's state after the plan (one capped line)
                        if (p.Sim != null && !p.Sim.HasBeenDestroyed && p.Lot != null)
                        {
                            sRccFloods.Remove(p.Sim.ObjectId.Value);
                            int again = ReachCacheCore.Verdict(RccReached(p.Sim, p.Lot, p.Start, -1, c), p.Rooms, p.N, true);
                            if (again == ReachCacheCore.kRefuse) c[97927]++;
                            sRccFloods.Remove(p.Sim.ObjectId.Value);
                            Sims3.Gameplay.ActorSystems.InteractionQueue q = p.Sim.InteractionQueue;
                            if (sRccCap.Take(System.Environment.TickCount))
                                DiagLine("reachcensus: missed locked (key said reachable) " + (p.Hh ? "household " : "npc ") + p.Caller + (p.IaMemo ? " (route ia)" : "")
                                    + ", rooms " + p.N + " first " + p.Rooms[0] + " from " + p.Start + ", re-asked after: " + (again == ReachCacheCore.kRefuse ? "refuse" : "reach")
                                    + ", now cur " + RflIa(p.Sim.CurrentInteraction) + " / transition " + RflIa(q != null ? q.TransitionInteraction : null)
                                    + " / head " + RflIa(q != null ? q.GetHeadInteraction() : null) + ", room now " + p.Sim.RoomId);
                        }
                    }
                }
            }
            catch (Exception e) { c[97921]++; if (sRccCap.Take(System.Environment.TickCount)) DiagLine("reachcensus: error after " + e.GetType().Name); }
        }

        static string RccTotals()
        {
            int[] c = PatchCounters();
            return "reachcensus: plans " + c[97910] + ", key answers " + c[97911] + " (radial " + c[97920] + ", route ia " + c[97926] + "), lot destinations (unknown) " + c[97925] + ", predicted " + c[97912]
                + ", fails " + c[97913] + " (locked " + c[97914] + "), right " + c[97915] + " (locked " + c[97916] + "), WRONG " + c[97917]
                + " (household " + c[97918] + "), missed locked " + c[97919] + ", floods " + c[97922] + " (hits " + c[97923] + "), errors " + c[97921]
                + ", rows " + sRccRows.Count + " (overflow " + c[97924] + "), right plans' time " + c[97928] / 1000 + " ms in " + c[97929]
                + "; reachskip: skipped " + c[5700] + " (household " + c[5701] + "), refused but planned: order " + c[5702] + ", no live interaction " + c[5703] + ", scope off " + c[5704]
                + ", doors " + c[5708] + " (none " + c[5709] + "), pair memo " + c[5705] + ", autonomy pairs left out " + c[5706] + " (household " + c[5707] + ")";
        }

        // one line per caller with a fail or a prediction, most fails first:
        // scope caller | plans known radial lotdest(unknown) routeia pred | fail locked nopath | right rightLocked WRONG | missUnknown missReach | orders
        static string RccTable(int max)
        {
            List<KeyValuePair<string, RccRow>> rows = new List<KeyValuePair<string, RccRow>>();
            foreach (KeyValuePair<string, RccRow> kv in sRccRows) if (kv.Value.Fail > 0 || kv.Value.Pred > 0 || kv.Value.Skipped > 0) rows.Add(kv);
            rows.Sort(delegate (KeyValuePair<string, RccRow> a, KeyValuePair<string, RccRow> b) { int d = b.Value.Fail.CompareTo(a.Value.Fail); return d != 0 ? d : string.CompareOrdinal(a.Key, b.Key); });
            StringBuilder sb = new StringBuilder(RccTotals());
            sb.Append("\nrcc scope caller | plans known radial lotdest(unknown) routeia pred | fail locked nopath | right rightlocked wrong | missunknown missreach | orders | skipped");
            for (int i = 0; i < rows.Count && i < max; i++)
            {
                RccRow w = rows[i].Value;
                sb.Append("\nrcc ").Append(rows[i].Key).Append(" | ").Append(w.Plans).Append(' ').Append(w.Known).Append(' ').Append(w.Radial).Append(' ').Append(w.LotD).Append(' ').Append(w.IaMemo).Append(' ').Append(w.Pred)
                  .Append(" | ").Append(w.Fail).Append(' ').Append(w.Locked).Append(' ').Append(w.NoPath)
                  .Append(" | ").Append(w.Right).Append(' ').Append(w.RightLocked).Append(' ').Append(w.Wrong)
                  .Append(" | ").Append(w.MissUnknown).Append(' ').Append(w.MissReach).Append(" | ").Append(w.Orders).Append(" | ").Append(w.Skipped);
            }
            return sb.ToString();
        }

        // reflect_call Ts3Fixes.Fixes.ReachCensusCheck: result (reachskip result line, logged; totals + caller table) | verdict | reset
        public static object ReachCensusCheck(string what)
        {
            if (what == "reset")
            {
                sRccRows.Clear(); sRccPend.Clear(); sRccFloods.Clear(); sRccIa.Clear();
                int[] c = PatchCounters();
                for (int i = 97910; i <= 97929; i++) c[i] = 0;
                for (int i = 5700; i <= 5709; i++) c[i] = 0;
                return "reachcensus: reset";
            }
            if (what == "force") return RskForce();
            if (what == "verdict") return RskVerdict();
            string res = RskResult();
            if (what == "result") DiagLine(res);
            return res + " | " + RccTotals() + " | reachcensus (switch " + (ShortcutOn("reachcensus") ? "on" : "off") + "): " + RccTable(80);
        }

        // the forced repro's one step (the toilet-room doors are locked by ReachCacheCheck lock): household Sims on the home lot
        // plan EA's route to a toilet behind the locked doors until the key has refused one plan. SIMULATED: a Sim with no live
        // interaction gets EA's own autonomous toilet order as his transition interaction for the length of the plan. Nobody walks.
        static string RskForce()
        {
            Sim me = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
            Lot lot = me != null ? me.LotHome : null;
            if (lot == null || sRcLocked.Count == 0) return "reachskip force: not ready (no selected Sim with a home, or no locked doors)";
            System.Reflection.FieldInfo f = typeof(Sims3.Gameplay.ActorSystems.InteractionQueue).GetField("mCurrentTransitionInteraction",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (f == null) return "reachskip force: not ready (EA's field not found)";
            List<GameObject> toilets = new List<GameObject>();
            Dictionary<int, bool> behind = new Dictionary<int, bool>();
            foreach (IToiletOrUrinal t in lot.GetObjects<IToiletOrUrinal>())
            {
                GameObject g = t as GameObject;
                if (g != null && !g.HasBeenDestroyed && g.RoomId > 0) { toilets.Add(g); behind[g.RoomId] = true; }
            }
            int[] c = PatchCounters();
            int was = c[5700] + c[5704], sims = 0, plans = 0;
            string last = "none";
            foreach (Sim s in me.Household.Sims)
            {
                if (s == null || s.HasBeenDestroyed || s.LotCurrent != lot || s.SimDescription.ToddlerOrBelow || behind.ContainsKey(s.RoomId) || s.InteractionQueue == null) continue;
                InteractionInstance live = s.CurrentInteraction;
                if (live != null && live.GetPriority().Level >= InteractionPriorityLevel.UserDirected) continue;  // a player order is never skipped
                sims++;
                foreach (GameObject g in toilets)
                {
                    object had = f.GetValue(s.InteractionQueue);
                    try
                    {
                        if (live == null)
                        {
                            InteractionInstance order = null;
                            foreach (InteractionObjectPair p in g.Interactions)
                                if (p.InteractionDefinition.GetType().FullName.Contains("+Use")) { order = p.InteractionDefinition.CreateInstance(g, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true); break; }
                            if (order == null) continue;
                            f.SetValue(s.InteractionQueue, order);
                        }
                        Route r = s.CreateRoute();
                        if (r == null) continue;
                        plans++;
                        last = r.PlanToSlot(g, Slot.RoutingSlot_0).mType.ToString();
                    }
                    finally { if (live == null) f.SetValue(s.InteractionQueue, had); }
                    if (c[5700] + c[5704] > was) return "reachskip force: Sims " + sims + ", plans " + plans + ", last result " + last + "; the key refused a plan";
                }
            }
            return "reachskip force: Sims " + sims + ", toilets " + toilets.Count + ", plans " + plans + ", last result " + last + "; not reached: no plan refused; " + RccTotals();
        }

        static string RskSwitch() { return ShortcutOn("reachskip") || ShortcutOn("reachskiphh") ? "on" : "off"; }

        // the result line (queue logRequire reads it from ts3native.log): would = refusals planned anyway with the skip's
        // scope off [5704], fixed = skipped [5700] (household [5701]), errors [97921]
        static string RskResult()
        {
            int[] c = PatchCounters();
            return "reachskip result (switch " + RskSwitch() + "): would 5704=" + c[5704] + ", fixed 5700=" + c[5700] + " (household 5701=" + c[5701]
                + "), errors 97921=" + c[97921] + ", predicted 97912=" + c[97912] + ", right locked 97916=" + c[97916] + ", WRONG 97917=" + c[97917]
                + ", doors 5708=" + c[5708] + ", pairs left out 5706=" + c[5706];
        }

        // the forced repro's read step (counters since 'reset'): BROKEN = refused plans were planned anyway and EA's plan
        // failed locked; FIXED = refused plans were skipped and no refusal was wrong
        static string RskVerdict()
        {
            int[] c = PatchCounters();
            string v = c[5700] > 0 && c[97917] == 0 ? "FIXED" : c[5704] > 0 && c[97916] > 0 ? "BROKEN" : "NOBUG";
            return "reachskip force (switch " + RskSwitch() + "): refused " + c[97912] + ", planned anyway " + c[5704] + ", EA's plan failed locked "
                + c[97916] + ", skipped " + c[5700] + " (household " + c[5701] + "), WRONG " + c[97917] + "; verdict: " + v;
        }
    }
}

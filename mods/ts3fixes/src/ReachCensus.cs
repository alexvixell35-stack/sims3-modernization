using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.SimIFace;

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
    //  target rooms = the route's point / slot destination rooms (ReachCache.cs RcRooms); when those are unknown (radial,
    //  lot or other destinations) the room of the interaction target (an object's RoomId, a target Sim's RoomId) on the
    //  same lot.
    //  predicted = every target room is placed, indoors and not reached.
    // Counted per caller: plans, plans with a key answer, of them from the target room, predicted, fails (all, locked,
    // no path), right (predicted and failed; with DestinationPortalLocked), WRONG (predicted and the plan succeeded: one
    // capped line each), EA locked fails missed (key unknown / key said reachable), player orders among the predicted.
    // Counters [5440] plans / [5441] key answers / [5442] predicted / [5443] fails / [5444] locked fails / [5445] right /
    // [5446] right locked / [5447] WRONG / [5448] WRONG household / [5449] missed locked / [5450] from target room /
    // [5451] errors / [5452] floods / [5453] flood cache hits / [5454] caller rows overflow; 5455-5459 spare.
    // A plan reachcache itself refused (FailFast) is not seen here: run the census with reachcache off.
    // Check: reflect_call Ts3Fixes.Fixes.ReachCensusCheck result | reset.
    public static partial class Fixes
    {
        sealed class RccRow { public int Plans, Known, FromTarget, Pred, Fail, Locked, NoPath, Right, RightLocked, Wrong, MissUnknown, MissReach, Orders; }
        sealed class RccPend { public int Verdict; public bool Hh, Order, FromTarget; public string Caller, Text; }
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
                c[5453]++;
                return f.Reached;
            }
            c[5452]++;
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

        // the target room fallback: the interaction target's room on lot `lot` (an object or a Sim); false = none
        static bool RccTargetRoom(InteractionInstance ia, Lot destLot, out Lot lot, out int room)
        {
            lot = null; room = 0;
            GameObject t = ia != null ? ia.Target as GameObject : null;
            if (t == null || t.HasBeenDestroyed) return false;
            Lot l = t.LotCurrent;
            if (l == null || l.IsWorldLot || (destLot != null && destLot != l)) return false;
            int r = t.RoomId;
            if (r <= 0 || r == ReachCacheCore.kNoRoom) return false;  // outdoors or unplaced: no prediction
            lot = l; room = r;
            return true;
        }

        // before the plan (sim thread; RcBefore calls it when the switch is on)
        static void RccBefore(ScriptCore.Route r, object destRec)
        {
            int[] c = PatchCounters();
            int now0 = System.Environment.TickCount;
            if (!NoStartCore.Within(now0, sRccSumTick, 600000)) { sRccSumTick = now0; if (c[5440] > 0) DiagLine(RccTotals()); }  // a totals line every 10 min
            try
            {
                IScriptProxy fp = r.Follower;
                Sim sim = fp != null ? fp.Target as Sim : null;
                if (sim == null || sim.HasBeenDestroyed) return;
                InteractionInstance ia = sim.CurrentInteraction;
                RccPend p = new RccPend();
                p.Hh = IsPlayerSim(sim);
                p.Order = ia != null && ia.GetPriority().Level >= InteractionPriorityLevel.UserDirected;
                p.Caller = RflIa(ia);
                p.Verdict = ReachCacheCore.kUnknown;
                Lot lot; int n; int[] rooms = new int[kRcMaxDests * 8];
                bool known = RcRooms(destRec as RcDests, out lot, rooms, out n);
                if (!known)
                {
                    int tr;
                    if (RccTargetRoom(ia, null, out lot, out tr)) { rooms[0] = tr; n = 1; known = true; p.FromTarget = true; }
                }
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
                        int iaHash = ia != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(ia) : 0;
                        p.Verdict = ReachCacheCore.Verdict(RccReached(sim, lot, start, iaHash, c), rooms, n, true);
                        if (p.Verdict == ReachCacheCore.kRefuse)
                            p.Text = sim.FullName + (p.Hh ? " household" : " npc") + ", " + p.Caller + ", rooms " + n + " (first " + rooms[0]
                                + (p.FromTarget ? ", target room" : ", dest rooms") + ") from room " + start + (cur == lot ? "" : " (outside)") + ", lot 0x" + lot.LotId.ToString("X");
                    }
                }
                if (sRccPend.Count >= 64) sRccPend.Clear();
                sRccPend[r.Handle] = p;
            }
            catch (Exception e) { c[5451]++; if (sRccCap.Take(System.Environment.TickCount)) DiagLine("reachcensus: error " + e.GetType().Name + ": " + e.Message); }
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
                string key = (p.Hh ? "hh " : "npc ") + p.Caller;
                RccRow row;
                if (!sRccRows.TryGetValue(key, out row))
                {
                    if (sRccRows.Count >= kRccMaxRows) { c[5454]++; key = p.Hh ? "hh (other)" : "npc (other)"; }
                    if (!sRccRows.TryGetValue(key, out row)) { row = new RccRow(); sRccRows[key] = row; }
                }
                bool ok = res.mType == RoutePlanResultType.Succeeded;
                bool locked = res.mType == RoutePlanResultType.FailedBecauseDestinationPortalLocked;
                bool pred = p.Verdict == ReachCacheCore.kRefuse;
                row.Plans++; c[5440]++;
                if (p.Verdict != ReachCacheCore.kUnknown) { row.Known++; c[5441]++; if (p.FromTarget) { row.FromTarget++; c[5450]++; } }
                if (pred) { row.Pred++; c[5442]++; if (p.Order) row.Orders++; }
                if (!ok) { row.Fail++; c[5443]++; }
                if (locked) { row.Locked++; c[5444]++; }
                if (res.mType == RoutePlanResultType.FailedBecauseNoPathToDestination) row.NoPath++;
                if (pred && !ok) { row.Right++; c[5445]++; if (locked) { row.RightLocked++; c[5446]++; } }
                if (pred && ok)
                {
                    row.Wrong++; c[5447]++;
                    if (p.Hh) c[5448]++;
                    if (sRccCap.Take(System.Environment.TickCount)) DiagLine("reachcensus: WRONG (plan succeeded) " + p.Text);
                }
                if (locked && !pred)
                {
                    c[5449]++;
                    if (p.Verdict == ReachCacheCore.kUnknown) row.MissUnknown++; else row.MissReach++;
                }
            }
            catch (Exception e) { c[5451]++; if (sRccCap.Take(System.Environment.TickCount)) DiagLine("reachcensus: error after " + e.GetType().Name); }
        }

        static string RccTotals()
        {
            int[] c = PatchCounters();
            return "reachcensus: plans " + c[5440] + ", key answers " + c[5441] + " (target room " + c[5450] + "), predicted " + c[5442]
                + ", fails " + c[5443] + " (locked " + c[5444] + "), right " + c[5445] + " (locked " + c[5446] + "), WRONG " + c[5447]
                + " (household " + c[5448] + "), missed locked " + c[5449] + ", floods " + c[5452] + " (hits " + c[5453] + "), errors " + c[5451]
                + ", rows " + sRccRows.Count + " (overflow " + c[5454] + ")";
        }

        // one line per caller with a fail or a prediction, most fails first:
        // scope caller | plans known target pred | fail locked nopath | right rightLocked WRONG | missUnknown missReach | orders
        static string RccTable(int max)
        {
            List<KeyValuePair<string, RccRow>> rows = new List<KeyValuePair<string, RccRow>>();
            foreach (KeyValuePair<string, RccRow> kv in sRccRows) if (kv.Value.Fail > 0 || kv.Value.Pred > 0) rows.Add(kv);
            rows.Sort(delegate (KeyValuePair<string, RccRow> a, KeyValuePair<string, RccRow> b) { int d = b.Value.Fail.CompareTo(a.Value.Fail); return d != 0 ? d : string.CompareOrdinal(a.Key, b.Key); });
            StringBuilder sb = new StringBuilder(RccTotals());
            sb.Append("\nrcc scope caller | plans known target pred | fail locked nopath | right rightlocked wrong | missunknown missreach | orders");
            for (int i = 0; i < rows.Count && i < max; i++)
            {
                RccRow w = rows[i].Value;
                sb.Append("\nrcc ").Append(rows[i].Key).Append(" | ").Append(w.Plans).Append(' ').Append(w.Known).Append(' ').Append(w.FromTarget).Append(' ').Append(w.Pred)
                  .Append(" | ").Append(w.Fail).Append(' ').Append(w.Locked).Append(' ').Append(w.NoPath)
                  .Append(" | ").Append(w.Right).Append(' ').Append(w.RightLocked).Append(' ').Append(w.Wrong)
                  .Append(" | ").Append(w.MissUnknown).Append(' ').Append(w.MissReach).Append(" | ").Append(w.Orders);
            }
            return sb.ToString();
        }

        // reflect_call Ts3Fixes.Fixes.ReachCensusCheck: result (totals + caller table) | reset
        public static object ReachCensusCheck(string what)
        {
            if (what == "reset")
            {
                sRccRows.Clear(); sRccPend.Clear(); sRccFloods.Clear();
                int[] c = PatchCounters();
                for (int i = 5440; i <= 5454; i++) c[i] = 0;
                return "reachcensus: reset";
            }
            return "reachcensus (switch " + (ShortcutOn("reachcensus") ? "on" : "off") + "): " + RccTable(80);
        }
    }
}

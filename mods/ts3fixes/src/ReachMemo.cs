using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Shared reach memo (docs/721; rules in ReachMemoCore.cs, self-check tools/selftest/reachmemo). EA scans that plan a
    // sync route to every target on a lot again and again, with no memory of the targets they could not reach, keep one
    // entry per (site, target, router, side) here: the failure EA's own plan gave, the sim-minute it was stored, the
    // target's position and a stamp. An entry is used only while it is fresh (ReachMemoCore.Fresh): within the site's
    // sim-minutes, the target in place, and the stamp unchanged. The stamp is the lot's portal-cache version
    // (Lot.GetObjectCacheVersion<IPortalConnectionObject>: EA's ObjectCache.Refresh / RefreshUsers bump it on
    // LotManager.ExitBuildBuyMode, a portal object placed or moved, Lot.RefreshObjectCacheUsers on a door lock or room
    // restriction change) plus the site's own part, so any build or buy change on the lot clears the lot's answers.
    // A hit hands back a route whose plan result is the remembered failure: the caller takes EA's failure branch.
    // No teleport, no route change. Sites:
    //   windowreachmemo / windowreachmemohh: Windows.PlanRouteToExtinguish (WindowReachMemo.cs, docs/714).
    //   reachmemofire / reachmemofirehh: Fire.PlanRouteToExtinguish (below).
    //   reachmemodish / reachmemodishhh: Sink / SinkCounter.CanRouteToSink, Dishwasher.CanRouteToDishwasher (ReachMemoDish.cs).
    //   reachmemopuddle / reachmemopuddlehh: Sim.AutonomousSplashInPuddle (ReachMemoPuddle.cs).
    //
    // reachmemofire / reachmemofirehh (tunings kReachMemoFire, kReachMemoFireHh, kReachMemoMinutes 30; default off).
    // [verified, decompiled] ExtinguishBase.RemoveFire (the extinguish interactions of household Sims and firefighters)
    // walks every IExtinguishable on the lot closest first and plans Fire.PlanRouteToExtinguish (two sync plans: a 0.5-2.5 m
    // ring in the fire's room, then 0-2.5 m) until one succeeds; a fire whose plan fails gets StartExtinguishAlarm, which
    // is empty for Fire (Windows starts its 15-minute self-extinguish alarm). So every pass of the extinguish loop, and
    // every new extinguish run the situation or autonomy pushes, plans every unreachable fire nearer than the first
    // reachable one again; when none is reachable the Sim stops and the next push plans them all again. reachuse
    // (ReachUse.cs) adds a third plan to each failed fire. Windows in the same walk are windowreachmemo's.
    // Fix: the fire's answer is kept per (fire, router, router's level and start room group: RmGroup) when its final result is no
    // destination, all points obstructed, no path or a locked portal. A place answer (no destination, all points
    // obstructed: the 0.5-2.5 m ring inside the fire's own room) is dropped when a fire of that room starts or ends (a fire
    // is an obstacle for its neighbour's ring); a path answer (no path, locked portal) when any fire of the lot starts or
    // ends (a fire elsewhere may stand in a corridor; Fire scripts set no footprint, so this stays conservative). Both
    // are dropped on the lot's portal-cache version (build / buy, locks, room restrictions), when the fire moves or is gone
    // (a new fire is a new id), and after kReachMemoMinutes. s2605: a lot-wide fire set dropped the answers on every fire
    // that burned out (9 stale entries in two phases).
    // reachmemofire: NPCs (firefighters, townies); reachmemofirehh: household and selected Sims. Installed (after
    // reachuse's hook, so a hit skips its plan too) when reachmemofire is on at load; reachmemofirehh needs it.
    // Counters: [8230] fire plans skipped NPC, [8231] household, [8232] would skip (switch off), [8233] answers
    // remembered, [8234] errors, [8235] EA calls, [8236] EA ms, [8237] entries dropped as stale (moved / stamp / age),
    // [8238] remembered failure stood aside for fireclip's way (docs/12801), [8239] way thrown away (test arm "old" only).
    public static partial class Fixes
    {
        const int kRm = 8230;

        sealed class RmEntry { public float Min; public Vector3 Pos; public long Stamp, StampPath; public RoutePlanResultType Type; }
        static readonly Dictionary<string, RmEntry> sRm = new Dictionary<string, RmEntry>();

        // The lot's stamp: portal-cache version (high half) and the site's own part (low half).
        static long RmStamp(Lot lot, int own)
        {
            if (lot == null) return long.MinValue;
            return ((long)lot.GetObjectCacheVersion<IPortalConnectionObject>() << 32) | (uint)own;
        }

        // The router's start key (ReachMemoCore.StartGroup) on its own lot: the smallest room of its room's portal-linked group,
        // cached per lot and portal-cache version (a door placed, moved, locked or unlocked moves it); the room alone off a lot
        // or while any door of the lot is locked. Shared by the fire, dish and puddle keys.
        static readonly Dictionary<long, int> sRmGroups = new Dictionary<long, int>();
        static ulong sRmGroupLot;
        static int sRmGroupVersion = int.MinValue;
        static bool sRmGroupLocked;

        static int RmGroup(Sim actor)
        {
            int room = actor.RoomId, level = actor.Level;
            Lot lot = actor.LotCurrent;
            if (lot == null || lot.IsWorldLot) return room;
            int version = lot.GetObjectCacheVersion<IPortalConnectionObject>();
            if (lot.LotId != sRmGroupLot || version != sRmGroupVersion)
            {
                sRmGroups.Clear();
                sRmGroupLot = lot.LotId; sRmGroupVersion = version;
                sRmGroupLocked = false;
                foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
                    if (d != null && d.LockType != CommonDoor.tLock.Anybody) { sRmGroupLocked = true; break; }
            }
            long k = ((long)level << 32) | (uint)room;
            int g;
            if (!sRmGroupLocked && sRmGroups.TryGetValue(k, out g)) return g;
            ulong lotId = lot.LotId;
            g = ReachMemoCore.StartGroup(room, true, sRmGroupLocked, delegate(int r) { return World.GetConnectedRooms(lotId, r, level); });
            if (!sRmGroupLocked && sRmGroups.Count < 256) sRmGroups[k] = g;
            return g;
        }

        // A fresh entry for key: its failure in type. A stale one is dropped. stamp: what a place answer (no destination, all
        // points obstructed) depends on; stampPath: what a path answer (no path, locked portal) depends on (ReachMemoCore.PathType).
        static bool RmLookup(string key, IGameObject target, long stamp, long stampPath, float ttlMinutes, out RoutePlanResultType type)
        {
            return RmLookup(key, target.Position, stamp, stampPath, ttlMinutes, out type);
        }

        // The same for a target that is a point (reachmemopuddle: a rain puddle): pos is where it is now.
        static bool RmLookup(string key, Vector3 pos, long stamp, long stampPath, float ttlMinutes, out RoutePlanResultType type)
        {
            type = RoutePlanResultType.Unknown;
            RmEntry e;
            if (!sRm.TryGetValue(key, out e)) return false;
            if (ReachMemoCore.Fresh(SimClock.ElapsedTime(TimeUnit.Minutes), e.Min, ttlMinutes, (e.Pos - pos).LengthSqr() < 0.01f,
                ReachMemoCore.PathType((int)e.Type) ? e.StampPath == stampPath : e.Stamp == stamp))
            {
                type = e.Type;
                return true;
            }
            sRm.Remove(key);
            PatchCounters()[kRm + 7]++;
            return false;
        }

        // Keep route's answer when its result is in the site's mask. True when stored.
        static bool RmStore(string key, IGameObject target, long stamp, long stampPath, Route route, int mask)
        {
            if (key == null || route == null) return false;
            RoutePlanResultType t = route.PlanResult.mType;
            if (!ReachMemoCore.Remember((int)t, mask)) return false;
            RmPut(key, target, stamp, stampPath, t);
            return true;
        }

        static void RmPut(string key, IGameObject target, long stamp, long stampPath, RoutePlanResultType t)
        {
            RmPut(key, target.Position, stamp, stampPath, t);
        }

        static void RmPut(string key, Vector3 pos, long stamp, long stampPath, RoutePlanResultType t)
        {
            if (sRm.Count >= ReachMemoCore.kMaxEntries) sRm.Clear();
            sRm[key] = new RmEntry { Min = SimClock.ElapsedTime(TimeUnit.Minutes), Pos = pos, Stamp = stamp, StampPath = stampPath, Type = t };
        }

        // EA's failure answer without planning: a fresh route of the router with the remembered result.
        static Route RmFailed(Sim actor, RoutePlanResultType type)
        {
            Route r = actor.CreateRoute();
            RoutePlanResult pr = r.PlanResult;
            pr.mType = type;
            r.PlanResult = pr;
            return r;
        }

        static string RmId(IGameObject o) { return o.ObjectId.Value.ToString("X"); }

        static void RmClear() { sRm.Clear(); }

        // ---- reachmemofire / reachmemofirehh ----
        static string sRmMissing = "";

        static void ApplyReachMemo()
        {
            if (!Instantiator.kReachMemoFire) return;  // reachmemofirehh needs reachmemofire
            sRmMissing = NotPatchable(typeof(Fire), "PlanRouteToExtinguish", new Type[] { typeof(Sim) }) ?? "";
            if (sRmMissing.Length > 0) { AppliedLog().Add("reachmemofire: not patchable: " + sRmMissing); return; }
            TunedLog("kReachMemoFire", Patch(typeof(Fire), "PlanRouteToExtinguish", new Type[] { typeof(Sim) }, typeof(RmFireHook), "PlanHook", "PlanOrig"),
                "Fire.PlanRouteToExtinguish");
        }

        // The fire site's stamp parts: the fires of one room (room >= 0: its id on the fire's level) or of the whole lot (room -1).
        static int RmFireSet(Lot lot, int room, int level)
        {
            List<ulong> ids = new List<ulong>();
            foreach (Fire f in lot.GetObjects<Fire>())
                if (f != null && !f.HasBeenDestroyed && (room < 0 || (f.RoomId == room && f.Level == level))) ids.Add(f.ObjectId.Value);
            return ReachMemoCore.FireSet(ids.ToArray());
        }

        // fireclip (FireClip.cs, docs/12801). When every plan of a put-out failed, it picks a way to one fire and lets EA's RemoveFire
        // ask for that fire's plan again; RuFireHook, behind this hook, hands the way over. The remembered failure must not answer
        // that question. And fireclip starts only when it saw a plan fail, so a remembered failure is reported to it as well.
        const int kRmHandover = 8238, kRmThrown = 8239;
        static bool sRmPlanOld;  // test only (FireMemoPlanCheck old): the answers as before docs/12801

        static bool RmArmedFor(Fire fire, Sim actor)
        {
            if (sFcpArmed.Count == 0 || actor == null) return false;
            KeyValuePair<Fire, Route> a;
            return sFcpArmed.TryGetValue(actor.ObjectId.Value, out a) && a.Key == fire;
        }

        static bool RmFireClipArmed(Fire fire, Sim actor) { return !sRmPlanOld && RmArmedFor(fire, actor); }

        static void RmTellFireClip(Fire fire, Sim actor, Route failed)
        {
            if (!sRmPlanOld) { FcpPlanSeen(actor, failed); return; }
            if (RmArmedFor(fire, actor)) PatchCounters()[kRmThrown]++;
        }

        public class RmFireHook : Fire
        {
            public Route PlanHook(Sim actor)
            {
                string key = null;
                long stamp = 0, stampPath = 0;
                try
                {
                    Lot lot = LotCurrent;
                    if (actor != null && lot != null)
                    {
                        stamp = RmStamp(lot, RmFireSet(lot, RoomId, Level));     // place answers: the fire's own room
                        stampPath = RmStamp(lot, RmFireSet(lot, -1, 0));         // path answers: every fire of the lot
                        key = "f/" + RmId(this) + "/" + RmId(actor) + "/" + RmGroup(actor) + "/" + actor.Level;
                        RoutePlanResultType t;
                        bool hit = RmLookup(key, this, stamp, stampPath, Instantiator.kReachMemoMinutes, out t);
                        bool player = false;  // docs/1024: a memo applies to every Sim
                        bool armed = RmFireClipArmed(this, actor);  // docs/12801: fireclip chose a way to this fire, the plan below hands it over
                        int v = ReachMemoCore.Decide(hit, false, player, ShortcutOn("reachmemofire"), ShortcutOn("reachmemofirehh"));
                        if (v == ReachMemoCore.kSkip && armed) PatchCounters()[kRmHandover]++;
                        else if (v == ReachMemoCore.kSkip)
                        {
                            PatchCounters()[player ? kRm + 1 : kRm]++;
                            Route failed = RmFailed(actor, t);
                            RmTellFireClip(this, actor, failed);
                            return failed;
                        }
                        if (v == ReachMemoCore.kWould) PatchCounters()[kRm + 2]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRm + 4]++; key = null; }
                int t0 = System.Environment.TickCount;
                Route route = PlanOrig(actor);
                try
                {
                    int[] pc = PatchCounters();
                    pc[kRm + 5]++;
                    if (actor != null && !IsPlayerSim(actor)) sRmNpcCalls++;  // ReachMemoCheck state: the NPC's own share of the EA calls
                    pc[kRm + 6] += unchecked(System.Environment.TickCount - t0);
                    if (RmStore(key, this, stamp, stampPath, route, ReachMemoCore.kMaskFire)) pc[kRm + 3]++;
                }
                catch (Exception) { PatchCounters()[kRm + 4]++; }
                return route;
            }

            // The body of v0.3.7, never called: a Sim a save holds asleep in the old hook goes on in it (docs/1021, SsRemap).
            public Route PlanHook_v037(Sim actor)
            {
                string key = null;
                long stamp = 0, stampPath = 0;
                try
                {
                    Lot lot = LotCurrent;
                    if (actor != null && lot != null)
                    {
                        stamp = RmStamp(lot, RmFireSet(lot, RoomId, Level));     // place answers: the fire's own room
                        stampPath = RmStamp(lot, RmFireSet(lot, -1, 0));         // path answers: every fire of the lot
                        key = "f/" + RmId(this) + "/" + RmId(actor) + "/" + RmGroup(actor) + "/" + actor.Level;
                        RoutePlanResultType t;
                        bool hit = RmLookup(key, this, stamp, stampPath, Instantiator.kReachMemoMinutes, out t);
                        bool player = false;  // docs/1024: a memo applies to every Sim
                        int v = ReachMemoCore.Decide(hit, false, player, ShortcutOn("reachmemofire"), ShortcutOn("reachmemofirehh"));
                        if (v == ReachMemoCore.kSkip) { PatchCounters()[player ? kRm + 1 : kRm]++; return RmFailed(actor, t); }
                        if (v == ReachMemoCore.kWould) PatchCounters()[kRm + 2]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRm + 4]++; key = null; }
                int t0 = System.Environment.TickCount;
                Route route = PlanOrig(actor);
                try
                {
                    int[] pc = PatchCounters();
                    pc[kRm + 5]++;
                    if (actor != null && !IsPlayerSim(actor)) sRmNpcCalls++;  // ReachMemoCheck state: the NPC's own share of the EA calls
                    pc[kRm + 6] += unchecked(System.Environment.TickCount - t0);
                    if (RmStore(key, this, stamp, stampPath, route, ReachMemoCore.kMaskFire)) pc[kRm + 3]++;
                }
                catch (Exception) { PatchCounters()[kRm + 4]++; }
                return route;
            }

            public Route PlanOrig(Sim actor) { return null; }  // receives Fire.PlanRouteToExtinguish(Sim)'s body (reachuse's hook when it is in)
        }

        // ---- ReachMemoCheck (test only, docs/721 §5): extinguish runs of the selected Sim on its lot's fires ----
        //   clear    empty the memo, take a counter snapshot (state reports counts since it)
        //   gate     the case: fires on the Sim's lot, how many stand in an inside room, and one EA-equal probe plan from the
        //            Sim to the first inside fire (Route.PlanToPoint): "CASE" only when every inside fire's room is closed to
        //            the Sim (the probe fails) and at least one fire burns there; else "NO CASE"
        //   gatex    the same, but NO CASE throws (the repro's hard setup gate)
        //   home     every household Sim stood on an outdoor spot of the home lot (repro placement; s2601-s2603 had them off it)
        //   away     every household Sim stood on the nearest other lot 40 m or more off (NPC phases: only the NPC plans)
        //   outfire  one reachable fire outdoors 2.5 m from the Sim (FireManager.AddFire, the game's spawner)
        //   push     Fire.Extinguish (EA's interaction, Fire priority, not autonomous) on the Sim: an outdoor fire first, else
        //            the first fire; ExtinguishBase.RemoveFire then walks every fire of the lot as EA does
        //   npcx     (the NPC switch's form) a Sim the player does not control stood on an outdoor spot of the home lot:
        //            one already in the world, else a townie made there; "CASE" when its probe plan into the room fails,
        //            else (or no such Sim) it throws like gatex
        //   pushnpc  push, on that Sim (its queue cleared, stood back on the lot first when a fire reaction took it off)
        //   state    switches, fires (inside / outside), counters since clear
        static int[] sRmSnap;
        static int sRmNpcCalls, sRmNpcSnap;  // EA fire plans of Sims the player does not control (s2665: household Sims 50 m off still planned)
        static Sim sRmNpc;

        static bool RmNpcOk(Sim s)
        {
            SimDescription d = s != null && !s.HasBeenDestroyed ? s.SimDescription : null;
            return d != null && d.IsHuman && d.TeenOrAbove && !d.IsGhost && !d.IsServicePerson && d.AssignedRole == null && !IsPlayerSim(s);
        }

        static Vector3 RmLotSpot(Lot lot)
        {
            Vector3 p = Vector3.Invalid;
            for (int i = 0; i < 20 && (p == Vector3.Invalid || LotManager.GetLotAtPoint(p) != lot); i++) p = lot.GetRandomPosition(false, true);
            return p != Vector3.Invalid && LotManager.GetLotAtPoint(p) == lot ? p : Vector3.Invalid;
        }

        // the NPC on an outdoor spot of the home lot: the last one while it is fit, else one in the world, else a townie made there
        static Sim RmNpcPlace(Lot lot, Household mine)
        {
            Vector3 p = RmLotSpot(lot);
            if (p == Vector3.Invalid) return null;
            Sim npc = RmNpcOk(sRmNpc) && sRmNpc.InWorld ? sRmNpc : null;
            if (npc == null)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s.InWorld && s.Household != mine && RmNpcOk(s)) { npc = s; break; }
            if (npc == null)
                foreach (Household h in new List<Household>(Household.sHouseholdList))
                {
                    if (h == null || h == mine || h.IsServiceNpcHousehold || h.IsTouristHousehold || h.IsPreviousTravelerHousehold || h.IsAlienHousehold) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                        if (d != null && d.CreatedSim == null && d.IsHuman && d.TeenOrAbove && !d.IsGhost && !d.IsServicePerson && d.AssignedRole == null)
                        {
                            Sim s = d.Instantiate(p);
                            if (RmNpcOk(s)) { npc = s; break; }
                        }
                    if (npc != null) break;
                }
            if (npc == null) return null;
            npc.InteractionQueue.CancelAllInteractions();
            npc.SetPosition(p);
            sRmNpc = npc;
            return npc;
        }

        static string RmSince()
        {
            int[] c = PatchCounters();
            if (sRmSnap == null) sRmSnap = new int[20];
            int[] d = new int[8];
            for (int i = 0; i < 8; i++) d[i] = c[kRm + i] - sRmSnap[i];
            return "EA calls " + d[5] + " (" + d[6] + " ms; NPC " + (sRmNpcCalls - sRmNpcSnap) + "), skipped npc " + d[0] + " hh " + d[1] + ", would " + d[2] + ", remembered " + d[3]
                + ", stale " + d[7] + ", errors " + d[4];
        }

        public static object ReachMemoCheck(string what)
        {
            try
            {
                Sim sim = PlumbBob.SelectedActor;
                Lot lot = sim != null ? sim.LotHome : null;  // the household's home lot, where start_room_fire lit the room (s2601: the Sims stood on another lot)
                if (what == "clear")
                {
                    RmClear();
                    int[] c = PatchCounters();
                    sRmSnap = new int[20];
                    sRmNpcSnap = sRmNpcCalls;
                    for (int i = 0; i < 20; i++) sRmSnap[i] = c[kRm + i];
                    return "reachmemo clear: done";
                }
                if (sim == null || lot == null || lot.IsWorldLot) return RmGateOut(what, "reachmemo " + what + ": NO CASE (no selected Sim with a home lot)");
                if (what == "home")
                {
                    // repro placement: every household Sim stood on an outdoor spot of the home lot (s2603: start_room_fire's
                    // outside:true puts them 1.5 m in front of the mailbox, off the lot, so the gate saw no Sim on the lot)
                    int moved = 0;
                    foreach (Sim s in new List<Sim>(sim.Household.Sims))
                    {
                        if (s == null || s.HasBeenDestroyed) continue;
                        Vector3 p = RmLotSpot(lot);
                        if (p == Vector3.Invalid) continue;
                        s.InteractionQueue.CancelAllInteractions();
                        s.SetPosition(p);
                        moved++;
                    }
                    return "reachmemo home: moved " + moved;
                }
                if (what == "away")
                {
                    // NPC phases: every household Sim stood on the nearest other lot at least 40 m off, so only the NPC
                    // plans the fires (s2645 / s2647: household Sims' fire reactions planned too and swamped the NPC counts)
                    Lot far = null;
                    float best = float.MaxValue;
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (l == null || l == lot || l.IsWorldLot) continue;
                        float d2 = (l.Position - lot.Position).LengthSqr();
                        if (d2 >= 1600f && d2 < best) { best = d2; far = l; }
                    }
                    if (far == null) return "reachmemo away: none (no other lot 40 m off)";
                    int moved = 0;
                    foreach (Sim s in new List<Sim>(sim.Household.Sims))
                    {
                        if (s == null || s.HasBeenDestroyed) continue;
                        Vector3 p = RmLotSpot(far);
                        if (p == Vector3.Invalid) continue;
                        s.InteractionQueue.CancelAllInteractions();
                        s.SetPosition(p);
                        moved++;
                    }
                    return "reachmemo away: moved " + moved + " to lot " + far.LotId.ToString("X") + " (" + (int)Math.Sqrt(best) + " m)";
                }
                // every Fire of the world on this lot (s2602: Lot.GetObjects<Fire> gave 0 while the lot's FireManager held the
                // room's fires); the lot's own list and FireManager count go in the gate line
                Fire[] fires = Sims3.Gameplay.Queries.GetObjects<Fire>();
                List<Fire> inside = new List<Fire>(), outside = new List<Fire>();
                foreach (Fire f in fires)
                    if (f != null && !f.HasBeenDestroyed && (f.LotCurrent == lot || LotManager.GetLotAtPoint(f.Position) == lot))
                        (LotManager.RoomIdIsOutside(f.RoomId) ? outside : inside).Add(f);
                string src = " [lot " + lot.LotId.ToString("X") + " own list " + lot.GetObjects<Fire>().Length + ", FireManager " + (lot.FireManager != null ? lot.FireManager.FireCount : -1)
                    + ", world " + fires.Length + "]";
                if (what == "gate" || what == "gatex")
                {
                    if (inside.Count == 0) return RmGateOut(what, "reachmemo gate: NO CASE (no fire in an inside room; fires " + (inside.Count + outside.Count) + ")" + src);
                    // the Sim may have stepped off the lot (a fire reaction): its plans into the closed room fail all the same
                    if (sim.LotCurrent == lot && !LotManager.RoomIdIsOutside(sim.RoomId)) return RmGateOut(what, "reachmemo gate: NO CASE (the Sim stands inside, room " + sim.RoomId + ")");
                    Route r = sim.CreateRoute();
                    RoutePlanResult pr = r.PlanToPoint(inside[0].Position);
                    bool closed = !pr.Succeeded();
                    return RmGateOut(closed ? "gate" : what, "reachmemo gate: " + (closed ? "CASE" : "NO CASE") + " fires inside " + inside.Count + " (room " + inside[0].RoomId + "), outside "
                        + outside.Count + ", probe " + pr.mType + (sim.LotCurrent == lot ? "" : ", Sim off the lot") + src);
                }
                if (what == "npcx")
                {
                    if (inside.Count == 0) return RmGateOut("gatex", "reachmemo npc: NO CASE (no fire in an inside room)" + src);
                    Sim npc = RmNpcPlace(lot, sim.Household);
                    if (npc == null) return RmGateOut("gatex", "reachmemo npc: NO CASE (no NPC to place on the home lot)");
                    RoutePlanResult pr = npc.CreateRoute().PlanToPoint(inside[0].Position);
                    if (pr.Succeeded() || IsPlayerSim(npc)) return RmGateOut("gatex", "reachmemo npc: NO CASE (" + npc.FullName + " probe " + pr.mType + ")");
                    return "reachmemo npc: CASE " + npc.FullName + " " + RmId(npc) + " room " + npc.RoomId + ", fires inside " + inside.Count + ", probe " + pr.mType;
                }
                if (what == "outfire")
                {
                    // the first of four spots 2.5 m round the Sim that is on the home lot and outdoors (s2601: east of the Sim
                    // could be another lot)
                    float[] dx = { 2.5f, -2.5f, 0f, 0f }, dz = { 0f, 0f, 2.5f, -2.5f };
                    Vector3 p = Vector3.Invalid;
                    for (int i = 0; i < 4; i++)
                    {
                        Vector3 q = sim.Position + new Vector3(dx[i], 0f, dz[i]);
                        q.y = World.GetTerrainHeight(q.x, q.z);
                        if (LotManager.GetLotAtPoint(q) == lot && LotManager.RoomIdIsOutside(World.GetRoomId(q))) { p = q; break; }
                    }
                    if (p == Vector3.Invalid) return "reachmemo outfire: none (no outdoor spot of the home lot 2.5 m round the Sim)";
                    Fire f = Sims3.Gameplay.Controllers.FireManager.AddFire(p, true);
                    return "reachmemo outfire: " + (f != null ? "lit " + RmId(f) + " room " + f.RoomId : "none (the game refused the tile)");
                }
                if (what == "push" || what == "pushnpc")
                {
                    Sim who = sim;
                    string back = "";
                    if (what == "pushnpc")
                    {
                        who = RmNpcOk(sRmNpc) && sRmNpc.InWorld ? sRmNpc : null;
                        if (who == null) return "reachmemo pushnpc: no NPC";
                        who.InteractionQueue.CancelAllInteractions();  // the order runs now, not behind a fire reaction (s2645: it fled between pushes)
                        if (who.LotCurrent != lot) { Vector3 p = RmLotSpot(lot); if (p != Vector3.Invalid) { who.SetPosition(p); back = ", stood back on the lot"; } }
                    }
                    Fire t = outside.Count > 0 ? outside[0] : (inside.Count > 0 ? inside[0] : null);
                    if (t == null) return "reachmemo " + what + ": no fire";
                    InteractionInstance ia = Fire.Extinguish.Singleton.CreateInstance(t, who, new InteractionPriority(InteractionPriorityLevel.Fire, 5f), false, true);
                    who.InteractionQueue.Add(ia);
                    return "reachmemo " + what + ": Extinguish on " + RmId(t) + (outside.Contains(t) ? " (outdoor)" : " (inside)") + (who != sim ? " by " + who.FullName : "") + back;
                }
                return "reachmemo state: switch hh " + (ShortcutOn("reachmemofirehh") ? "on" : "off") + ", fires inside " + inside.Count + " outside "
                    + outside.Count + "; " + RmSince() + "; switch npc " + (ShortcutOn("reachmemofire") ? "on" : "off");
            }
            catch (RmGateException) { throw; }
            catch (Exception e) { return "reachmemo " + what + ": error " + e.GetType().Name + " " + e.Message; }
        }

        // gatex: the setup gate's form; NO CASE throws, so the repro step fails and the job ends FAIL before (or at) the phase
        sealed class RmGateException : Exception { public RmGateException(string m) : base(m) { } }
        static string RmGateOut(string what, string line)
        {
            if (what == "gatex") throw new RmGateException(line);
            return line;
        }
    }
}

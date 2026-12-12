using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // nearportalclip / nearportalcliphh (docs/2012, 2026-12-12, default off, built from code, NOT RUN). A player's rule
    // (12-12, "probably our biggest issue atm"): Sims close to a door or a stair end pass or clip past each other and minor
    // obstacles at once, not only once inside the portal; clipping elsewhere keeps its grace. No new hook: this widens the
    // near-portal answers of fixes that already sit where the waits begin, and runs only when the switch was on at load
    // (one static test otherwise).
    //   1. Walking (SpsSteerHook.ObstHook, the obstacle stand-and-wait's PerformHook and CycleHook): after stairstop,
    //      petrelax and simpass had their turn, a walker within the zone (ShlNearPortal: kClipPortalNear = 1.5 m of a door,
    //      gate, stair, ladder or elevator lane, on the stairs included, the walker or one in its way) whose way only Sims
    //      and minor objects block, none at the route's end, starts the game's ignore-obstacles timer for
    //      kNearPortalClipMinutes and walks on (simpass needs Sims only and is off in the combo arms; stairstop covers the
    //      stair approach only, NPCs only without stairstophh).
    //   2. Planning (laneplanclip's rule in the DoRoute hook): a plan that failed "destination portal locked" with no lock
    //      and no privacy also reads the Sims standing on stair lane ends (laneplanclip reads doors only), and the rule runs
    //      with nearportalclip on even when laneplanclip is off.
    //   3. Doors held from the other end (sharelanes' lane search): household Sims share door and gate lanes with
    //      nearportalcliphh (sharelaneshh off in the all arm: 47 household door lane waits, 107 sim-min in the combo1211m
    //      soaks). Stairs, spiral stairs and ladders keep their own switches: the stair queue is not touched.
    //   4. A door lane holder that the pushes do not move (standwaitlaneclip): the clip through the door comes at the 1st
    //      held cycle instead of the 3rd.
    // Never: a player-set lock or privacy (portal answers are not changed; laneplanclip's lock and privacy reads stay), a
    // walk that ends on a Sim (a Sim or object at the route's end keeps EA's wait), cribs, a teleport on a walk, a new goal
    // for a player's order (only the way is walked as planned). Toddler walkers stay EA's. Household and selected walkers,
    // and household Sims walked through, need nearportalcliphh. Counters 9770-9789. Check: NearPortalClipCheck.
    public static partial class Fixes
    {
        const int kNpzCases = 9770, kNpzPassEvent = 9771, kNpzPassBegin = 9772, kNpzPassCycle = 9773, kNpzWould = 9774, kNpzExempt = 9775,
            kNpzKeptFar = 9776, kNpzKeptObject = 9777, kNpzKeptDest = 9778, kNpzKeptScope = 9779, kNpzMinor = 9780, kNpzHousehold = 9781,
            kNpzLaneClipEarly = 9782, kNpzDoorShareHh = 9783, kNpzStairHolders = 9784, kNpzErrors = 9785, kNpzKeptWalker = 9786,
            kNpzWaitTenths = 9787;  // 9788-9789 spare
        const int kNpzAtEvent = 0, kNpzAtBegin = 1, kNpzAtCycle = 2;

        static bool sNpzOn;  // read once at load (ApplyNearPortalClip)
        static readonly LineCapCore sNpzCap = new LineCapCore(20, 60000, 300);
        static readonly List<Sim> sNpzSeen = new List<Sim>(4);
        static string sNpzLast = "", sNpzLastError = "";

        static void ApplyNearPortalClip()
        {
            sNpzOn = ShortcutOn("nearportalclip");
            if (sNpzOn) AppliedLog().Add("nearportalclip: armed (obstacle event, stand-and-wait begin / cycle, laneplanclip stairs, door lane share hh, lane clip at cycle 1)");
        }

        static bool NpzOnNow() { return sNpzOn && ShortcutOn("nearportalclip"); }
        static bool NpzHh() { return NpzOnNow() && ShortcutOn("nearportalcliphh"); }

        static void NpzError(Exception e)
        {
            int[] c = PatchCounters();
            sNpzLastError = e.GetType().Name + ": " + e.Message;
            if (c[kNpzErrors]++ < 3) DiagLine("nearportalclip: error: " + sNpzLastError);
        }

        static void NpzLine(string text)
        {
            sNpzLast = text;
            if (sNpzCap.Take(System.Environment.TickCount)) DiagLine("nearportalclip: " + text);
        }

        static bool NpzMinor(GameObject o)
        {
            if (o == null || o.HasBeenDestroyed || o.InUse) return false;
            BoundingBox b = Sims3.SimIFace.Objects.GetBoundingBox(o.ObjectId);
            return NearPortalClipCore.Minor(b.max.x - b.min.x, b.max.y - b.min.y, b.max.z - b.min.z, o.PortalComponent != null, o is Crib, o is Sim);
        }

        // The walking pass (rule 1). True = the timer was started (the game's handler skips the obstacles / the wait ends).
        // waitMin: how long the wait ran (cycle site), for the time counter.
        static bool NpzPass(Sim sim, Route route, IList<ObjectGuid> obstacles, int site, float waitMin)
        {
            if (!sNpzOn) return false;
            int[] c = PatchCounters();
            try
            {
                if (sim == null || obstacles == null || obstacles.Count == 0 || sim.SimDescription == null || sim.SimRoutingComponent == null
                    || sim.SimRoutingComponent.ShouldIgnoreAllObstacles) return false;
                bool on = NpzOnNow(), hhOn = NpzHh() || !on;  // off now: count what both switches would do
                Vector3 dest = route == null ? Vector3.Invalid : route.GetApproximateOriginalDestination();
                bool haveDest = dest != Vector3.Invalid && dest != Vector3.Origin;
                int sims = 0, outOfScope = 0, minor = 0, other = 0;
                bool atDest = false;
                sNpzSeen.Clear();
                for (int i = 0; i < obstacles.Count; i++)
                {
                    GameObject o = GameObject.GetObject(obstacles[i]);
                    if (o == null || o == sim) continue;
                    Sim b = o as Sim;
                    if (b != null && !b.HasBeenDestroyed && b.SimDescription != null && b.SimDescription.ToddlerOrAbove)
                    {
                        if (b.RoutingComponent != null && b.RoutingComponent.RoutingParent == sim) continue;  // the game skips its own followers too
                        sims++;
                        sNpzSeen.Add(b);
                        if (!hhOn && IsPlayerSim(b)) outOfScope++;
                    }
                    else if (b == null && NpzMinor(o)) minor++;
                    else other++;
                    if (haveDest && (o.Position - dest).LengthSqr() < kSpsDestRadius * kSpsDestRadius) atDest = true;
                }
                bool walkerOk = sim.SimDescription.IsHuman && sim.SimDescription.ChildOrAbove;
                bool near = (sims > 0 || minor > 0) && ShlNearPortal(sim, sNpzSeen);
                sNpzSeen.Clear();
                bool walkerHh = IsPlayerSim(sim);
                int d = NearPortalClipCore.Pass(on, walkerHh, hhOn, walkerOk, near, sims, outOfScope, minor, other, atDest);
                if (d == NearPortalClipCore.kNone) return false;
                if (site != kNpzAtCycle || d == NearPortalClipCore.kGo) c[kNpzCases]++;  // a wait's cycles count only when they pass
                switch (d)
                {
                    case NearPortalClipCore.kWould: if (site != kNpzAtCycle) c[kNpzWould]++; return false;
                    case NearPortalClipCore.kExempt: if (site != kNpzAtCycle) c[kNpzExempt]++; return false;
                    case NearPortalClipCore.kKeptFar: if (site != kNpzAtCycle) c[kNpzKeptFar]++; return false;
                    case NearPortalClipCore.kKeptObject: if (site != kNpzAtCycle) c[kNpzKeptObject]++; return false;
                    case NearPortalClipCore.kKeptDest: if (site != kNpzAtCycle) c[kNpzKeptDest]++; return false;
                    case NearPortalClipCore.kKeptScope: if (site != kNpzAtCycle) c[kNpzKeptScope]++; return false;
                    case NearPortalClipCore.kKeptWalker: if (site != kNpzAtCycle) c[kNpzKeptWalker]++; return false;
                }
                sim.SimRoutingComponent.StartIgnoringObstacles(NearPortalClipCore.TimerMinutes(Instantiator.kNearPortalClipMinutes));  // the game's own timer
                c[site == kNpzAtEvent ? kNpzPassEvent : site == kNpzAtBegin ? kNpzPassBegin : kNpzPassCycle]++;
                if (minor > 0) c[kNpzMinor]++;
                if (walkerHh) c[kNpzHousehold]++;
                ulong wid = sim.ObjectId.Value;
                if (wid != 0 && wid == sNpzStA) sNpzPassA++;  // the repro's staged pair (TEST-ONLY aid): ties a pass to the meeting
                else if (wid != 0 && wid == sNpzStB) sNpzPassB++;
                if (site == kNpzAtCycle && waitMin > 0f) c[kNpzWaitTenths] += (int)Math.Min(100000f, waitMin * 10f);
                NpzLine("pass " + (site == kNpzAtEvent ? "at the obstacle event" : site == kNpzAtBegin ? "at the wait's begin" : "in the wait after " + waitMin.ToString("0.0") + " sim-min")
                    + ": " + sim.FullName + " (" + ShlWho(sim) + ", " + SwfIa(sim) + ") at " + V(sim.Position) + ", " + sims + " Sim(s), " + minor + " minor object(s) in the way");
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NpzError(e); return false; }
        }

        // The obstacle stand-and-wait's cycle hook (StandWait.cs), after simpass's grace step: a wait that is now near a portal
        // ends with the game's own "continue and follow the path". True = keep waiting.
        static bool NpzCycle(object action, Sim sim, Route path)
        {
            if (!sNpzOn) return true;
            try
            {
                if (sim == null || path == null || sSwfMissing.Length > 0 || !path.PlanResult.Succeeded()) return true;
                ObjectGuid[] obstacles = path.FindObstaclesForSim(sim.Proxy);
                SwfState st = SwfStateOf(sim, action);
                if (obstacles == null || !NpzPass(sim, path, obstacles, kNpzAtCycle, SimClock.ElapsedTime(TimeUnit.Minutes, st.Start))) return true;
                sSwfReturn.SetValue(action, RouteAction.ActionResult.ContinueAndFollowPath);
                sSwfElected.SetValue(action, true);
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NpzError(e); return true; }
        }

        // standwaitlaneclip (StandWaitLane.cs SwnClip): the clip through a held door is due at the 1st held cycle (rule 4).
        static bool NpzLaneClipDue(Sim sim, int laneRun, bool clipped)
        {
            if (!sNpzOn || clipped || sim == null) return false;
            bool scope = NpzOnNow() && (!IsPlayerSim(sim) || NpzHh());
            bool due = laneRun >= NearPortalClipCore.LaneClipAfter(scope, StandWaitLaneCore.kClipAfterCycles);
            if (due && !StandWaitLaneCore.ClipDue(laneRun, clipped)) PatchCounters()[kNpzLaneClipEarly]++;
            return due;
        }

        // sharelanes' lane search (ShareLanes.cs FreeLaneHook): a household Sim shares a door or gate lane (rule 3).
        static bool NpzDoorShare(int kind)
        {
            return sNpzOn && NearPortalClipCore.DoorShareScope(kind, NpzOnNow(), ShortcutOn("nearportalcliphh"), ShareLanesCore.kDoor, ShareLanesCore.kGate);
        }

        // laneplanclip (LanePlanClip.cs LpcBegin): the stairs of a lot whose lane ends are read for holders (rule 2).
        static void NpzAddStairs(Lot lot)
        {
            if (lot == null || lot.IsWorldLot || !NearPortalClipCore.ReadStairs(sNpzOn, NpzOnNow())) return;
            foreach (Stairs s in lot.GetObjects<Stairs>()) LpcAddDoor(s);
            foreach (StaircaseSpiral s in lot.GetObjects<StaircaseSpiral>()) LpcAddDoor(s);
        }

        // ---- TEST-ONLY aids for the nearportalclip-force repro (docs/2012 §6) ----

        static ulong sNpzStA, sNpzStB;
        static Vector3 sNpzStGoalA = Vector3.Invalid, sNpzStGoalB = Vector3.Invalid;
        static string sNpzStKind = "";

        // A spot `d` m out from `end` along `dir` (flat), routable, else a shorter one.
        static Vector3 NpzOut(Route probe, Vector3 end, Vector3 dir)
        {
            float[] d = { 1.4f, 1.1f, 0.8f };
            for (int i = 0; i < d.Length; i++)
            {
                Vector3 p = new Vector3(end.x + dir.x * d[i], end.y, end.z + dir.z * d[i]);
                if (probe.IsPointRoutable(p)) return p;
            }
            return Vector3.Invalid;
        }

        // The walker's goal: 1.0 / 0.7 m past the other Sim's start (away from the lane end `end`), else 0.9 m to a side, so the
        // Sim still waiting at its start (EA's stair lane lock lets one Sim use the lane at a time) is not on the walker's
        // route end: nearportalclip keeps Sims at a route's end by design (docs/2012 §4), which hid every stairs pass in the first run.
        // The spot must be in the start's room and level: IsPointRoutable alone let the stairs goal of the second run land past
        // the top landing in another room (by a ladder and a crib), so that plan failed (no path) and the Sims never met.
        static bool NpzSameRoom(Vector3 a, Vector3 b)
        {
            LotLocation la = LotLocation.Invalid, lb = LotLocation.Invalid;
            World.GetLotLocation(a, ref la);
            World.GetLotLocation(b, ref lb);
            return la != LotLocation.Invalid && lb != LotLocation.Invalid && la.mLevel == lb.mLevel && la.mRoom == lb.mRoom;
        }

        static Vector3 NpzGoalPast(Route probe, Vector3 start, Vector3 end)
        {
            Vector3 dir = start - end;
            dir.y = 0f;
            if (dir.Length() < 0.1f) return start;
            dir.Normalize();
            Vector3 side = new Vector3(-dir.z, 0f, dir.x);
            Vector3[] c = { dir * 1.0f, dir * 0.7f, side * 0.9f, side * -0.9f };
            for (int i = 0; i < c.Length; i++)
            {
                Vector3 p = new Vector3(start.x + c[i].x, start.y, start.z + c[i].z);
                if (probe.IsPointRoutable(p) && NpzSameRoom(p, start)) return p;
            }
            return start;
        }

        // meet:door:A:B / meet:stairs:A:B: A and B set beyond the two ends of the nearest door lane between two rooms (the
        // laneplanclip-force door) or of the nearest straight stairs' lane on the home lot; then "go" sends each to the other's
        // spot as the player's Go Here, so they meet in the doorway or at a landing.
        static string NpzMeet(string args)
        {
            string[] p = args.Split(':');
            if (p.Length != 3) return "meet: meet:door:A:B or meet:stairs:A:B";
            Sim a = LpcFind(p[1]), b = LpcFind(p[2]);
            if (a == null || b == null || a == b) return "meet: Sims not found";
            Route probe = a.CreateRoute();
            Vector3 aAt, bAt, aEnd, bEnd;
            string where;
            if (p[0] == "door")
            {
                GameObject best;
                Vector3 near, far;
                string no = LpcStageDoor(a, probe, out best, out near, out far, out aAt, out bAt);
                if (no != null) return "meet: " + no;
                where = best.GetType().Name + " 0x" + best.ObjectId.Value.ToString("X") + " lane " + V(near) + " - " + V(far);
                bool aNear = (aAt - near).LengthSqr() <= (aAt - far).LengthSqr();
                aEnd = aNear ? near : far; bEnd = aNear ? far : near;
            }
            else if (p[0] == "stairs")
            {
                Lot lot = HhHomeLot();
                if (lot == null) return "meet: home lot not found";
                Stairs best = null;
                Vector3 lo = Vector3.Invalid, hi = Vector3.Invalid;
                float bestD = float.MaxValue;
                foreach (Stairs s in lot.GetObjects<Stairs>())
                {
                    if (s == null || s.HasBeenDestroyed || s.PortalComponent == null || s.PortalComponent.GetNumLanes() < 1) continue;
                    Slot[] sl = s.PortalComponent.GetSlotsForLaneIndex(0);
                    if (sl == null || sl.Length < 2) continue;
                    Vector3 e0 = s.GetPositionOfSlot(sl[0]), e1 = s.GetPositionOfSlot(sl[sl.Length - 1]);
                    float dd = (s.Position - a.Position).Length();
                    if (dd >= bestD) continue;
                    bestD = dd; best = s;
                    lo = e0.y <= e1.y ? e0 : e1; hi = e0.y <= e1.y ? e1 : e0;
                }
                if (best == null) return "meet: no straight stairs on the home lot";
                Vector3 ax = hi - lo;
                ax.y = 0f;
                if (ax.Length() < 0.1f) return "meet: stairs lane has no run";
                ax.Normalize();
                aAt = NpzOut(probe, lo, -ax);
                bAt = NpzOut(probe, hi, ax);
                aEnd = lo; bEnd = hi;
                where = "Stairs 0x" + best.ObjectId.Value.ToString("X") + " bottom " + V(lo) + " top " + V(hi);
            }
            else return "meet: kind door or stairs";
            if (aAt == Vector3.Invalid || bAt == Vector3.Invalid) return "meet: staged false: no routable spot beyond an end of " + where;
            a.InteractionQueue.CancelAllInteractions();
            b.InteractionQueue.CancelAllInteractions();
            a.SetPosition(aAt);
            b.SetPosition(bAt);
            sNpzStA = a.ObjectId.Value; sNpzStB = b.ObjectId.Value;
            NpzSampleStop();
            sNpzPassA = sNpzPassB = 0;
            sNpzStGoalA = NpzGoalPast(probe, bAt, bEnd); sNpzStGoalB = NpzGoalPast(probe, aAt, aEnd); sNpzStKind = p[0];
            return "meet: staged true (" + p[0] + "): " + a.FullName + " at " + V(aAt) + " to " + V(sNpzStGoalA) + ", " + b.FullName + " at " + V(bAt) + " to "
                + V(sNpzStGoalB) + ", " + where;
        }

        static bool NpzGo(Sim w, Vector3 goal)
        {
            InteractionInstance ii = Terrain.GoHere.GetSingleton(w, goal).CreateInstance(Terrain.Singleton, w, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            Terrain.GoHere gh = ii as Terrain.GoHere;
            if (gh != null) gh.SetDestination(goal, false);
            FieldInfo f = ii.GetType().GetField("Hit", BindingFlags.Public | BindingFlags.Instance);
            if (f != null && f.FieldType == typeof(GameObjectHit))
            {
                Lot at = LotManager.GetLotAtPoint(goal);
                GameObjectHit hit = new GameObjectHit(at != null && !at.IsWorldLot ? GameObjectHitType.LotTerrain : GameObjectHitType.Terrain);
                hit.mPoint = goal;
                hit.mId = at != null ? at.LotId : 0;
                f.SetValue(ii, hit);
            }
            return w.InteractionQueue.Add(ii);
        }

        // The meet's walks: sampled every 0.1 sim-min from "go" for up to 90 sim-min (a test-only alarm, never persisted), so
        // "where" says whether each Sim got to its goal at some point. Its spot at the read is not enough: the all-force run of
        // 89eb467ed had one Sim at 0.0 m when its walk ended (4.1 s) and 1.0 m off at the read, moved by a later route of its own.
        static float sNpzBestA = float.MaxValue, sNpzBestB = float.MaxValue;
        static int sNpzSamples, sNpzPassA, sNpzPassB;  // passes with a staged Sim as the walker, from the last meet
        static AlarmHandle sNpzAlarm = AlarmHandle.kInvalidHandle;
        static AlarmManager sNpzAlarmOwner;

        static void NpzSampleStop()
        {
            if (sNpzAlarm != AlarmHandle.kInvalidHandle && sNpzAlarmOwner != null && sNpzAlarmOwner == AlarmManager.Global) sNpzAlarmOwner.RemoveAlarm(sNpzAlarm);
            sNpzAlarm = AlarmHandle.kInvalidHandle;
            sNpzAlarmOwner = null;
        }

        static void NpzSampleStart()
        {
            NpzSampleStop();
            sNpzBestA = sNpzBestB = float.MaxValue;
            sNpzSamples = 0;
            if (AlarmManager.Global == null) return;
            sNpzAlarmOwner = AlarmManager.Global;
            sNpzAlarm = AlarmManager.Global.AddAlarmRepeating(0.1f, TimeUnit.Minutes, delegate { NpzSample(); }, 0.1f, TimeUnit.Minutes,
                "Ts3Fixes.NearPortalClip.meet", AlarmType.NeverPersisted, null);
        }

        static void NpzSample()
        {
            try
            {
                Sim a = LpcSim(sNpzStA), b = LpcSim(sNpzStB);
                if (a != null && !a.HasBeenDestroyed) sNpzBestA = Math.Min(sNpzBestA, NpzDist(a.Position, sNpzStGoalA));
                if (b != null && !b.HasBeenDestroyed) sNpzBestB = Math.Min(sNpzBestB, NpzDist(b.Position, sNpzStGoalB));
                if (++sNpzSamples >= 900) NpzSampleStop();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { NpzError(e); NpzSampleStop(); }
        }

        // Flat distance to the goal on its level; on another level the 3D distance plus 100, so the number stays readable (the
        // flat test's float.MaxValue printed as 340282300000000000000000000000000000000.0) and never counts as arrived.
        static float NpzDist(Vector3 p, Vector3 goal)
        {
            float d = LinNear(p, goal);
            return d != float.MaxValue ? d : 100f + (p - goal).Length();
        }

        static string NpzShow(float d) { return d == float.MaxValue ? "none" : d >= 100f ? (d - 100f).ToString("0.0") + " (other level)" : d.ToString("0.0"); }

        static string NpzWhere()
        {
            Sim a = LpcSim(sNpzStA), b = LpcSim(sNpzStB);
            if (a == null || b == null) return "where: stage first";
            float da = NpzDist(a.Position, sNpzStGoalA), db = NpzDist(b.Position, sNpzStGoalB);
            sNpzBestA = Math.Min(sNpzBestA, da); sNpzBestB = Math.Min(sNpzBestB, db);
            return "where (" + sNpzStKind + "): " + a.FullName + " goal_dist " + NpzShow(da) + " (closest " + NpzShow(sNpzBestA) + "), " + b.FullName + " goal_dist "
                + NpzShow(db) + " (closest " + NpzShow(sNpzBestB) + "), " + sNpzSamples + " samples reached_both=" + (sNpzBestA < 1f && sNpzBestB < 1f)
                + " at_goals_now=" + (da < 1f && db < 1f) + "; passes as walker: " + a.FullName + " " + sNpzPassA + ", " + b.FullName + " " + sNpzPassB
                + " pair_passes=" + (sNpzPassA + sNpzPassB);
        }

        static string NpzCounters()
        {
            int[] c = PatchCounters();
            return "nearportalclip (switch " + (ShortcutOn("nearportalclip") ? "on" : "off") + ", household " + (ShortcutOn("nearportalcliphh") ? "on" : "off") + ", armed at load "
                + (sNpzOn ? "yes" : "no") + "): cases " + c[kNpzCases] + ", passed at the obstacle event " + c[kNpzPassEvent] + ", at the wait's begin " + c[kNpzPassBegin]
                + ", in a wait " + c[kNpzPassCycle] + " (" + (c[kNpzWaitTenths] / 10f).ToString("0.0") + " sim-min waited first), with minor objects " + c[kNpzMinor]
                + ", household walkers " + c[kNpzHousehold] + "; off: would " + c[kNpzWould] + "; kept: household " + c[kNpzExempt] + ", not near " + c[kNpzKeptFar]
                + ", object " + c[kNpzKeptObject] + ", at the route's end " + c[kNpzKeptDest] + ", Sim out of scope " + c[kNpzKeptScope] + ", walker " + c[kNpzKeptWalker]
                + "; lane clip at cycle 1 " + c[kNpzLaneClipEarly] + ", door lanes shared for household " + c[kNpzDoorShareHh] + ", stair holders read " + c[kNpzStairHolders]
                + ", errors " + c[kNpzErrors] + (sNpzLastError.Length > 0 ? " (" + sNpzLastError + ")" : "");
        }

        // NearPortalClipCheck run: the rules with controls (read-only). result: counters and the last line. meet:/go/where: repro aids.
        public static object NearPortalClipCheck(string what)
        {
            if (what == "result") return NpzCounters() + "; last: " + (sNpzLast.Length > 0 ? sNpzLast : "none");
            if (what != null && what.StartsWith("meet:", StringComparison.Ordinal)) return NpzMeet(what.Substring(5));
            if (what == "go")
            {
                Sim a = LpcSim(sNpzStA), b = LpcSim(sNpzStB);
                if (a == null || b == null) return "go: stage first";
                NpzSampleStart();
                return "go: " + a.FullName + " " + (NpzGo(a, sNpzStGoalA) ? "queued" : "refused") + ", " + b.FullName + " " + (NpzGo(b, sNpzStGoalB) ? "queued" : "refused");
            }
            if (what == "where") return NpzWhere();
            if (what != "run") return "nearportalclip <run|result|meet:door:A:B|meet:stairs:A:B|go|where>";
            bool fix = NearPortalClipCore.Pass(true, false, false, true, true, 1, 0, 0, 0, false) == NearPortalClipCore.kGo
                && NearPortalClipCore.Pass(true, true, true, true, true, 1, 0, 1, 0, false) == NearPortalClipCore.kGo
                && NearPortalClipCore.LaneClipAfter(true, 3) == 1
                && NearPortalClipCore.DoorShareScope(ShareLanesCore.kDoor, true, true, ShareLanesCore.kDoor, ShareLanesCore.kGate);
            bool controls = NearPortalClipCore.Pass(true, false, false, true, false, 1, 0, 0, 0, false) == NearPortalClipCore.kKeptFar
                && NearPortalClipCore.Pass(true, false, false, true, true, 1, 0, 0, 1, false) == NearPortalClipCore.kKeptObject
                && NearPortalClipCore.Pass(true, false, false, true, true, 1, 0, 0, 0, true) == NearPortalClipCore.kKeptDest
                && NearPortalClipCore.Pass(true, true, false, true, true, 1, 0, 0, 0, false) == NearPortalClipCore.kExempt
                && NearPortalClipCore.Pass(true, false, false, true, true, 1, 1, 0, 0, false) == NearPortalClipCore.kKeptScope
                && NearPortalClipCore.Pass(true, false, false, false, true, 1, 0, 0, 0, false) == NearPortalClipCore.kKeptWalker
                && NearPortalClipCore.Pass(false, false, false, true, true, 1, 0, 0, 0, false) == NearPortalClipCore.kWould
                && NearPortalClipCore.Pass(true, false, false, true, true, 0, 0, 0, 2, false) == NearPortalClipCore.kNone
                && !NearPortalClipCore.DoorShareScope(ShareLanesCore.kStairs, true, true, ShareLanesCore.kDoor, ShareLanesCore.kGate)
                && !NearPortalClipCore.Minor(1.8f, 0.8f, 0.9f, false, false, false) && !NearPortalClipCore.Minor(0.5f, 0.5f, 0.5f, false, true, false);
            return "nearportalclip check: Sims / minor objects in the way near a portal pass=" + fix + "; controls (far, object, route's end, household, scope, toddler, off, objects only, stairs share, big / crib)="
                + controls + "; " + NpzCounters();
        }
    }
}

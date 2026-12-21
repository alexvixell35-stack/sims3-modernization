using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // doorstopstep / doorstopstephh (docs/2009, 2026-12-12, default off, built from code, NOT RUN). From a player log:
    // a Sim's walk ended on the door spot itself, 16.9 m short of its goal, and he took a phone call standing there; every
    // plan through that door failed 18 until the player's Go Here moved him (docs/2009: the likely source of the player's 18).
    // [verified, decompiled] nothing in the game moves him: a cell phone's "route to the phone" (PhoneCell.RouteToPhone) is
    // `return true`; Phone.Answer never asks whether the spot is fit; Phone.Call's MoveToSafePositionBeforeCall asks the
    // native Route.IsOkToIdleAtCurrentLocation (0.5 m), which reads no portal lane; an idle loop (Sim.LoopIdle) stays put.
    // Trigger: the walk end. BuRouteHook.RouteEnded (BlockedUse.cs), a walk that answered false, hands it here first, before
    // its exit-reason test: a Sim that stopped within 0.5 m of a door lane's segment (DoorStopStepCore.InPortal), at least
    // 0.5 m short of its goal, is marked (a rare event: no scan anywhere else).
    // Safe points, on the Sim's own task, before what it does in place: PhoneCell.RouteToPhone (the one swap, made only when
    // the switch is on at load; every cell and smart phone call placed or answered passes it before the phone comes out) and
    // the Sim's next Sim.LoopIdle (LoopIdleHook.cs, an idle inside an interaction at an object's
    // slot is left alone, DoorStopStepCore.AtObject). There the marked Sim, still where its walk stopped and still in the
    // portal, walks to the nearest free floor spot just beyond the lane's nearer end (then the far end): 0.75 m from every lane
    // end, no Sim within 0.5 m, no crib, routable, planned within the two rooms of the door, a walk of 2 m at most. A real
    // walk (EA's walk animation), never a teleport; nothing cancelled or redirected: the call or idle goes on after it. A
    // player's order steps the same way (counted apart): the order still runs, only from beside the door.
    // Not moved: a Sim that moved since, walking, the Sim of a privacy situation, a Sim synced to another (a social or jig
    // placement), not standing, a Sim that stepped in the last 5 sim-min, household and selected Sims without doorstopstephh.
    // Works with laneidlenudge / laneholderpush / laneplanclip: those answer an 18 another Sim's plan already met; this one
    // keeps the door clear before it. laneidlenudge's idle step runs first; a Sim it moved has moved, and this mark drops.
    // Off at load: no swap, no mark (one static test in RouteEnded and in LoopIdleHook). On at load and set off later (an A/B
    // arm): compare mode, "would step" counted, nobody moved.
    // Counters 9680-9691 (docs/registry.md fixes-9680). Check: DoorStopStepCheck.
    public static partial class Fixes
    {
        const int kDssMarked = 9680, kDssStepPhone = 9681, kDssStepIdle = 9682, kDssWould = 9683, kDssKept = 9684, kDssNoSpot = 9685,
            kDssExempt = 9686, kDssDropped = 9687, kDssOrders = 9688, kDssHousehold = 9689, kDssStopped = 9690, kDssErrors = 9691;
        const int kDssMaxMarks = 64, kDssMaxPlans = 4;

        sealed class DssMark
        {
            public float At;
            public Vector3 Where;
            public float Short;
            public string Door;
        }

        static bool sDssOn;  // read once at load (ApplyDoorStopStep): marks and steps only when the switch was on then
        static readonly Dictionary<ulong, DssMark> sDssDue = new Dictionary<ulong, DssMark>();
        static readonly Dictionary<ulong, float> sDssStepAt = new Dictionary<ulong, float>();
        static readonly List<Vector3> sDssEnds = new List<Vector3>();
        static readonly LineCapCore sDssCap = new LineCapCore(20, 60000, 300);
        static string sDssLast = "";

        static void ApplyDoorStopStep()
        {
            sDssOn = ShortcutOn("doorstopstep");
            sDssDue.Clear();
            sDssStepAt.Clear();
            if (!sDssOn) return;
            if (!Patch(typeof(PhoneCell), "RouteToPhone", new Type[] { typeof(Sim) }, typeof(DssPhoneHook), "RouteHook", "RouteOrig"))
                AppliedLog().Add("doorstopstep: PhoneCell.RouteToPhone not swapped (idle step only)");
        }

        static void DssLine(string text)
        {
            sDssLast = text;
            if (sDssCap.Take(System.Environment.TickCount)) DiagLine("doorstopstep: " + text);
        }

        // The door lane whose portal holds p (DoorStopStepCore.InPortal), from the nearest portal within 2 m when it is a door.
        static GameObject DssPortal(Vector3 p, out Vector3 a, out Vector3 b)
        {
            a = b = Vector3.Invalid;
            float d;
            GameObject door = DssNearestPortal(p, out d);
            PortalComponent pc = DssIsDoor(door) ? door.PortalComponent : null;
            if (pc == null) return null;
            float best = float.MaxValue;
            uint lanes = pc.GetNumLanes();
            for (uint i = 0; i < lanes && i < 4; i++)
            {
                Slot[] ss = pc.GetSlotsForLaneIndex(i);
                if (ss == null || ss.Length < 2) continue;
                Vector3 e0 = door.GetPositionOfSlot(ss[0]), e1 = door.GetPositionOfSlot(ss[ss.Length - 1]);
                if (!DoorStopStepCore.InPortal(p.x, p.y, p.z, e0.x, e0.y, e0.z, e1.x, e1.y, e1.z)) continue;
                float s = DoorStopStepCore.SegDist(p.x, p.z, e0.x, e0.z, e1.x, e1.z);
                if (s < best) { best = s; a = e0; b = e1; }
            }
            return best < float.MaxValue ? door : null;
        }

        // BuRouteHook.RouteEnded, a walk that answered false (switch on at load). Marks a Sim that stopped in a door's portal
        // short of its goal.
        static void DssWalkEnded(Sim sim, Route r)
        {
            int[] c = PatchCounters();
            try
            {
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || r == null) return;
                Vector3 goal = r.GetApproximateOriginalDestination();
                if (goal == Vector3.Invalid || goal == Vector3.Origin) goal = r.PlanResult.mDestination;
                DssMarkAt(sim, goal, c);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDssErrors]++; }
        }

        // The mark rule of DssWalkEnded: a Sim standing in a door's portal at least kShort from the walk's goal.
        static void DssMarkAt(Sim sim, Vector3 goal, int[] c)
        {
            try
            {
                Vector3 p = sim.Position;
                float goalDist = goal == Vector3.Invalid || goal == Vector3.Origin ? -1f : DssNear(p, goal);
                if (goalDist == float.MaxValue) goalDist = 99f;  // a goal on another floor: far short of it
                if (!(goalDist >= DoorStopStepCore.kShort)) return;
                Vector3 a, b;
                GameObject door = DssPortal(p, out a, out b);
                if (!DoorStopStepCore.MarkDue(door != null, goalDist)) return;
                if (sDssDue.Count >= kDssMaxMarks) sDssDue.Clear();
                sDssDue[sim.ObjectId.Value] = new DssMark { At = DssNow(), Where = p, Short = goalDist, Door = door.GetType().Name + " at " + V(door.Position) };
                c[kDssMarked]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDssErrors]++; }
        }

        // PhoneCell.RouteToPhone (phone = true) and LoopIdleHook (false), on the Sim's own task. With no mark it is two tests.
        static void DssBefore(Sim me, bool phone)
        {
            if (!sDssOn || sDssDue.Count == 0 || me == null) return;
            DssMark m;
            if (!sDssDue.TryGetValue(me.ObjectId.Value, out m) || Simulator.CurrentTask != me.ObjectId) return;
            sDssDue.Remove(me.ObjectId.Value);
            int[] c = PatchCounters();
            int step;
            Vector3 p, a, b;
            float now;
            Lot lot;
            bool player;
            try
            {
                now = DssNow();
                p = me.Position;
                lot = me.LotCurrent;
                player = IsPlayerSim(me);
                GameObject door = DssPortal(p, out a, out b);
                Sim sync = me.SynchronizationTarget;
                bool synced = sync != null && sync != me && me.SynchronizationLevel >= Sim.SyncLevel.Started && me.SynchronizationLevel < Sim.SyncLevel.Completed;
                float last;
                float since = sDssStepAt.TryGetValue(me.ObjectId.Value, out last) ? now - last : -1f;
                float moved = DssNear(p, m.Where);
                step = DoorStopStepCore.Decide(now - m.At, moved == float.MaxValue ? 99f : moved, door != null, me.IsRouting, DssInPrivacy(me), player,
                    ShortcutOn("doorstopstephh"), synced, me.Posture is Sim.StandingPosture, since, DssPlayerOrder(me));
                if (!phone)
                {
                    InteractionInstance cur = me.CurrentInteraction;
                    step = DoorStopStepCore.AtObject(step, cur != null, cur != null && cur.Target is Sim, DssInInventory(cur));
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDssErrors]++; return; }
            string who = me.FullName + " (" + ShlWho(me) + ", " + SwfIa(me) + ") in the portal of " + m.Door + ", its walk stopped "
                + m.Short.ToString("0.0") + " m short, at " + (phone ? "a phone use" : "an idle");
            if (step == DoorStopStepCore.kExempt) { c[kDssExempt]++; DssLine("exempt: " + who); return; }
            if (step == DoorStopStepCore.kStale || step == DoorStopStepCore.kMoved || step == DoorStopStepCore.kOutside) { c[kDssDropped]++; return; }
            if (!DoorStopStepCore.Steps(step)) { c[kDssKept]++; DssLine("kept (" + DoorStopStepCore.kNames[step] + "): " + who); return; }
            if (!ShortcutOn("doorstopstep")) { c[kDssWould]++; DssLine("off: would step off: " + who); return; }
            Route r;
            Vector3 spot;
            int plans;
            try { r = DssPlan(me, lot, p, a, b, out spot, out plans); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDssErrors]++; return; }
            if (r == null) { c[kDssNoSpot]++; DssLine("kept, no free spot or short walk (" + plans + " plans): " + who); return; }
            sDssStepAt[me.ObjectId.Value] = now;
            if (sDssStepAt.Count > 256) sDssStepAt.Clear();
            bool ok = me.DoRoute(r);  // no catch round the walk: a reset must unwind the Sim's stack
            Vector3 at = me.Position;
            if (!ok || DssPortal(at, out a, out b) != null) { c[kDssStopped]++; DssLine("walk stopped in the portal: " + who + ", now at " + V(at)); return; }
            c[phone ? kDssStepPhone : kDssStepIdle]++;
            if (player) c[kDssHousehold]++;
            if (step == DoorStopStepCore.kStepOrder) c[kDssOrders]++;
            DssLine("stepped off" + (step == DoorStopStepCore.kStepOrder ? " (the player's order runs after it)" : "") + ": " + who + ", now at " + V(at));
        }

        // A plan to the first free candidate spot beyond the lane's ends, or null (DoorStopStepCore.Candidate / SpotOk / WalkOk).
        static Route DssPlan(Sim me, Lot lot, Vector3 p, Vector3 a, Vector3 b, out Vector3 spot, out int plans)
        {
            spot = Vector3.Invalid;
            plans = 0;
            if (lot == null || lot.IsWorldLot) return null;
            LotLocation la = LotLocation.Invalid, lb = LotLocation.Invalid;
            World.GetLotLocation(a, ref la);
            World.GetLotLocation(b, ref lb);
            int[] rooms = la.mRoom == lb.mRoom ? new int[] { la.mRoom } : new int[] { la.mRoom, lb.mRoom };
            PrxLaneEnds(lot, p, sDssEnds);
            Route probe = null;
            for (int i = 0; i < DoorStopStepCore.kCount && plans < kDssMaxPlans; i++)
            {
                float x, z;
                if (!DoorStopStepCore.Candidate(i, p.x, p.z, a.x, a.z, b.x, b.z, out x, out z)) break;
                Vector3 c = new Vector3(x, p.y, z);
                LotLocation loc = LotLocation.Invalid;
                bool sameLot = LotManager.GetLot(World.GetLotLocation(c, ref loc)) == lot && loc != LotLocation.Invalid;
                float nearest = float.MaxValue;
                for (int e = 0; e < sDssEnds.Count; e++)
                    if (Math.Abs(sDssEnds[e].y - p.y) <= DoorStopStepCore.kLevelDy) nearest = Math.Min(nearest, DssNear(c, sDssEnds[e]));
                bool simNear = false;
                if (sameLot && nearest >= DoorStopStepCore.kSpotClear)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(c, DoorStopStepCore.kFree))
                        if (s != null && s != me && !s.HasBeenDestroyed) { simNear = true; break; }
                bool crib = !simNear && sameLot && nearest >= DoorStopStepCore.kSpotClear && DssCribNear(c);
                if (!DoorStopStepCore.SpotOk(sameLot, nearest, simNear, crib, true)) continue;
                if (probe == null) probe = me.CreateRoute();
                if (!probe.IsPointRoutable(c)) continue;
                Route r = me.CreateRoute();
                r.SetValidRooms(lot.LotId, rooms);  // the door's two rooms: a step out of the doorway, never further
                r.DoRouteFail = false;
                plans++;
                if (!r.PlanToPoint(c).Succeeded() || !DoorStopStepCore.WalkOk(r.GetRouteLength())) continue;
                spot = c;
                return r;
            }
            return null;
        }

        // PhoneCell.RouteToPhone (EA: `return true`, a cell phone needs no walk): the marked Sim steps out of the doorway first.
        public class DssPhoneHook
        {
            public bool RouteHook(Sim actor)
            {
                if (sDssDue.Count > 0) DssBefore(actor, true);
                return RouteOrig(actor);
            }

            public bool RouteOrig(Sim actor) { return true; }  // receives PhoneCell.RouteToPhone's original body
        }

        static string DssCounters()
        {
            int[] c = PatchCounters();
            return "doorstopstep (switch " + (ShortcutOn("doorstopstep") ? "on" : "off") + ", household " + (ShortcutOn("doorstopstephh") ? "on" : "off") + ", on at load "
                + (sDssOn ? "yes" : "no") + "): marked " + c[kDssMarked] + ", stepped at a phone use " + c[kDssStepPhone] + ", at an idle " + c[kDssStepIdle]
                + " (household " + c[kDssHousehold] + ", player's orders " + c[kDssOrders] + "), off: would step " + c[kDssWould] + "; kept " + c[kDssKept]
                + ", exempt " + c[kDssExempt] + ", no spot " + c[kDssNoSpot] + ", dropped (moved, stale, out of the portal) " + c[kDssDropped]
                + ", walk stopped in the portal " + c[kDssStopped] + ", errors " + c[kDssErrors] + "; marks now " + sDssDue.Count;
        }

        // DoorStopStepCheck run: counters and the last line (read-only). where:First Last: is that Sim in a door's portal now.
        public static object DoorStopStepCheck(string what)
        {
            if (what == "result" || string.IsNullOrEmpty(what))
            {
                int[] rc = PatchCounters();
                string line = "doorstopstep result (switch " + (ShortcutOn("doorstopstep") ? "on" : "off")
                    + "): would 9683=" + rc[kDssWould] + ", fixed 9681=" + rc[kDssStepPhone] + ", fixed idle 9682=" + rc[kDssStepIdle] + ", errors " + kDssErrors + "=" + rc[kDssErrors]
                    + ", marked 9680=" + rc[kDssMarked] + ", hh " + (ShortcutOn("doorstopstephh") ? "on" : "off");
                if (what == "result") DiagLine(line);
                return line + "; " + DssCounters() + "; last: " + (sDssLast.Length > 0 ? sDssLast : "none");
            }
            if (what.StartsWith("where:", StringComparison.Ordinal))
            {
                string name = what.Substring(6);
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s.FullName != name) continue;
                    Vector3 a, b;
                    GameObject door = DssPortal(s.Position, out a, out b);
                    return "where: " + name + " at " + V(s.Position) + (door != null ? " in the portal of " + door.GetType().Name + " at " + V(door.Position) : " not in a door's portal")
                        + ", marked " + sDssDue.ContainsKey(s.ObjectId.Value) + ", " + SwfIa(s);
                }
                return "where: no Sim named " + name;
            }
            if (what.StartsWith("stage:", StringComparison.Ordinal)) return DssStage(what.Substring(6));
            if (what == "cut") return DssCut();
            if (what == "plant") return DssPlant();
            if (what == "verdict") return DssVerdict();
            if (what == "call") return DssCall();
            return "doorstopstep check: result | where:First Last | stage:First Last | cut | call";
        }

        // ---- TEST-ONLY aids of the doorstopstep-force repro (no rule reads them) ----
        // stage:<Name>: the repro door (DssStageDoor, DoorStopStepShared.cs: an unlocked door of the home lot between two rooms), the Sim set
        // before its near lane end (setup only). cut: the Sim's Go Here past the far end as the player's order, then the player's
        // cancel as soon as the Sim is inside that door's portal (a real task polls each tick for 20 s): the walk stops in the
        // portal short of its goal, the player log's case. call: a CallChat queued for that Sim (player-directed, then
        // its own pick), which places the call through PhoneCell.RouteToPhone.
        static ulong sDssStSim;
        static Vector3 sDssStGoal = Vector3.Invalid;
        static GameObject sDssStDoor;
        static string sDssStCut = "";

        static Sim DssStSim()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.ObjectId.Value == sDssStSim) return s;
            return null;
        }

        static string DssStage(string name)
        {
            Sim w = DssFind(name);
            if (w == null) return "stage: Sim not found";
            Route probe = w.CreateRoute();
            GameObject door;
            Vector3 near, far, at, goal;
            string no = DssStageDoor(w, probe, out door, out near, out far, out at, out goal);
            if (no != null) return no;
            LotLocation ln = LotLocation.Invalid, lf = LotLocation.Invalid;
            World.GetLotLocation(near, ref ln);
            World.GetLotLocation(far, ref lf);
            if (ln.mRoom == 0 || lf.mRoom == 0) return "stage: the nearest such door is an outer door (room 0 on one side): place the Sim by the inner door";
            w.InteractionQueue.CancelAllInteractions();
            w.SetPosition(at);
            sDssStSim = w.ObjectId.Value;
            sDssStGoal = goal;
            sDssStDoor = door;
            sDssStMid = (near + far) * 0.5f;
            sDssStCut = "";
            sDssDue.Remove(w.ObjectId.Value);
            sDssStepAt.Remove(w.ObjectId.Value);
            string line = "stage: " + w.FullName + " at " + V(at) + " before " + door.GetType().Name + " at " + V(door.Position) + " (lane " + V(near) + " - " + V(far) + "), goal " + V(goal);
            DssLine("repro " + line);
            return line;
        }

        sealed class DssCutTask : Task
        {
            public override void Simulate()
            {
                int t0 = System.Environment.TickCount;
                try
                {
                    while (System.Environment.TickCount - t0 < 20000 && !GameStates.IsWorldShuttingDown)
                    {
                        Sim w = DssStSim();
                        if (w == null || w.HasBeenDestroyed) { sDssStCut = "cut: Sim gone"; return; }
                        Vector3 a, b;
                        if (w.IsRouting && DssPortal(w.Position, out a, out b) == sDssStDoor && sDssStDoor != null)
                        {
                            w.InteractionQueue.CancelAllInteractions();
                            sDssStCut = "cut: cancelled in the portal at " + V(w.Position);
                            DssLine("repro " + sDssStCut);
                            return;
                        }
                        Simulator.Sleep(0);
                    }
                    sDssStCut = "cut: never in the portal within 20 s";
                }
                catch (ResetException) { throw; }
                catch (Exception e) { sDssStCut = "cut: " + e.GetType().Name + ": " + e.Message; }
            }
        }

        static string DssCut()
        {
            Sim w = DssStSim();
            if (w == null || !BuValid(sDssStGoal)) return "cut: stage first";
            InteractionInstance ii = Terrain.GoHere.GetSingleton(w, sDssStGoal).CreateInstance(Terrain.Singleton, w,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            Terrain.GoHere gh = ii as Terrain.GoHere;
            if (gh != null) gh.SetDestination(sDssStGoal, false);
            FieldInfo f = ii.GetType().GetField("Hit", BindingFlags.Public | BindingFlags.Instance);
            if (f != null && f.FieldType == typeof(GameObjectHit))
            {
                Lot at = LotManager.GetLotAtPoint(sDssStGoal);
                GameObjectHit hit = new GameObjectHit(at != null && !at.IsWorldLot ? GameObjectHitType.LotTerrain : GameObjectHitType.Terrain);
                hit.mPoint = sDssStGoal;
                hit.mId = at != null ? at.LotId : 0;
                f.SetValue(ii, hit);
            }
            if (!w.InteractionQueue.Add(ii)) return "cut: GoHere refused for " + w.FullName;
            sDssStCut = "cut: watching";
            Simulator.AddObject(new DssCutTask());
            return "cut: GoHere queued for " + w.FullName + " to " + V(sDssStGoal) + ", cancel armed for the portal of " + sDssStDoor.GetType().Name;
        }

        // plant (repro doorstopstep-force, replaces cut): a player's cancel cannot stop a walk inside a portal (EA finishes the
        // door), so the Sim is set on the middle of the staged door's lane and the walk-ended rule (DssMarkAt, the one
        // BuRouteHook.RouteEnded runs for a walk that answered false) is run with the staged goal. Remembers the counters.
        static Vector3 sDssStMid = Vector3.Invalid;
        static int[] sDssStBase;
        static string DssPlant()
        {
            Sim w = DssStSim();
            if (w == null || !BuValid(sDssStGoal) || !BuValid(sDssStMid)) return "plant: stage first";
            w.InteractionQueue.CancelAllInteractions();
            w.SetPosition(sDssStMid);
            int[] c = PatchCounters();
            sDssStBase = (int[])c.Clone();
            DssMarkAt(w, sDssStGoal, c);
            Vector3 a, b;
            GameObject door = DssPortal(w.Position, out a, out b);
            string line = "plant: " + w.FullName + " at " + V(w.Position) + (door != null ? " in the portal of " + door.GetType().Name : " not in a door's portal")
                + ", marked " + sDssDue.ContainsKey(w.ObjectId.Value);
            DssLine("repro " + line);
            return line;
        }

        // verdict: the counter deltas since plant. BROKEN = the off path counted (would) and nothing stepped; FIXED = the Sim stepped
        // out at the phone use or idle and the off path did not count.
        static string DssVerdict()
        {
            Sim w = DssStSim();
            if (w == null || sDssStBase == null) return "verdict: plant first";
            int[] c = PatchCounters();
            int would = c[kDssWould] - sDssStBase[kDssWould], stepped = c[kDssStepPhone] - sDssStBase[kDssStepPhone] + c[kDssStepIdle] - sDssStBase[kDssStepIdle];
            int err = c[kDssErrors] - sDssStBase[kDssErrors];
            Vector3 a, b;
            bool inPortal = DssPortal(w.Position, out a, out b) != null;
            string v = err > 0 ? "NOBUG" : would > 0 && stepped == 0 ? "BROKEN" : stepped > 0 && would == 0 ? "FIXED" : "NOBUG";
            return "doorstopstep force (switch " + (ShortcutOn("doorstopstep") ? "on" : "off") + "): " + w.FullName + " now " + (inPortal ? "in" : "out of")
                + " the portal; would +" + would + ", stepped +" + stepped + ", errors +" + err + "; verdict: " + v;
        }

        static string DssCall()
        {
            Sim h = DssStSim();
            if (h == null) return "call: stage first";
            Type t = typeof(Phone).GetNestedType("CallChat", BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo mi = t != null ? t.GetMethod("CreateDirectCall", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) : null;
            if (mi == null) return "call: Phone.CallChat.CreateDirectCall not found";
            Phone ph = h.Inventory.Find<Phone>();
            if (ph == null) { h.GrantCellPhone(false, false); ph = h.Inventory.Find<Phone>(); }
            if (ph == null) return "call: no phone";
            bool related;
            List<SimDescription> to = DssCallees(h, out related);
            if (to.Count == 0) return "call: nobody " + h.FullName + " may call";
            string tried = "";
            for (int mode = 0; mode < 2; mode++)
                foreach (SimDescription d in to)
                {
                    bool auto = mode == 1;
                    InteractionDefinition def = mi.Invoke(null, new object[] { d }) as InteractionDefinition;
                    if (def == null) return "call: CreateDirectCall gave no definition";
                    InteractionInstance ia = def.CreateInstance(ph, h, new InteractionPriority(auto ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), auto, true);
                    if (h.InteractionQueue.Add(ia))
                    {
                        string line = "call: CallChat queued for " + h.FullName + " -> " + d.FullName + " on " + ph.GetType().Name + (auto ? " (its own pick)" : " (the player's order)")
                            + " at " + V(h.Position) + "; " + sDssStCut + (tried.Length > 0 ? "; refused before: " + tried : "");
                        DssLine("repro " + line);
                        return line;
                    }
                    tried += d.FullName + (auto ? " auto" : " directed") + ": " + DssCallWhy(h, ph, auto, related) + "; ";
                }
            return "call: none passed EA's CallChat test: " + tried;
        }
    }
}

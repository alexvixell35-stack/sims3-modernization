using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // standwaitmutual_force (docs/12239): two Sims at one lift door. The walker starts some metres off and holds the door's lane
    // (EA's own LockRoutingLane, once his walk runs); the other stands in front of the door and gets the same order, so he waits
    // for that lane, on the walker's way. A task of its own looks every tick: a poll once a second came after the walk. BROKEN = the walker stands in the game's obstacle wait until the time is over.
    //   setup:   finds the lift and the spots, puts the two there
    //   trigger: the state of the case is made: the walker gets the lift door's lane first, with the game's own lock, then the other
    //            gets Go Here to the lift's other floor. When the other stands in the game's wait for that lane, the walker gets the
    //            same order. From there the game's own code runs, and the task only watches (and keeps the walker's lock).
    //   state:   what the task saw; done = the read has its answer, nothing is noted after it
    //   read:    "standwaitmutual force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; "NO CASE" when the two never met
    //   undo:    ends both orders, gives the lane back
    public static partial class Handlers
    {
        const int kFlwWould = 114890;
        const float kFlwStandMin = 8f;   // sim-minutes the walker must have stood for BROKEN (EA's wait is 20)
        const float kFlwLimitMin = 25f;
        const float kFlwOtherMin = 12f;  // the other must stand in the lane wait by then, else no set-up
        static ElevatorDoors sFlwDoors;
        static Sim sFlwWalker, sFlwOther;
        static Vector3 sFlwAt, sFlwOtherAt, sFlwGoal, sFlwLast;
        static DateAndTime sFlwStart, sFlwStoodSince;
        static bool sFlwSet, sFlwOrdered, sFlwSent, sFlwLane, sFlwPassed, sFlwDone, sFlwWait, sFlwOtherWait, sFlwOtherLane;
        static float sFlwStood, sFlwMinutes, sFlwNear;
        static int sFlwSawWould, sFlwSawFixed, sFlwOurWould, sFlwOurFixed;  // the rule also acts for others in town: only what it counts while the walker waits is his
        static bool sFlwWaiting;
        static int sFlwRun;  // the task of an older trigger ends itself
        static string sFlwError;
        static int[] sFlwBase;

        static void RegisterForceLiftWait() { Dispatcher.Register("standwaitmutual_force", FlwForce); }

        static float FlwFlat(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return (float)Math.Sqrt(x * x + z * z); }

        // The door's end on the hall side: the slot farther from the car.
        static Vector3 FlwEnd(ElevatorDoors d, bool hall)
        {
            Slot[] sl = d.PortalComponent.GetSlotsForLaneIndex(0);
            Vector3 a = d.GetPositionOfSlot(sl[0]), b = d.GetPositionOfSlot(sl[1]), car = d.InteriorObj.Position;
            return (FlwFlat(a, car) > FlwFlat(b, car)) == hall ? a : b;
        }

        // A free floor spot dist metres from the door's hall end, in its room.
        static bool FlwSpot(ElevatorDoors d, float dist, float degrees, out Vector3 at)
        {
            Vector3 end = FlwEnd(d, true), inner = FlwEnd(d, false);
            float x = end.x - inner.x, z = end.z - inner.z, n = (float)Math.Sqrt(x * x + z * z);
            at = end;
            if (n < 0.05f) return false;
            x /= n; z /= n;
            float r = degrees * (float)Math.PI / 180f, cs = (float)Math.Cos(r), sn = (float)Math.Sin(r);
            at = new Vector3(end.x + (x * cs - z * sn) * dist, end.y, end.z + (x * sn + z * cs) * dist);
            Lot lot = d.LotCurrent;
            if (lot == null || World.GetRoomId(at, eRoomDefinition.LightBlocking) != World.GetRoomId(end, eRoomDefinition.LightBlocking)) return false;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(at, 0.5f))
                if (o != null && !(o is Sim) && !(o is Lot) && !(o is Terrain) && o != d && o != d.InteriorObj && Math.Abs(o.Position.y - at.y) < 1.5f) return false;
            return true;
        }

        static bool FlwFind(Lot lot)
        {
            foreach (ElevatorDoors d in lot.GetObjects<ElevatorDoors>())
            {
                if (d == null || d.InteriorObj == null || d.PortalComponent == null || d.InUse || d.InteriorObj.InUse || d.PortalComponent.GetNumLanes() == 0) continue;
                ElevatorInterior next = d.InteriorObj.ElevatorInteriorBelow ?? d.InteriorObj.ElevatorInteriorAbove;
                if (next == null || next.DoorsObj == null || next.DoorsObj.InteriorObj == null) continue;
                Vector3 other, walker, goal;
                if (!FlwSpot(d, 0.9f, 0f, out other)) continue;
                if (!FlwSpot(next.DoorsObj, 2f, 0f, out goal) && !FlwSpot(next.DoorsObj, 1.5f, 30f, out goal) && !FlwSpot(next.DoorsObj, 1.5f, -30f, out goal)) continue;
                foreach (float dist in new float[] { 6f, 5f, 4f, 3.5f, 3f, 2.5f })
                    foreach (float deg in new float[] { 0f, 8f, -8f, 15f, -15f })
                    {
                        if (!FlwSpot(d, dist, deg, out walker)) continue;
                        sFlwDoors = d; sFlwOtherAt = other; sFlwAt = walker; sFlwGoal = goal;
                        return true;
                    }
            }
            return false;
        }

        static bool FlwFit(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost && !s.IsSleeping
                && s.Parent == null && s.SimDescription.CreatedSim == s && s.Posture == s.Standing;
        }

        static void FlwOrder(Sim s)
        {
            InteractionInstance ii = Terrain.GoHere.GetSingleton(s, sFlwGoal).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            Terrain.GoHere gh = ii as Terrain.GoHere;
            if (gh != null) gh.SetDestination(sFlwGoal, false);
            SetClickHit(ii, sFlwGoal);
            if (!s.InteractionQueue.Add(ii)) throw new McpException("standwaitmutual_force: " + s.FullName + " does not take the order");
        }

        static void FlwUndo()
        {
            sFlwRun++;
            if (!sFlwSet) return;
            sFlwSet = false;
            foreach (Sim s in new Sim[] { sFlwWalker, sFlwOther })
            {
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (sFlwDoors != null && !sFlwDoors.HasBeenDestroyed) sFlwDoors.PortalComponent.FreeRoutingLane(s);
            }
            sFlwWalker = sFlwOther = null; sFlwDoors = null;
        }

        class FlwTask : Task
        {
            readonly int mRun;
            public FlwTask(int run) { mRun = run; }
            public override void Simulate()
            {
                try { while (mRun == sFlwRun && !sFlwDone) { FlwStep(); Simulator.Sleep(0u); } }
                catch (ResetException) { throw; }
                catch (Exception e) { if (mRun == sFlwRun) sFlwError = e.GetType().Name + ": " + e.Message; }
                finally { Simulator.DestroyObject(ObjectId); }
            }
        }

        static string FlwAction(Sim s)
        {
            Sims3.Gameplay.Routing.RouteAction ra = s.IsRouting ? s.SimRoutingComponent.GetCurrentRouteAction() : null;
            return ra == null ? "" : ra.GetType().Name;
        }

        static string FlwDoes(Sim s)
        {
            InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
            string action = FlwAction(s);
            return (now == null ? "nothing" : now.GetType().Name) + (action == "" ? "" : ", " + action) + ", " + FlwFlat(s.Position, FlwEnd(sFlwDoors, true)).ToString("0.0") + " m from the door, exit reason " + s.ExitReason;
        }

        static void FlwStep()
        {
            bool preferred;
            Sims3.Gameplay.ObjectComponents.PortalComponent.LaneInfo lane;
            if (sFlwDoors.PortalComponent.GetLaneInfo(sFlwOther, out lane) && !sFlwPassed) sFlwOtherLane = true;
            if (!sFlwPassed) sFlwLane = sFlwDoors.PortalComponent.LockRoutingLane(sFlwWalker, sFlwWalker.Position, false, Route.RouteOption.None, out preferred);
            bool waits = FlwAction(sFlwOther) == "AcquireLaneRouteAction";
            if (waits) sFlwOtherWait = true;
            if (!sFlwSent)
            {
                sFlwMinutes = SimClock.ElapsedTime(TimeUnit.Minutes, sFlwStart);
                if (sFlwLane && waits)
                {
                    sFlwWalker.InteractionQueue.CancelAllInteractions();
                    if (FlwFlat(sFlwWalker.Position, sFlwAt) > 0.5f) sFlwWalker.SetPosition(sFlwAt);
                    FlwOrder(sFlwWalker);
                    sFlwLast = sFlwWalker.Position; sFlwStart = sFlwStoodSince = SimClock.CurrentTime();
                    sFlwSent = true;
                    int[] now = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    sFlwSawWould = now[kFlwWould]; sFlwSawFixed = now[kFlwWould + 1];
                }
                else if (sFlwMinutes >= kFlwOtherMin) sFlwDone = true;
                return;
            }
            Vector3 at = sFlwWalker.Position;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            bool waiting = FlwAction(sFlwWalker) == "ObstacleEncounteredRouteInterruptAction";
            if (waiting || sFlwWaiting) { sFlwOurWould += c[kFlwWould] - sFlwSawWould; sFlwOurFixed += c[kFlwWould + 1] - sFlwSawFixed; }
            sFlwSawWould = c[kFlwWould]; sFlwSawFixed = c[kFlwWould + 1]; sFlwWaiting = waiting;
            if (waiting) { sFlwWait = true; sFlwNear = FlwFlat(at, sFlwOther.Position); }
            if (FlwFlat(at, sFlwLast) > 0.1f || Math.Abs(at.y - sFlwLast.y) > 0.5f) { sFlwLast = at; sFlwStoodSince = SimClock.CurrentTime(); }
            else sFlwStood = Math.Max(sFlwStood, SimClock.ElapsedTime(TimeUnit.Minutes, sFlwStoodSince));
            if (FlwFlat(at, FlwEnd(sFlwDoors, true)) < 0.45f || sFlwDoors.InteriorObj.ElevatorPortal.IsSimInElevator(sFlwWalker) || Math.Abs(at.y - sFlwAt.y) > 1.5f) sFlwPassed = true;
            sFlwMinutes = SimClock.ElapsedTime(TimeUnit.Minutes, sFlwStart);
            if (sFlwPassed || sFlwMinutes >= kFlwLimitMin || (sFlwOurWould > 0 && sFlwStood >= kFlwStandMin)) sFlwDone = true;
        }

        static object FlwForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFlwSet; FlwUndo(); return r; }
            if (op == "setup")
            {
                FlwUndo();
                List<Lot> lots = new List<Lot>();
                Household hh = Household.ActiveHousehold;
                if (hh != null && hh.LotHome != null) lots.Add(hh.LotHome);
                foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && !lots.Contains(l)) lots.Add(l);
                sFlwDoors = null;
                foreach (Lot l in lots) if (FlwFind(l)) break;
                if (sFlwDoors == null) throw new McpException("standwaitmutual_force: no free lift with room in front of its door (use a Bridgeport save)");
                List<Sim> two = new List<Sim>();
                if (hh != null) foreach (Sim s in hh.Sims) if (two.Count < 2 && FlwFit(s)) two.Add(s);
                if (two.Count < 2) throw new McpException("standwaitmutual_force: no two standing adults in the household yet");
                sFlwWalker = two[0]; sFlwOther = two[1];
                sFlwSet = true; sFlwOrdered = false;
                foreach (Sim s in two) s.InteractionQueue.CancelAllInteractions();
                sFlwWalker.SetPosition(sFlwAt); sFlwOther.SetPosition(sFlwOtherAt);
                r["lot"] = sFlwDoors.LotCurrent.Name; r["walker"] = sFlwWalker.FullName; r["other"] = sFlwOther.FullName;
                r["apart"] = Math.Round(FlwFlat(sFlwAt, sFlwOtherAt), 2);
                return r;
            }
            if (!sFlwSet) throw new McpException("standwaitmutual_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFlwWould + 3) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFlwBase = (int[])c.Clone();
                sFlwWalker.InteractionQueue.CancelAllInteractions(); sFlwOther.InteractionQueue.CancelAllInteractions();
                sFlwWalker.SetPosition(sFlwAt); sFlwOther.SetPosition(sFlwOtherAt);
                sFlwLast = sFlwAt; sFlwStart = sFlwStoodSince = SimClock.CurrentTime();
                sFlwSent = sFlwLane = sFlwPassed = sFlwDone = sFlwWait = sFlwOtherWait = sFlwOtherLane = false; sFlwStood = sFlwMinutes = sFlwNear = 0f; sFlwError = null;
                sFlwWaiting = false; sFlwOurWould = sFlwOurFixed = 0;
                bool preferred;
                sFlwLane = sFlwDoors.PortalComponent.LockRoutingLane(sFlwWalker, sFlwWalker.Position, false, Route.RouteOption.None, out preferred);
                if (!sFlwLane) throw new McpException("standwaitmutual_force: the game does not give the walker the door's lane");
                FlwOrder(sFlwOther);
                sFlwOrdered = true;
                Simulator.AddObject(new FlwTask(++sFlwRun));
                r["ordered"] = true;
                return r;
            }
            if (sFlwBase == null || !sFlwOrdered) throw new McpException("standwaitmutual_force: run op trigger before " + op);
            if (sFlwError != null) throw new McpException("standwaitmutual_force: the watching task ended: " + sFlwError);
            int would = sFlwOurWould, fixd = sFlwOurFixed, town = c[kFlwWould] + c[kFlwWould + 1] - sFlwBase[kFlwWould] - sFlwBase[kFlwWould + 1] - would - fixd, err = c[kFlwWould + 2] - sFlwBase[kFlwWould + 2], kept = c[kFlwWould + 3] - sFlwBase[kFlwWould + 3];
            if (op == "state")
            {
                r["done"] = sFlwDone;
                r["minutes"] = Math.Round(sFlwMinutes, 1); r["stood"] = Math.Round(sFlwStood, 1); r["lane"] = sFlwLane; r["passed"] = sFlwPassed; r["walkerWaits"] = sFlwWait; r["otherWaits"] = sFlwOtherWait; r["walkerSent"] = sFlwSent;
                r["would"] = would; r["fixed"] = fixd; r["kept"] = kept;
                return r;
            }
            if (op != "read") throw new McpException("standwaitmutual_force: op setup|trigger|state|read|undo");
            bool? on = ModOn("standwaitmutual");
            bool bug = !sFlwPassed && sFlwStood >= kFlwStandMin;
            string verdict = !sFlwSent ? "NOBUG (NOSETUP: the other did not come to wait for the lane; he does " + FlwDoes(sFlwOther) + ")" : kept > 0 && would == 0 && fixd == 0 ? "NOBUG (KEPT: the rule saw the wait and left it to the game)" : !sFlwLane || (would == 0 && fixd == 0) ? "NOBUG (NO CASE: the two did not hold each other up)" : err > 0 ? "NOBUG"
                : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && sFlwPassed ? "FIXED" : "NOBUG";
            r["line"] = "standwaitmutual force (switch " + (on == true ? "on" : "off") + "): state made by the test: the walker holds the lift door's lane " + sFlwLane + ", the other waits for it " + sFlwOtherWait + (sFlwOtherLane ? " (he got it first)" : "") + ", the walker was in the game's obstacle wait " + sFlwWait
                + (sFlwWait ? " " + sFlwNear.ToString("0.0") + " m from him" : "") + "; the walker got to the door " + sFlwPassed
                + ", stood " + sFlwStood.ToString("0.0") + " sim-min at one spot, " + sFlwMinutes.ToString("0.0") + " sim-min after the order; would " + would + ", fixed " + fixd + " while he waited (" + town + " for others in town), kept " + kept + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }
    }
}

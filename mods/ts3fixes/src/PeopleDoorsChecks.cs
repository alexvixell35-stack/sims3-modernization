using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using GF = Sims3.Gameplay.GlobalFunctions;

namespace Ts3Fixes
{
    // Harness check of PeopleDoors.cs (docs/12792). "force": a grown Sim of the family stands at the edge of the home lot, the only door of a
    // room is locked for everybody, and the Sim is told to walk into that room. The walk and what follows are the game's. The door gets its old
    // lock back at the end. Runs in a task of its own: ask again until the answer is there. "clean" gives the lock back, "result" reads the counters.
    public static partial class Fixes
    {
        const float kPdlAtDoor = 3.5f;
        static string sPdlSaid = "", sPdlAsked = "";
        static bool sPdlBusy, sPdlListed, sPdlKept;
        static Door sPdlLocked;
        static CommonDoor.tLock sPdlOld;
        static Sims3.Gameplay.CAS.SimDescription sPdlOwner;
        static Vector3 sPdlGoal;
        static Lot sPdlHome;
        static int sPdlRoom, sPdlRefused, sPdlState;  // state: 1 walking, 2 done
        static string sPdlPlan = "none", sPdlWhy = "";

        // The walk runs in the Sim's own task, as every walk of the game.
        [DoesntRequireTuning]
        public class PdlWalk : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, PdlWalk>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Walk"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return a == target; }
            }

            protected override bool Run()
            {
                try
                {
                    Route r = PdlRoute(Actor, true);
                    sPdlKept = sPdlWatchKept;
                    sPdlPlan = r.PlanResult.mType.ToString();
                    sPdlRefused = Actor.SimRoutingComponent.LockedDoorsDuringPlan.Count;
                    sPdlListed = Actor.SimRoutingComponent.LockedDoorsDuringPlan.Contains(sPdlLocked);
                    r.DoRouteFail = true;
                    Actor.DoRoute(r);
                }
                finally { sPdlWatch = 0uL; sPdlState = 2; }
                return true;
            }
        }

        static Route PdlRoute(Sim s, bool watch)
        {
            Route r = s.CreateRoute();
            r.ExecutionFromNonSimTaskIsSafe = true;
            if (watch) { sPdlWatchAsked = sPdlWatchKept = false; sPdlWatch = r.Handle; }
            r.PlanToPointRadius(sPdlGoal, 1f, RouteOrientationPreference.NoPreference, sPdlHome.LotId, new int[] { sPdlRoom });
            return r;
        }

        static void PdlPause(float minutes)
        {
            DateAndTime t = SimClock.CurrentTime();
            for (int i = 0; i < 20000 && SimClock.ElapsedTime(TimeUnit.Minutes, t) < minutes; i++) Simulator.Sleep(0u);
        }

        static void PdlUnlock()
        {
            Door d = sPdlLocked;
            sPdlLocked = null;
            if (d != null && !d.HasBeenDestroyed) d.SetLockTypeAndOwner(sPdlOld, sPdlOwner);
            sPdlOwner = null;
        }

        static Sim PdlGrown()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null || a.Household.LotHome == null) return null;
            foreach (Sim s in a.Household.Sims)
                if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.InWorld) return s;
            return null;
        }

        // A door of the home, not a one-way door (a lock change would end that), that is the only way into a room, nobody in there, and the Sim can walk in from where it stands.
        static Door PdlFind(Sim s)
        {
            Door[] doors = sPdlHome.GetObjects<Door>();
            sPdlWhy = doors.Length + " doors";
            int tried = 0;
            for (int i = 0; i < doors.Length && tried < 12; i++)
            {
                int[] rooms = doors[i].GetRoomConnections();
                if (doors[i].LockType != CommonDoor.tLock.Anybody || doors[i].OneWayRoomDestinationId != 36863 || rooms.Length < 2 || rooms[0] == rooms[1] || (s.Position - doors[i].Position).Length() <= kPdlAtDoor + 1f) continue;
                for (int n = 0; n < 2; n++)
                {
                    int room = rooms[n];
                    if (room <= 0 || room == 36863 || sPdlHome.GetObjectsInRoom<IPortalConnectionObject>(room).Count != 1 || sPdlHome.GetObjectsInRoom<Sim>(room).Count != 0) continue;
                    Vector3[] at = doors[i].GetPortalOpenings();
                    for (int m = 0; m < at.Length; m++)
                    {
                        if (World.GetRoomId(at[m]) != room) continue;
                        Vector3 into = at[m] - doors[i].Position;
                        into.y = 0f;
                        sPdlGoal = at[m] + into.Normalize() * 0.5f;
                        sPdlRoom = room;
                        tried++;
                        RoutePlanResultType t = PdlRoute(s, false).PlanResult.mType;
                        sPdlWhy = doors.Length + " doors, tried " + tried + ", last " + t;
                        if (t == RoutePlanResultType.Succeeded) return doors[i];
                        break;
                    }
                }
            }
            return null;
        }

        static void PdlToEdge(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            PdlPause(1f);
            GF.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(sPdlHome.EntryPoint()), false);
            PdlPause(1f);
        }

        static string PdlForce()
        {
            Sim s = PdlGrown();
            if (s == null) return "no grown Sim of the family with a home; verdict: SETUP";
            sPdlHome = s.Household.LotHome;
            PdlToEdge(s);
            Door door = PdlFind(s);
            if (door == null) return "no room of the home with one door the Sim can walk into, " + sPdlWhy + "; verdict: SETUP";
            sPdlOld = door.LockType;
            sPdlOwner = door.LockOwner;
            sPdlLocked = door;
            door.SetLockType(CommonDoor.tLock.Nobody);
            bool on = ShortcutOn("peopledoorlist"), ended = false, inside = false, seen = false;
            int tries = 0;
            float before = 0f, there = 0f, stood = 0f;
            // the worker may turn a search down (queue full): then the game searches itself and nothing is lost or put back, so both arms ask again
            do
            {
                if (tries++ > 0) PdlToEdge(s);
                PdlPause(1f);
                before = (s.Position - door.Position).Length();
                sPdlPlan = "none";
                sPdlRefused = -1;
                sPdlListed = sPdlKept = false;
                sPdlState = 1;
                if (!s.InteractionQueue.AddNext(PdlWalk.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) return "the walk was refused; verdict: SETUP";
                DateAndTime t = SimClock.CurrentTime(), near = t;
                bool close = false;
                for (int i = 0; i < 100000 && sPdlState != 2 && SimClock.ElapsedTime(TimeUnit.Minutes, t) < 120f; i++)
                {
                    if (!close && (s.Position - door.Position).Length() <= kPdlAtDoor) { close = true; near = SimClock.CurrentTime(); }
                    if (s.RoomId == sPdlRoom) inside = true;
                    Simulator.Sleep(0u);
                }
                ended = sPdlState == 2;
                there = (s.Position - door.Position).Length();
                stood = close ? SimClock.ElapsedTime(TimeUnit.Minutes, near) : 0f;
                seen = s.Autonomy != null && s.Autonomy.IsSufficientlyOnScreenForHighLODSimulation;
            } while (ended && sPdlRefused > 0 && !sPdlKept && tries < 4);
            inside |= s.RoomId == sPdlRoom;
            bool locked = door.LockType == CommonDoor.tLock.Nobody;
            PdlUnlock();
            string line = "locked room at home: plan " + sPdlPlan + ", walks " + tries + ", ended " + ended + ", doors that refused the Sim " + sPdlRefused + " (that door among them " + sPdlListed
                + "), kept by the fix " + sPdlKept + ", from " + before.ToString("0.0") + " m to " + there.ToString("0.0") + " m of the door, minutes near it " + stood.ToString("0.0") + ", on screen " + seen + ", got into the room " + inside;
            if (!ended || !locked || before <= kPdlAtDoor + 0.5f || sPdlPlan != "FailedBecauseDestinationPortalLocked") return line + "; verdict: SETUP";
            if (inside) return line + "; verdict: WRONG";
            if (sPdlRefused > 0 && !sPdlKept) return line + "; verdict: SETUP";  // no search ran on the worker: the game's own list
            if (sPdlRefused == 0 && there > kPdlAtDoor) return line + "; verdict: BROKEN";
            if (on && sPdlKept && sPdlListed && there <= kPdlAtDoor) return line + "; verdict: FIXED";
            return line + "; verdict: WRONG";
        }

        static void PdlRun(string head, string key)
        {
            string r = "stopped";
            try
            {
                for (int i = 0; i < 10; i++) PatchCounters()[kPdl + i] = 0;
                r = PdlForce();
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message; }
            finally
            {
                PdlUnlock();
                sPdlSaid = r;
                sPdlAsked = key;
                sPdlBusy = false;
            }
            DiagLine(head + r);
        }

        public static object PeopleDoorListCheck(string what)
        {
            bool on = ShortcutOn("peopledoorlist");
            string head = "peopledoorlist " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            int[] c = PatchCounters();
            if (what == "result")
                return head + "would " + kPdl + "=" + c[kPdl] + ", done " + (kPdl + 1) + "=" + c[kPdl + 1] + ", errors " + (kPdl + 2) + "=" + c[kPdl + 2]
                    + ", failed walks with their doors " + (kPdl + 3) + "=" + c[kPdl + 3] + ", repeats left out " + (kPdl + 4) + "=" + c[kPdl + 4];
            if (sPdlBusy) return head + "running";
            if (what == "clean") { sPdlAsked = ""; PdlUnlock(); return head + "door as before"; }
            if (what != "force") return head + "force, clean or result";
            if (sPdlAsked == key) return head + sPdlSaid;  // asked again: the same answer
            sPdlBusy = true;
            Simulator.AddObject(new LoopTask(delegate { PdlRun(head, key); }));
            return head + "running";
        }
    }
}

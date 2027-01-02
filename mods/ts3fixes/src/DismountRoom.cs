using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // dismountroom (tuning kDismountRoom, ON by default, EA bug fix; docs/12804).
    //
    // [verified, decompiled Sim.BeingDismounted.Run, Route.PlanToPoint] When a rider has an order with a target in a house, the game plans the rider's own way there and
    // then goes back along it 2 m at a time, asking for a whole horse plan to each point. A horse may not pass the doors of a house, so every point in the same room gets
    // the same answer: the way in is locked. Horse and rider stand still meanwhile (20 such plans, 200 ticks, in the log of 2 January 2027).
    // Here: a room that has answered "locked" during this dismount is not asked again; the plan that failed stays the answer and the game goes on to its next point.
    // The yard, the street and the porch (room 0), rooms that answered anything else and the horse's own place are always asked. No lock, order or place is changed.
    //
    // Counters: [126270] plans into a room already known as locked (off), [126271] such plans left out (on), [126272] errors, [126273] rooms that answered locked.
    public static partial class Fixes
    {
        const int kDmr = 126270, kDmrMaxNotes = 16;

        // The rooms one dismount has found locked. Kept per route: the game makes one route for the whole search.
        sealed class DmrNote
        {
            public Route Way;
            public Sim Horse;
            public Sim.BeingDismounted Order;
            public readonly List<string> Rooms = new List<string>();
        }
        static readonly List<DmrNote> sDmrNotes = new List<DmrNote>();

        // For the harness check (DismountRoomChecks.cs): every point the watched horse's dismount asks for.
        sealed class DmrSeen
        {
            public string Room;
            public bool Asked, Known, Locked, Good;
            public Vector3 At;
            public long Tick;
        }
        static Sim sDmrWatch;
        static readonly List<DmrSeen> sDmrSeen = new List<DmrSeen>();

        static void ApplyDismountRoom()
        {
            Patch(typeof(Route), "PlanToPoint", new Type[] { typeof(Vector3) }, typeof(DmrPointHook), "PointHook", "PointOrig");
        }

        // PointOrig waits for the route worker, and the player may save meanwhile. The game cannot write an object of our classes in a sleeping frame (SaveHold.cs),
        // so only objects of the game, texts and yes/no values are kept here; the note is looked up again after the plan (DmrAnswered).
        public abstract class DmrPointHook : Route
        {
            public RoutePlanResult PointHook(Vector3 destPosition)
            {
                string room = null;
                Sim horse = null;
                bool known = false, left = false;
                try
                {
                    horse = DmrHorse(this);
                    if (horse != null)
                    {
                        room = DmrRoom(horse, destPosition);
                        known = DmrKnown(this, horse, room);
                        left = known && DmrLeaveOut(this);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDmr + 2]++; horse = null; left = false; }
                if (left)
                {
                    DmrWatch(horse, room, destPosition, false, true, PlanResult);
                    return PlanResult;
                }
                RoutePlanResult r = PointOrig(destPosition);
                if (horse == null) return r;
                try
                {
                    DmrWatch(horse, room, destPosition, true, known, r);
                    if (room != null && r.mType == RoutePlanResultType.FailedBecauseDestinationPortalLocked) DmrAnswered(this, horse, room);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDmr + 2]++; }
                return r;
            }
            public RoutePlanResult PointOrig(Vector3 destPosition) { return default(RoutePlanResult); } // receives Route.PlanToPoint
        }

        // The horse of this route when it is just being dismounted and asks for itself; null for every other route.
        static Sim DmrHorse(Route way)
        {
            IScriptProxy who = way.Follower;
            Sim s = who == null ? null : who.Target as Sim;
            return s != null && s.CurrentInteraction is Sim.BeingDismounted && Simulator.CurrentTask == s.ObjectId ? s : null;
        }

        // Lot, floor and room of a point; null for room 0 (outdoors), for no room and for the place the horse stands on.
        static string DmrRoom(Sim horse, Vector3 at)
        {
            Vector3 d = at - horse.Position;
            if (d.x * d.x + d.z * d.z < 0.25f) return null;
            return DmrRoomAt(at);
        }

        static string DmrRoomAt(Vector3 at)
        {
            LotLocation where = LotLocation.Invalid;
            ulong lot = World.GetLotLocation(at, ref where);
            if (lot == 0 || lot == ulong.MaxValue) return null;
            short room = World.GetRoomId(lot, where);
            return room <= 0 ? null : lot.ToString("X") + "/" + where.mLevel + "/" + room;
        }

        static DmrNote DmrFind(Route way, Sim horse)
        {
            foreach (DmrNote n in sDmrNotes)
                if (ReferenceEquals(n.Way, way) && n.Order == horse.CurrentInteraction) return n;
            return null;
        }

        static bool DmrKnown(Route way, Sim horse, string room)
        {
            DmrNote note = room == null ? null : DmrFind(way, horse);
            return note != null && note.Rooms.Contains(room);
        }

        static bool DmrLeaveOut(Route way)
        {
            if (way.PlanResult.Succeeded()) return false;  // the kept answer must be a failure, or the game would take it for a way
            if (!ShortcutOn("dismountroom")) { PatchCounters()[kDmr]++; return false; }
            PatchCounters()[kDmr + 1]++;
            return true;
        }

        static void DmrAnswered(Route way, Sim horse, string room)
        {
            Sim.BeingDismounted order = horse.CurrentInteraction as Sim.BeingDismounted;
            if (order == null) return;  // it ended while the plan was made
            DmrNote note = DmrFind(way, horse);
            if (note == null)
            {
                for (int i = sDmrNotes.Count - 1; i >= 0; i--)
                {
                    DmrNote old = sDmrNotes[i];
                    if (old.Horse.HasBeenDestroyed || old.Horse.CurrentInteraction != old.Order) sDmrNotes.RemoveAt(i);
                }
                if (sDmrNotes.Count >= kDmrMaxNotes) sDmrNotes.RemoveAt(0);
                note = new DmrNote();
                note.Way = way;
                note.Horse = horse;
                note.Order = order;
                sDmrNotes.Add(note);
            }
            if (note.Rooms.Contains(room)) return;
            note.Rooms.Add(room);
            PatchCounters()[kDmr + 3]++;
        }

        // At world quit: no route, horse or test place of the old world is kept.
        public static void DmrWorldQuit()
        {
            sDmrNotes.Clear();
            sDmrSeen.Clear();
            sDmrWatch = null;
            sDmrHavePlace = sDmrHaveOff = false;
        }

        static void DmrWatch(Sim horse, string room, Vector3 at, bool asked, bool known, RoutePlanResult r)
        {
            if (sDmrWatch == null || horse != sDmrWatch || sDmrSeen.Count >= 400) return;
            DmrSeen s = new DmrSeen();
            s.Room = room;
            s.At = at;
            s.Asked = asked;
            s.Known = known;
            s.Locked = asked && r.mType == RoutePlanResultType.FailedBecauseDestinationPortalLocked;
            s.Good = asked && r.Succeeded();
            s.Tick = SimClock.CurrentTicks;
            sDmrSeen.Add(s);
        }
    }
}

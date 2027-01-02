using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petdoorreact (docs/12782), ON by default. [verified, decompiled] When an animal's walk fails because a way is shut,
    // SimRoutingComponent.DoRouteFailureBehavior takes the nearest door that refused it anywhere in the plan, also when that door has nothing
    // to do with where it wanted to go, or when steps were the cause (steps are never in that list). Then DoPetRouteFailForDoor plans the walk
    // to that door with the rooms of the first goal still set (and for a horse the old goal too), so the walk fails; and
    // CommonDoor.RouteSimAwayFromDoor sends the animal off although it never stood at the door: that is the silent walk of 30 m.
    // Here: (1) a door stays in the list only when it lies on a way from the animal to its goal, with every other door taken as open; with no
    // door left the game shows its ordinary failure on the spot. A gate in a fence is left out when steps shut the way to the goal anyway. (2) Goal and rooms are cleared before the walk to the door. (3) It walks away
    // from the door only when it got there. (4) [verified, run multi-29c] A plan that our own asyncroute searches on the worker runs the
    // game's callback after the search, and that callback empties the list of doors that refused the animal: no door was ever taken.
    // PetDoorsKept (RouteBackoff.cs) empties the list before the search instead, and what the search put into it is put back after the callback.
    // No lock is passed; only after a failed walk, nothing per frame.
    // Counters: would (off) / done (on) / errors / doors left out [125810-125813].
    public static partial class Fixes
    {
        const int kPwd = 125810;
        const float kPwdAtDoor = 3.5f;  // the places at a door are about 1 m from its middle, a horse stands a little farther
        static readonly Dictionary<ulong, bool> sPwdGoing = new Dictionary<ulong, bool>();  // animals on their way to a door that refused them

        static void ApplyPetDoorReact()
        {
            Patch(typeof(SimRoutingComponent), "DoRouteFailureBehavior", new Type[] { typeof(Route) }, typeof(PwdFailHook), "FailHook", "FailOrig");
            Patch(typeof(SimRoutingComponent), "DoPetRouteFailForDoor", new Type[] { typeof(Route), typeof(Door) }, typeof(PwdFailHook), "DoorHook", "DoorOrig");
            Patch(typeof(CommonDoor), "RouteSimAwayFromDoor", new Type[] { typeof(Sim), typeof(Route) }, typeof(PwdAwayHook), "AwayHook", "AwayOrig");
        }

        // Does this door lie on a way from the one place to the other?
        static bool PwdOnWay(PflLot g, Door door, int from, int to)
        {
            int[] e = PflEnds(door);
            if (e.Length < 2 || e[0] == kPflNone || e[1] == kPflNone || from == kPflNone || to == kPflNone) return true;  // not known: the game's choice
            if (e[0] == e[1])
            {
                // A gate in a fence: the same place on both sides. It counts when there is a way at all and that way starts, ends or must pass there.
                int p = e[0];
                return g.Leads(from, to, kPflNone) && (p == from || p == to || !g.Leads(from, to, p));
            }
            return g.Leads(from, e[0], e[1]) && g.Leads(e[1], to, e[0]) || g.Leads(from, e[1], e[0]) && g.Leads(e[0], to, e[1]);
        }

        static void PwdSort(SimRoutingComponent c, Route r)
        {
            try
            {
                Sim s = c.OwnerSim;
                List<Door> doors = c.LockedDoorsDuringPlan;
                if (s == null || !s.SimDescription.IsPet || r == null || !r.DoRouteFail || doors == null || doors.Count == 0 || r.PlanResult.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) return;
                Vector3 pt = r.GetApproximateOriginalDestination();
                LotLocation l = LotLocation.Invalid;
                ulong lot = World.GetLotLocation(new Vector3(pt.x, pt.y + 0.1f, pt.z), ref l);
                int kind = PflKind(s), goal = PflPlace(l.mRoom, l.mLevel, pt), from = PflPlace(s), out_ = 0;
                bool on = ShortcutOn("petdoorreact");
                for (int i = doors.Count - 1; i >= 0; i--)
                {
                    Lot at = doors[i] == null ? null : doors[i].LotCurrent;
                    if (at == null || at.IsWorldLot || PwdOnWay(PflOf(at, kind, s), doors[i], s.LotCurrent == at ? from : kPflOut, lot == at.LotId ? goal : kPflOut)) continue;
                    out_++;
                    if (on) doors.RemoveAt(i);
                }
                if (out_ == 0) return;
                int[] n = PatchCounters();
                n[on ? kPwd + 1 : kPwd]++;
                n[kPwd + 3] += out_;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPwd + 2]++; }
        }

        // Before the walk to the door: nothing of the first goal is left.
        static ulong PwdStart(SimRoutingComponent c, Route r)
        {
            try
            {
                ulong id = c.OwnerSim.ObjectId.Value;
                sPwdGoing[id] = true;
                if (ShortcutOn("petdoorreact"))
                {
                    r.ClearDestinationList();
                    r.SetValidRooms(0uL, null);
                }
                return id;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPwd + 2]++; return 0uL; }
        }

        // The game sends the animal away from the door. Did it stand there at all?
        static bool PwdNotThere(Sim s, CommonDoor door)
        {
            try
            {
                if (s == null || sPwdGoing.Count == 0 || !sPwdGoing.ContainsKey(s.ObjectId.Value) || (s.Position - door.Position).Length() <= kPwdAtDoor) return false;
                bool on = ShortcutOn("petdoorreact");
                PatchCounters()[on ? kPwd + 1 : kPwd]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPwd + 2]++; return false; }
        }

        public class PwdFailHook : SimRoutingComponent
        {
            public void FailHook(Route r)
            {
                PwdSort(this, r);
                if (sPwdTest != 0uL && OwnerSim != null && OwnerSim.ObjectId.Value == sPwdTest) sPwdLeft = LockedDoorsDuringPlan.Count;  // the check asks
                FailOrig(r);
            }
            public void FailOrig(Route r) { } // receives SimRoutingComponent.DoRouteFailureBehavior's body

            public void DoorHook(Route r, Door door)
            {
                ulong id = PwdStart(this, r);
                if (sPwdTest != 0uL && id == sPwdTest) sPwdDoor = door.ObjectId;  // the check asks which door
                try { DoorOrig(r, door); }
                finally { sPwdGoing.Remove(id); }
            }
            public void DoorOrig(Route r, Door door) { } // receives SimRoutingComponent.DoPetRouteFailForDoor's body
        }

        public class PwdAwayHook
        {
            public bool AwayHook(Sim actor, Route r)
            {
                if (sPwdTest != 0uL && actor != null && actor.ObjectId.Value == sPwdTest) sPwdAwayAt = (actor.Position - ((CommonDoor)(object)this).Position).Length();
                if (PwdNotThere(actor, (CommonDoor)(object)this)) return false;
                return AwayOrig(actor, r);
            }
            public bool AwayOrig(Sim actor, Route r) { return true; } // receives CommonDoor.RouteSimAwayFromDoor(Sim, Route)'s body
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // petfloor (docs/887, default off): puppies and kittens placed at home on a floor whose only way down is stairs.
    //
    // [verified, decompiled] Stairs.IsAllowedThrough refuses puppies and kittens (docs/656 §1). EA's spot checks do not
    // know it: Sim.IsPointInLotSafelyRoutable (used by IsInSafeLocation, AttemptToFindSafeLocation and, through
    // IsPointSafelyRoutable.Test, FindRoutablePointInsideNearFrontDoor) plans with SimRoutingComponent.CreateRouteAsAdult,
    // so a spot an adult cat or dog can leave counts as safe for a kitten or puppy too.
    // [measured s1061a, Sunset Valley] the entry paths of the stranded pets (petfloorlog, managed callers):
    //   new pet  StoryProgression AddPet -> SimDescription.SendSimHome -> Instantiate(lot.EntryPoint()) +
    //            Sim.MoveToRoutablePointInsideNearFrontDoor: on a lot whose front door is above ground level (porch or hill
    //            stairs) the new kitten or puppy lands inside that door (level 1-2) and every trip off the lot then fails
    //            FailedBecauseDestinationPortalLocked (docs/694). AddPet picks random households, so the stranded pets differ
    //            from run to run.
    //   resets   EA's DoReset and NRaas Overwatch's reset / instantiation call Sim.AttemptToPutInSafeLocation ->
    //            AttemptToFindSafeLocation, whose IsInSafeLocation (adult route) keeps the pet where it is, or picks the
    //            front-door spot again.
    //   ours     petlonghome (PetLongHome.cs, SafeSpot near lot.EntryPoint(), adult-route verdict) placed pets there too.
    // Fix, at the placement only (no walk is touched, nothing is teleported later): when the chosen spot is one the pet's own
    // route cannot leave (a plan with the pet's own route from the spot to EA's lot corners and edge midpoints fails, the
    // spot is not on level 0, and no door around the pet's room refuses it, so a player's door lock is never worked
    // around), the spot is replaced by one near the lot's mailbox (FindGoodLocation with the pet) that the pet's own route
    // can leave; with no such spot EA's choice stays. petlonghome refuses such a spot (EA's walk home runs instead).
    // Level 0 (docs/887 section 6, s1121: 3 puppies and a kitten put in a Central Park corner ringed by outdoor stairs, then
    // 87 failed GoHome plans): a level-0 spot counts as stranded only when the pet's own route out fails AND EA's adult-route
    // verdict (IsPointInLotSafelyRoutable) passes there, i.e. what holds the pet is a portal that refuses it for its age
    // (stairs), never a door or gate lock (those refuse an adult pet too). petlonghome / petlongvisit refuse such a spot as
    // above; on a lot with a mailbox (its home) petlonghome takes the reachable spot by the mailbox instead of refusing
    // (PfLongHomeLowSpot; the spot passes petlonghome's unseen test again), so an unseen pet stuck away from home gets home.
    // Carried in (docs/887 section 6, s1201 petfloorlog: every level change into a stranded spot that run was "doing
    // PutDownPet, held by Sim"): a Sim carrying a puppy or kitten (an owner bringing it along, FollowerMeetUpAtPoint, or a
    // pick-up) puts it down where the Sim stands (Sim.PutDownPet.Run: the jig at Actor.Position unless Destination is set), on
    // a porch up the stairs or a park corner ringed by stairs. PfPutDownHook: before EA's Run, when that spot is stranded for
    // the pet (PfStranded, both levels), Destination is set to a spot the pet's own route can leave: by the lot's mailbox
    // (PfLowSpot) or the nearest of up to 8 of the lot's random outdoor points that passes the same check (PfNearSpot), so
    // the carrier walks there with the pet (EA's own route to the jig) and puts it down there. A player's order (UserDirected
    // or higher) and a put-down with a Destination already (Put Down Here) are never changed; no spot found = EA's spot.
    // Scope: petfloor = NPC puppies and kittens, petfloorhh = household and selected ones (HouseholdExempt / IsPlayerSim).
    // petfloorlog: one line per level change of a puppy or kitten (with the managed callers when they are synchronous),
    // per placement into the world, a census at world load; with the fix off it logs and counts what it would do.
    // Counters: [5260] level changes seen, [5261] of those upward, [5262] errors, [5263] stranded spots found at a placement,
    // [5264] reset spots replaced, [5265] new-pet spots replaced, [5266] petlonghome spots refused, [5267] no reachable spot
    // found (EA's spot kept), [5268] left: a door refuses the pet near its spot, [5269] would act (fix off for that scope),
    // [5270] petlonghome spots replaced by the spot by the mailbox, [5271] put-downs moved to a spot the pet can leave.
    // Check: PetFloorCheck.
    public static partial class Fixes
    {
        const int kPfEvents = 40;
        static readonly List<string> sPfEvents = new List<string>();
        static int sPfMinute = -1, sPfLogged;

        static void ApplyPetFloor()
        {
            Patch(typeof(Sim), "AttemptToFindSafeLocation", new Type[] { typeof(bool), typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType() },
                typeof(PfSafeHook), "FindHook", "FindOrig");
            Patch(typeof(Sim), "MoveToRoutablePointInsideNearFrontDoor", new Type[] { typeof(Lot) }, typeof(PfSafeHook), "MoveHook", "MoveOrig");
            Patch(typeof(Sim), "InternalOnSetLevel", new Type[] { typeof(int) }, typeof(PfLevelHook), "LevelHook", "LevelOrig");
            Patch(typeof(Sim), "AddToWorld", Type.EmptyTypes, typeof(PfAddHook), "AddHook", "AddOrig");
            Patch(typeof(Sim.PutDownPet), "Run", Type.EmptyTypes, typeof(PfPutDownHook), "RunHook", "RunOrig");
        }

        static void PfLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sPfMinute) { sPfMinute = minute; sPfLogged = 0; }
            if (sPfLogged++ < 20) DiagLine("petfloor: " + s);
        }

        static void PfNote(string s)
        {
            if (sPfEvents.Count >= kPfEvents) sPfEvents.RemoveAt(0);
            sPfEvents.Add(SimClock.CurrentTime().ToString() + " " + s);
            PfLog(s);
        }

        static bool PfYoungPet(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.SimDescription != null && (s.IsKitten || s.IsPuppy);
        }

        // the switch for this pet's scope (a Sim of unknown scope counts as household)
        static bool PfOn(Sim s)
        {
            return HouseholdExempt(s) || IsPlayerSim(s) ? ShortcutOn("petfloorhh") : ShortcutOn("petfloor");
        }

        static bool PfAny()
        {
            return ShortcutOn("petfloor") || ShortcutOn("petfloorhh") || ShortcutOn("petfloorlog");
        }

        // EA's IsPointInLotSafelyRoutable destinations (lot corners and edge midpoints), planned with the pet's own route
        static bool PfOwnRouteOk(Sim s, Lot lot, Vector3 pos)
        {
            if (lot == null || lot.Corners == null) return true;
            Route r = s.CreateRoute();
            r.SetOption(Route.RouteOption.EnableWaterPlanning, false);
            float rad = lot.IsHouseboatLot() ? 2f : 1f;
            for (int i = 0; i < 4; i++)
            {
                RadialRangeDestination d = new RadialRangeDestination();
                d.mCenterPoint = lot.Corners[i]; d.mfMinRadius = 0f; d.mfMaxRadius = rad;
                r.AddDestination(d);
                d = new RadialRangeDestination();
                d.mCenterPoint = (lot.Corners[i] + lot.Corners[(i + 1) % 4]) * 0.5f; d.mfMinRadius = 0f; d.mfMaxRadius = rad;
                r.AddDestination(d);
            }
            r.PlanFromPoint(pos);
            return r.PlanResult.mType == RoutePlanResultType.Succeeded;
        }

        // Does a door the pet may not pass (EA's CommonDoor.IsAllowedThrough: a lock, a hidden room, ...) stand in the
        // rooms around the spot, reached through any portal (stairs, elevators and ladders counted open)? Then the
        // spot is left to EA: a player's lock is never worked around. Null on a throw (callers leave the spot).
        static bool? PfDoorNear(Lot lot, int room, Sim s)
        {
            if (LotManager.RoomIdIsOutside(room)) return false;
            Dictionary<int, bool> seen = new Dictionary<int, bool>();
            Queue<int> q = new Queue<int>();
            seen[room] = true;
            q.Enqueue(room);
            try
            {
                while (q.Count > 0 && seen.Count < kHrMaxRooms)
                {
                    int from = q.Dequeue();
                    foreach (IPortalConnectionObject p in lot.GetObjectsInRoom<IPortalConnectionObject>(from))
                    {
                        int[] to = p is ElevatorInterior ? p.GetRoomConnections() : new int[] { p.GetAdjoiningRoom(from) };
                        foreach (int r in to)
                        {
                            if (r == 36863 || r == from || seen.ContainsKey(r)) continue;  // 36863: no room on that side
                            if (p is CommonDoor && p.IsAllowedThrough(from, r, s) != PortalRestriction.None) return true;
                            if (LotManager.RoomIdIsOutside(r)) continue;
                            seen[r] = true;
                            q.Enqueue(r);
                        }
                    }
                }
            }
            catch (Exception) { return null; }
            return false;
        }

        // A puppy or kitten placed at pos on lot cannot leave it: off level 0, its own route fails where EA's adult check passed.
        // why: "door" when a refusing door is near (left to EA), else the spot's level and room.
        static bool PfStranded(Sim s, Lot lot, Vector3 pos, out string why)
        {
            why = null;
            if (!PfYoungPet(s) || lot == null || lot.IsWorldLot || pos == Vector3.Invalid) return false;
            LotLocation l = LotLocation.Invalid;
            if (World.GetLotLocation(pos, ref l) != lot.LotId) return false;
            if (PfOwnRouteOk(s, lot, pos)) return false;
            if (l.mLevel == 0)
            {
                // level 0: only a spot EA's adult route can leave (stairs), never one a lock holds (an adult pet is held too)
                if (!s.IsPointInLotSafelyRoutable(lot, pos)) return false;
                why = "level 0 room " + World.GetRoomId(pos) + " (stairs around it)";
                return true;
            }
            bool? door = PfDoorNear(lot, World.GetRoomId(pos), s);
            if (door != false) { PatchCounters()[5268]++; why = "door"; return false; }
            why = "level " + l.mLevel + " room " + World.GetRoomId(pos);
            return true;
        }

        // A spot near the lot's mailbox, on the lot, that the pet's own route can leave
        static bool PfLowSpot(Sim s, Lot lot, out Vector3 pos, out Vector3 fwd)
        {
            pos = fwd = Vector3.Invalid;
            GameObject mb = lot.FindMailbox();
            if (mb == null || mb.HasBeenDestroyed || mb.LotCurrent != lot) return false;
            Vector3 p, f;
            if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(mb.Position), out p, out f)) return false;
            if (LotManager.GetLotAtPoint(p) != lot || World.IsInPool(p) || !PfOwnRouteOk(s, lot, p)) return false;
            pos = p; fwd = f;
            return true;
        }

        // One placement: true = replace (pos, fwd) with the returned spot. how: "reset" / "new pet".
        static bool PfReplace(Sim s, Lot lot, Vector3 at, string how, out Vector3 pos, out Vector3 fwd)
        {
            pos = fwd = Vector3.Invalid;
            string why;
            if (!PfStranded(s, lot, at, out why)) return false;
            int[] c = PatchCounters();
            c[5263]++;
            string who = s.FullName + " (" + s.SimDescription.Species + ", " + (IsPlayerSim(s) ? "household" : "npc") + ") on " + lot.Name + " " + why;
            if (!PfOn(s)) { c[5269]++; PfNote(how + ": would move " + who + " (switch off)"); return false; }
            if (!PfLowSpot(s, lot, out pos, out fwd)) { c[5267]++; PfNote(how + ": " + who + ", no reachable spot by the mailbox, the game's spot kept"); return false; }
            c[how == "reset" ? 5264 : 5265]++;
            PfNote(how + ": " + who + " -> by the mailbox at " + Math.Round(pos.x, 1) + "," + Math.Round(pos.z, 1));
            return true;
        }

        // petlonghome (PetLongHome.cs): true = refuse this spot (the pet could not leave it)
        static bool PfLongHomeRefuse(Sim s, Lot lot, Vector3 pos)
        {
            try
            {
                if (!PfYoungPet(s) || !PfAny()) return false;
                string why;
                if (!PfStranded(s, lot, pos, out why)) return false;
                int[] c = PatchCounters();
                c[5263]++;
                if (!PfOn(s)) { c[5269]++; PfNote("petlonghome: would refuse " + s.FullName + " on " + lot.Name + " " + why + " (switch off)"); return false; }
                c[5266]++;
                PfNote("petlonghome: refused " + s.FullName + " on " + lot.Name + " " + why);
                return true;
            }
            catch (Exception) { PatchCounters()[5262]++; return false; }
        }

        // Up to 8 random outdoor points of the lot (level 0 terrain), each checked like PfLowSpot; the nearest to `near` wins
        static bool PfNearSpot(Sim s, Lot lot, Vector3 near, out Vector3 pos)
        {
            pos = Vector3.Invalid;
            float best = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = lot.GetRandomPosition(false, true);
                if (p == Vector3.Invalid || LotManager.GetLotAtPoint(p) != lot || World.GetRoomId(p) != 0 || World.IsInPool(p)) continue;
                float d = (p - near).LengthSqr();
                if (d >= best || !PfOwnRouteOk(s, lot, p)) continue;
                best = d; pos = p;
            }
            return pos != Vector3.Invalid;
        }

        // PfPutDownHook: a carried puppy or kitten about to be put down where it could not leave
        static void PfPutDownPre(Sim.PutDownPet ia)
        {
            Sim actor = ia.Actor, pet = ia.Target;
            if (actor == null || !actor.IsHuman || !PfYoungPet(pet) || !PfAny()) return;
            if (ia.GetPriority().Level >= InteractionPriorityLevel.UserDirected)
            {
                if (ShortcutOn("petfloorlog")) PfNote("put down asked: " + pet.FullName + " by " + actor.FullName + ", left to EA (player's order)");
                return;
            }
            // EA's own destination (a carry to a spot, e.g. up the porch stairs) is checked like the carrier's position (docs/887 section 6)
            bool set = ia.Destination != Vector3.Invalid;
            Vector3 at = set ? ia.Destination : actor.Position;
            Lot lot = LotManager.GetLotAtPoint(at);
            string why;
            bool stranded = PfStranded(pet, lot, at, out why);
            if (ShortcutOn("petfloorlog"))
                PfNote("put down asked: " + pet.FullName + " by " + actor.FullName + (set ? " to its destination" : "") + " at " + Math.Round(at.x, 1) + "," + Math.Round(at.y, 1) + "," + Math.Round(at.z, 1)
                    + " room " + World.GetRoomId(at) + " on " + (lot == null ? "none" : lot.Name) + ", priority " + ia.GetPriority().Level
                    + ", stranded " + (stranded ? "yes" : "no" + (why != null ? " (" + why + ")" : "")));
            if (!stranded) return;
            int[] c = PatchCounters();
            c[5263]++;
            string who = pet.FullName + " (" + pet.SimDescription.Species + ", " + (IsPlayerSim(pet) ? "household" : "npc") + ") carried by " + actor.FullName + " on " + lot.Name + " " + why;
            if (!PfOn(pet)) { c[5269]++; PfNote("put down: would move " + who + " (switch off)"); return; }
            Vector3 pos, fwd;
            string where = "by the mailbox";
            if (!PfLowSpot(pet, lot, out pos, out fwd)) { where = "on a reachable spot"; if (!PfNearSpot(pet, lot, at, out pos)) { c[5267]++; PfNote("put down: " + who + ", no reachable spot, the game's spot kept"); return; } }
            ia.Destination = pos;
            c[5271]++;
            PfNote("put down: " + who + " -> " + where + " at " + Math.Round(pos.x, 1) + "," + Math.Round(pos.z, 1));
        }

        public class PfPutDownHook
        {
            public bool RunHook()
            {
                try { PfPutDownPre((Sim.PutDownPet)(object)this); }
                catch (Exception) { PatchCounters()[5262]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives Sim.PutDownPet.Run's original body
        }

        // petlonghome (PetLongHome.cs), after PfLongHomeRefuse refused its spot: the spot by the lot's mailbox the pet's own
        // route can leave, in the same scope (switch on for this pet), or false (petlonghome refuses as before)
        static bool PfLongHomeLowSpot(Sim s, Lot lot, out Vector3 pos, out Vector3 fwd)
        {
            pos = fwd = Vector3.Invalid;
            try
            {
                if (!PfYoungPet(s) || lot == null || lot.IsWorldLot || !PfOn(s) || !PfLowSpot(s, lot, out pos, out fwd)) return false;
                PatchCounters()[5270]++;
                PfNote("petlonghome: " + s.FullName + " on " + lot.Name + " -> by the mailbox at " + Math.Round(pos.x, 1) + "," + Math.Round(pos.z, 1));
                return true;
            }
            catch (Exception) { PatchCounters()[5262]++; return false; }
        }

        static string PfWhere(Sim s)
        {
            Lot lot = s.LotCurrent, home = s.LotHome;
            return (IsPlayerSim(s) ? "household" : "npc") + ", at " + (lot == null ? "none" : lot.IsWorldLot ? "street" : lot.Name)
                + (lot != null && lot == home ? " (home)" : "") + " level " + s.Level + " room " + s.RoomId
                + " at " + Math.Round(s.Position.x, 1) + "," + Math.Round(s.Position.y, 1) + "," + Math.Round(s.Position.z, 1)
                + ", doing " + (s.CurrentInteraction != null ? s.CurrentInteraction.GetType().Name : "nothing")
                + (s.Parent != null ? ", held by " + s.Parent.GetType().Name : "");
        }

        static string PfStack()
        {
            System.Diagnostics.StackTrace st = new System.Diagnostics.StackTrace(2, false);
            List<string> f = new List<string>();
            for (int i = 0; i < st.FrameCount && f.Count < 10; i++)
            {
                MethodBase m = st.GetFrame(i).GetMethod();
                if (m == null) continue;
                f.Add((m.DeclaringType != null ? m.DeclaringType.Name + "." : "") + m.Name);
            }
            return string.Join(" < ", f.ToArray());
        }

        // World load: every puppy and kitten, where it stands.
        public static void PetFloorWorldLoad()
        {
            if (!ShortcutOn("petfloorlog")) return;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try { if (PfYoungPet(s)) PfNote("at load " + s.FullName + " (" + s.SimDescription.Species + "), " + PfWhere(s)); }
                catch (Exception) { PatchCounters()[5262]++; }
            }
        }

        // Harness: PetFloorCheck("result"): every puppy and kitten now, with EA's safe-spot verdict and its own route's,
        // the counters and the last events. Plans routes (read-only).
        public static object PetFloorCheck(string what)
        {
            int[] c = PatchCounters();
            List<string> rows = new List<string>();
            int stranded = 0;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try
                {
                    if (!PfYoungPet(s) || !s.InWorld) continue;
                    Lot lot = s.LotCurrent;
                    string v = "";
                    if (lot != null && !lot.IsWorldLot && s.Parent == null)
                    {
                        bool ea = s.IsPointInLotSafelyRoutable(lot, s.Position), own = PfOwnRouteOk(s, lot, s.Position);
                        string why;
                        bool st = PfStranded(s, lot, s.Position, out why);
                        if (st) stranded++;
                        v = ", EA safe " + (ea ? "yes" : "no") + ", own route out " + (own ? "yes" : "no") + (st ? ", STRANDED" : why == "door" ? ", door near" : "");
                    }
                    rows.Add(s.FullName + " (" + s.SimDescription.Species + "), " + PfWhere(s) + v);
                }
                catch (Exception e) { rows.Add("error " + e.GetType().Name); }
            }
            return "petfloor (petfloor " + (ShortcutOn("petfloor") ? "on" : "off") + ", hh " + (ShortcutOn("petfloorhh") ? "on" : "off")
                + "): stranded now " + stranded + "; stranded spots at placements " + c[5263] + ", reset moved " + c[5264] + ", new pet moved " + c[5265]
                + ", petlonghome refused " + c[5266] + ", petlonghome by the mailbox " + c[5270] + ", put-downs moved " + c[5271] + ", no spot " + c[5267] + ", door left " + c[5268] + ", would " + c[5269]
                + ", level changes " + c[5260] + " (up " + c[5261] + "), errors " + c[5262]
                + "; pets: " + string.Join(" | ", rows.ToArray()) + "; events: " + string.Join(" || ", sPfEvents.ToArray());
        }

        public class PfSafeHook
        {
            // EA: a safe spot for a reset (IsInSafeLocation, FindGoodLocation + IsPointInLotSafelyRoutable, front door)
            public bool FindHook(bool forceHome, out Vector3 pos, out Vector3 fwd)
            {
                bool ok = FindOrig(forceHome, out pos, out fwd);
                Sim s = (Sim)(object)this;
                if (!ok || !PfYoungPet(s) || !PfAny()) return ok;
                try
                {
                    Vector3 p, f;
                    if (PfReplace(s, LotManager.GetLotAtPoint(pos), pos, "reset", out p, out f)) { pos = p; fwd = f; }
                }
                catch (Exception) { PatchCounters()[5262]++; }
                return ok;
            }
            public bool FindOrig(bool forceHome, out Vector3 pos, out Vector3 fwd) { pos = fwd = Vector3.Invalid; return false; } // receives Sim.AttemptToFindSafeLocation's original body

            // EA: a new Sim sent home (SimDescription.SendSimHome) is put inside near the front door
            public void MoveHook(Lot lot)
            {
                MoveOrig(lot);
                Sim s = (Sim)(object)this;
                if (!PfYoungPet(s) || !PfAny()) return;
                try
                {
                    Vector3 p, f;
                    if (PfReplace(s, lot, s.Position, "new pet", out p, out f)) { s.SetPosition(p); s.SetForward(f); }
                }
                catch (Exception) { PatchCounters()[5262]++; }
            }
            public void MoveOrig(Lot lot) { } // receives Sim.MoveToRoutablePointInsideNearFrontDoor's original body
        }

        // petfloorlog: a puppy or kitten put into the world above or below level 0 (managed caller)
        public class PfAddHook
        {
            public void AddHook()
            {
                try
                {
                    Sim s = (Sim)(object)this;
                    if (!s.InWorld && PfYoungPet(s) && ShortcutOn("petfloorlog"))
                    {
                        LotLocation l = LotLocation.Invalid;
                        World.GetLotLocation(s.Position, ref l);
                        if (l.mLevel != 0) PfNote("into the world " + s.FullName + " at level " + l.mLevel + " room " + World.GetRoomId(s.Position) + ", " + PfWhere(s) + "; by " + PfStack());
                    }
                }
                catch (Exception) { PatchCounters()[5262]++; }
                AddOrig();
            }
            public void AddOrig() { } // receives Sim.AddToWorld's original body
        }

        // petfloorlog: level changes of puppies and kittens (callers only when the change is synchronous)
        public class PfLevelHook
        {
            public void LevelHook(int level)
            {
                Sim s = (Sim)(object)this;
                int was = -99;
                bool log = false;
                try
                {
                    was = s.Level;
                    log = was != level && PfYoungPet(s) && ShortcutOn("petfloorlog");
                }
                catch (Exception) { PatchCounters()[5262]++; }
                LevelOrig(level);
                if (!log) return;
                try
                {
                    int[] c = PatchCounters();
                    c[5260]++;
                    if (level > was) c[5261]++;
                    PfNote("level " + was + " -> " + level + " " + s.FullName + " (" + s.SimDescription.Species + "), " + PfWhere(s));
                }
                catch (Exception) { PatchCounters()[5262]++; }
            }
            public void LevelOrig(int level) { } // receives Sim.InternalOnSetLevel's original body
        }
    }
}

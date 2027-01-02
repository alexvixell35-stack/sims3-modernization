using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of docs/12785: horsehomespot (HorseHome.cs), lotentrypet (EaBugs500.cs) and petarrivepoint (PetArrivePoint.cs). "make": a woman, a kitten and a
    // horse of a family of their own without a home. "force": everything in a task of its own, ask again until the answer is there. "clean" takes all away.
    // Stand-ins: the three are set down where a trip would begin, and the routes are planned but not walked. The note of a lot about its best way in is set for the
    // test and put back. In lotentrypet's check the routes of woman and kitten are those of people who live there (HhsPlan). No clock, weather or setting of the game is touched.
    public static partial class Fixes
    {
        delegate string HhsStep();

        const string kHhsName = "Hhstester";
        const int kHhsEntry = 125930, kHhsArrive = 125940;
        static readonly List<SimDescription> sHhsMade = new List<SimDescription>();
        static readonly List<Lot> sHhsLots = new List<Lot>();
        static Household sHhsFamily;
        static string sHhsSaid = "", sHhsAsked = "", sHhsCleanKey;
        static bool sHhsBusy;

        static Sim HhsSim(int i) { return i < sHhsMade.Count ? sHhsMade[i].CreatedSim : null; }

        static string HhsMissing()
        {
            for (int i = 0; i < 3; i++)
                if (HhsSim(i) == null || HhsSim(i).HasBeenDestroyed || HhsSim(i).Household != sHhsFamily) return "test Sim " + i + " is not there, \"make\" comes first; verdict: SETUP";
            return sE5LotSpot == null ? "the lot's note about its way in was not found in the game; verdict: SETUP" : null;
        }

        static string HhsMake()
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home == null) return "the played family has no home; verdict: SETUP";
            sHhsFamily = Household.Create();
            sHhsFamily.Name = kHhsName;
            sHhsMade.Add(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue));
            sHhsMade.Add(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat));
            sHhsMade.Add(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse));
            string[] first = { "Ada", "Mia", "Luna" };
            string line = "";
            bool all = true;
            for (int i = 0; i < 3; i++)
            {
                sHhsMade[i].FirstName = first[i];
                sHhsMade[i].LastName = kHhsName;
                sHhsFamily.Add(sHhsMade[i]);
                Sim s = sHhsMade[i].Instantiate(home.EntryPoint());
                if (s != null) s.Autonomy.IncrementAutonomyDisabled();
                bool there = s != null && s.Household == sHhsFamily;
                all &= there;
                line += first[i] + " " + there + ", ";
            }
            all &= HhsSim(1) != null && HhsSim(1).IsKitten && HhsSim(2) != null && HhsSim(2).IsHorse;
            return line + "ready " + all;
        }

        // Lots that refused horses again and again in the logs (they are in Appaloosa Plains).
        static readonly string[] kHhsNames = { "Painted Lady", "Park Vista", "Turnkey Trot", "Playa Vista" };

        static bool HhsNamed(Lot lot)
        {
            string name = lot.Name ?? "";
            for (int i = 0; i < kHhsNames.Length; i++) if (name.IndexOf(kHhsNames[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        static bool HhsBefore(Lot a, Lot b, Vector3 home)
        {
            if (HhsNamed(a) != HhsNamed(b)) return HhsNamed(a);
            return HhsFlat(a.Position, home) <= HhsFlat(b.Position, home);
        }

        // Lots without flats, boats or diving: those of the logs first, then the nearest to the played home.
        static void HhsFind(bool community)
        {
            sHhsLots.Clear();
            Lot home = Household.ActiveHousehold.LotHome;
            foreach (Lot lot in LotManager.Lots)
            {
                if (lot == null || lot.IsWorldLot || lot.Corners == null || lot.IsDivingLot || lot.IsHouseboatLot() || !HouseboatOk(lot) || lot.HasVirtualResidentialSlots || lot.BuildableShells.Length > 0) continue;
                if (lot.CommercialLotSubType == CommercialLotSubType.kEP10_Resort || (community && !lot.IsCommunityLot && !HhsNamed(lot))) continue;
                int at = 0;
                while (at < sHhsLots.Count && HhsBefore(sHhsLots[at], lot, home.Position)) at++;
                sHhsLots.Insert(at, lot);
            }
        }

        static bool HhsPut(Sim s, Vector3 near)
        {
            Vector3 pos, fwd;
            if (near == Vector3.Invalid || !GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out pos, out fwd) || HhsFlat(pos, near) > 12f) return false;
            PlaceSim(s, pos, fwd);
            return true;
        }

        static void HhsNote(Lot lot, bool valid, Vector3 spot)
        {
            lot.BestRouteIntoLotLocationValidated = valid;
            sE5LotSpot.SetValue(lot, spot);
        }

        // The game's own call, on a new route. True: a route was found, and end is where it ends.
        // "family": the route of somebody who lives there. For anyone else the game shuts every door of a home until they are greeted (SimRoutingComponent.
        // AboutToPlanRouteCallback). Only this route is told so: nobody is greeted or moved in, and a lock on a door still counts.
        static bool HhsPlan(Lot lot, Sim s, bool family, out Vector3 end)
        {
            Route r = s.CreateRoute();
            r.IgnoreGreetedStatusOnLot = family;
            lot.PlanRouteIntoLot(r, true, s);
            end = r.PlanResult.Succeeded() ? r.GetDestPoint() : Vector3.Invalid;
            return end != Vector3.Invalid;
        }

        static string HhsEnd(Lot lot, Sim s, out bool inside)
        {
            Vector3 end;
            inside = false;
            if (!HhsPlan(lot, s, true, out end)) return "no route";
            LotLocation l = LotLocation.Invalid;
            inside = World.GetLotLocation(end, ref l) == lot.LotId && !LotManager.RoomIdIsOutside(l.mRoom);
            Mailbox box = lot.FindMailbox();
            return (inside ? "inside" : "outside") + ", " + HhsFlat(end, box.Position).ToString("0.0") + " m from the mailbox";
        }

        // ---- lotentrypet ---------------------------------------------------------------------------------------------------
        static string HhsEntryForce()
        {
            string miss = HhsMissing();
            if (miss != null) return miss;
            HhsFind(false);
            string last = "none tried";
            int tried = 0, noDoor = 0, ground = 0, locked = 0, noPlace = 0, womanOut = 0;
            for (int i = 0; i < sHhsLots.Count && tried < 25; i++)
            {
                Lot lot = sHhsLots[i];
                Door door = lot.FindFrontDoor();
                int level = 0;
                Vector3 behind = door == null || lot.FindMailbox() == null ? Vector3.Invalid : HhsBehind(door, out level);
                if (behind == Vector3.Invalid) { noDoor++; continue; }
                if (level == 0) { ground++; continue; }
                if (!door.IsAllowedThrough(HhsSim(0)) || !door.IsAllowedThrough(HhsSim(1))) { locked++; continue; }
                Vector3 start = HhsStart(lot, 0, Vector3.Zero);
                if (!HhsPut(HhsSim(0), start) || !HhsPut(HhsSim(1), start)) { noPlace++; continue; }
                tried++;
                bool alone, done;
                string line = HhsEntryLot(lot, behind, level, out alone, out done);
                if (done) return line;
                if (!alone) womanOut++;
                last = line;
                Simulator.Sleep(1);
            }
            return "no house that lets a woman in and keeps a kitten out, tried " + tried + " (woman kept out " + womanOut + ", kitten got in " + (tried - womanOut) + "), passed over: no front door or mailbox "
                + noDoor + ", ground floor " + ground + ", door locked " + locked + ", no place at the mailbox " + noPlace + "; last: " + last + "; verdict: SETUP";
        }

        // The game's plan to the place behind the front door alone, without its second plan to the mailbox: why it fails.
        static string HhsDoorPlan(Lot lot, Vector3 behind, Sim s, bool family)
        {
            Route r = s.CreateRoute();
            r.IgnoreGreetedStatusOnLot = family;
            r.PlanToPointRadius(behind, 2f, RouteOrientationPreference.NoPreference, lot.LotId, new int[1] { World.GetRoomId(behind) });
            return r.PlanResult.mType.ToString();
        }

        static string HhsEntryLot(Lot lot, Vector3 behind, int level, out bool alone, out bool done)
        {
            int[] c = PatchCounters();
            bool was = lot.BestRouteIntoLotLocationValidated;
            Vector3 spot = (Vector3)sE5LotSpot.GetValue(lot);
            bool kitten = false, after = false;
            alone = false;
            string a, k = "", w = "";
            int off0 = 0, on0 = 0, err0 = 0;
            try
            {
                HhsNote(lot, false, Vector3.Invalid);
                a = HhsEnd(lot, HhsSim(0), out alone);
                if (alone)
                {
                    HhsNote(lot, false, Vector3.Invalid);
                    off0 = c[4027]; on0 = c[4026]; err0 = c[4028];
                    k = HhsEnd(lot, HhsSim(1), out kitten);
                    c[kHhsEntry] += c[4027] - off0; c[kHhsEntry + 1] += c[4026] - on0; c[kHhsEntry + 2] += c[4028] - err0;
                    if (!kitten) w = HhsEnd(lot, HhsSim(0), out after);
                }
            }
            finally { HhsNote(lot, was, spot); }
            done = alone && !kitten;
            bool on = ShortcutOn("lotentrypet");
            return lot.Name + ", floor " + level + ": woman first: " + a + "; kitten first: " + k + "; woman after the kitten: " + w
                + "; front door alone: woman as a stranger " + HhsDoorPlan(lot, behind, HhsSim(0), false) + ", as family " + HhsDoorPlan(lot, behind, HhsSim(0), true)
                + ", kitten as family " + HhsDoorPlan(lot, behind, HhsSim(1), true)
                + (done ? "; verdict: " + (!after ? "BROKEN" : on ? "FIXED" : "NOBUG") : "");
        }

        // ---- petarrivepoint ------------------------------------------------------------------------------------------------
        static string HhsArriveForce()
        {
            string miss = HhsMissing();
            if (miss != null) return miss;
            HhsFind(false);
            string last = "none tried";
            sHhsOpen = 0;
            sHhsOpenBy = "";
            int tried = 0;
            for (int pass = 0; pass < 2; pass++)  // first a house with a pool or a closed room (a stable) the horse may enter: that is no way into the house
                for (int i = 0; i < sHhsLots.Count && tried < 6 * (pass + 1); i++)
                {
                    Lot lot = sHhsLots[i];
                    string beside;
                    bool indoors;
                    Vector3 behind = HhsShut(lot, pass == 0, out beside, out indoors);
                    if (behind == Vector3.Invalid || indoors != (pass == 0) || !HhsPut(HhsSim(2), HhsStart(lot, 0, Vector3.Zero))) continue;
                    tried++;
                    bool done;
                    string line = HhsArriveLot(lot, behind, out done);
                    if (done) return HhsSkipped() + "other rooms open to the horse there: " + (beside.Length > 0 ? beside : "none") + "; " + line;
                    last = line;
                    Simulator.Sleep(1);
                }
            return HhsSkipped() + "no house with a yard that keeps the horse out, tried " + tried + ", last: " + last + "; verdict: SETUP";
        }

        static int sHhsOpen;
        static string sHhsOpenBy = "";

        static string HhsSkipped() { return "houses passed over for another way in: " + sHhsOpen + (sHhsOpen > 0 ? " (" + sHhsOpenBy + ")" : "") + "; "; }

        // The place behind the front door of a house that lets the horse in nowhere, else Invalid. "beside": the other rooms it may enter, each with its kind and what it enters through.
        // "indoors": one of them is a pool or a closed room, not only a fenced yard.
        static Vector3 HhsShut(Lot lot, bool count, out string beside, out bool indoors)
        {
            beside = "";
            indoors = false;
            Sim horse = HhsSim(2);
            Door door = lot.FindFrontDoor();
            if (door == null || lot.FindMailbox() == null || door.IsAllowedThrough(horse)) return Vector3.Invalid;
            int level;
            Vector3 behind = HhsBehind(door, out level);
            if (behind == Vector3.Invalid) return behind;
            List<int> reached = new List<int>();
            List<IPortalConnectionObject> by = new List<IPortalConnectionObject>();
            IPortalConnectionObject way = PapWayInto(lot, horse, World.GetRoomId(behind), reached, by);
            if (way != null)
            {
                if (count && sHhsOpen++ < 6) sHhsOpenBy += (sHhsOpenBy.Length > 0 ? ", " : "") + lot.Name + " by " + way.GetType().Name;
                return Vector3.Invalid;
            }
            for (int i = 0; i < reached.Count; i++)
            {
                string kind = HhsKind(lot, reached[i]), one = kind + " by " + by[i].GetType().Name;
                indoors |= kind == kHhsPool || kind == kHhsClosed;
                if (beside.Length < 120 && beside.IndexOf(one, StringComparison.Ordinal) < 0) beside += (beside.Length > 0 ? ", " : "") + one;
            }
            return behind;
        }

        const string kHhsPool = "pool", kHhsClosed = "closed room";

        // A fenced yard is a room for placing things but not for light. Only doors and gates tell both; a room without one stays unknown.
        static string HhsKind(Lot lot, int room)
        {
            if (Array.IndexOf(World.GetPoolRooms(lot.LotId), room) >= 0) return kHhsPool;
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                int[] rooms = d.GetRoomConnections(eRoomDefinition.PlacementBlocking), light = d.GetRoomConnections(eRoomDefinition.LightBlocking);
                for (int i = 0; rooms != null && light != null && i < rooms.Length && i < light.Length; i++)
                    if (rooms[i] == room && light[i] != kPapNoRoom) return light[i] == 0 ? "fenced yard" : kHhsClosed;
            }
            return "room of unknown kind";
        }

        static bool HhsRing(Lot lot, Vector3 p, out string how)
        {
            Route r = HhsSim(2).CreateRoute();
            r.PlanToPointRadialRange(p, 1f, 3f, RouteDistancePreference.PreferFurthestFromRouteDestination, RouteOrientationPreference.NoPreference, lot.LotId, new int[1] { World.GetRoomId(p) });
            how = r.PlanResult.mType.ToString();
            return r.PlanResult.Succeeded();
        }

        // Whether the game plans to the noted place cannot be seen when that plan fails: a mark in the yard, which the horse can reach, takes the place of the door.
        // Not in a fenced yard: that is a room of its own, and with a gate for the horse the game's plan to the mark would rightly stay.
        static string HhsArriveLot(Lot lot, Vector3 behind, out bool done)
        {
            done = false;
            int[] c = PatchCounters();
            Vector3 box = lot.FindMailbox().Position, mark = Vector3.Invalid, real, end;
            string how, way;
            bool open = HhsRing(lot, behind, out how);
            for (int i = 0; i < 4 && mark == Vector3.Invalid; i++)
            {
                Vector3 p = HhsEdge(lot, i);
                if (p != Vector3.Invalid && LotManager.RoomIdIsOutside(World.GetRoomId(p)) && HhsFlat(p, box) > 10f && HhsRing(lot, p, out way)) mark = p;
            }
            string line = lot.Name + ": way behind the front door alone: " + how + ", mark in the yard " + (mark != Vector3.Invalid);
            if (open || mark == Vector3.Invalid) return line;
            bool was = lot.BestRouteIntoLotLocationValidated, home, there;
            Vector3 spot = (Vector3)sE5LotSpot.GetValue(lot);
            int on0 = c[4170], err0 = c[4173];
            try
            {
                HhsNote(lot, true, behind);
                home = HhsPlan(lot, HhsSim(2), false, out real);
                HhsNote(lot, true, mark);
                there = HhsPlan(lot, HhsSim(2), false, out end);
            }
            finally { HhsNote(lot, was, spot); }
            float toBox = home ? HhsFlat(real, box) : -1f, toMark = there ? HhsFlat(end, mark) : -1f, markBox = there ? HhsFlat(end, box) : -1f;
            bool first = there && toMark < 4f, skipped = there && markBox < 7f;
            if (first) c[kHhsArrive]++;
            c[kHhsArrive + 1] += c[4170] - on0; c[kHhsArrive + 2] += c[4173] - err0;
            done = home && toBox < 7f;
            line += "; horse ends " + toBox.ToString("0.0") + " m from the mailbox; with the mark it ends " + toMark.ToString("0.0") + " m from the mark, " + markBox.ToString("0.0")
                + " m from the mailbox, useless plan made " + first;
            return line + (done ? "; verdict: " + (first ? "BROKEN" : !skipped ? "WRONG" : ShortcutOn("petarrivepoint") ? "FIXED" : "NOBUG") : "");
        }

        // ---- horsehomespot -------------------------------------------------------------------------------------------------
        static void HhsForget(Lot lot) { sSpotVerdicts.Remove(lot.LotId); sHhsNone.Clear(); }

        // One search from one start, without what the lot remembers: what it gave, and how high the place lies over the ground.
        static bool HhsTry(Lot lot, Vector3 near, out string said)
        {
            said = "none";
            if (near == Vector3.Invalid) return false;
            Vector3 pos, fwd;
            HhsTurn(HhsSim(2));
            HhsForget(lot);
            bool place = GlobalFunctions.FindGoodLocation(HhsSim(2), SafeSpotParams(near, SafeSpotRadiusOn(HhsSim(2))), out pos, out fwd);
            said = !place ? "no place" : (pos.y - World.GetTerrainHeight(pos.x, pos.z)).ToString("0.0") + " m up";
            bool ok = SafeSpot(HhsSim(2), lot, near, out pos, out fwd, "horsehome check", false);
            said += ok ? " good" : " refused";
            Simulator.Sleep(2);  // the checks of a place have a limit per moment
            return ok;
        }

        static bool HhsHidden(Lot lot) { return FarFromViewers(lot.Position) && FarFromViewers(lot.EntryPoint()) && UfGoalUnseen(lot.EntryPoint()); }

        // Sets the horse down on the unseen lot farthest from that one.
        static bool HhsPark(Lot from)
        {
            Lot best = null;
            float far = Instantiator.kPetLongHomeMeters + 20f;
            for (int i = 0; i < sHhsLots.Count; i++)
            {
                float d = HhsFlat(sHhsLots[i].Position, from.Position);
                if (d <= far || !HhsHidden(sHhsLots[i]) || HhsStart(sHhsLots[i], 2, sHhsLots[i].EntryPoint()) == Vector3.Invalid) continue;
                best = sHhsLots[i];
                far = d;
            }
            return best != null && HhsPut(HhsSim(2), HhsStart(best, 2, best.EntryPoint())) && TownieUnseen(HhsSim(2), null);
        }

        static string HhsSpotForce()
        {
            string miss = HhsMissing();
            if (miss != null) return miss;
            string table = "", verdict = null;
            int tried = 0, cured = 0;
            for (int pass = 0; pass < 2 && verdict == null; pass++)  // the lots of the logs (all of them) and community lots, then homes; a community lot by the whole trip, a home by the search alone
            {
                HhsFind(pass == 0);
                for (int i = 0; i < sHhsLots.Count && (verdict == null || HhsNamed(sHhsLots[i])) && tried < 14 * (pass + 1); i++)
                {
                    Lot lot = sHhsLots[i];
                    if (lot == Household.ActiveHouseholdLot || (pass == 1 && (lot.IsCommunityLot || HhsNamed(lot))) || !HhsHidden(lot)) continue;
                    if (!HhsPark(lot)) continue;
                    tried++;
                    string door, other = "";
                    if (HhsTry(lot, lot.EntryPoint(), out door))
                    {
                        if (HhsNamed(lot)) table += lot.Name + ": usual start " + door + "; ";
                        continue;
                    }
                    bool better = false;
                    for (int k = 0; k < kHhsFrom.Length && !better; k++)
                    {
                        string said;
                        better = HhsTry(lot, HhsStart(lot, k, lot.EntryPoint()), out said);
                        other += ", " + kHhsFrom[k] + " " + said;
                    }
                    if (table.Length < 420 || HhsNamed(lot)) table += lot.Name + ": usual start " + door + other + "; ";
                    if (!better) continue;
                    cured++;
                    if (verdict == null) verdict = HhsTrip(lot, lot.IsCommunityLot);
                }
            }
            HhsForgetAll();
            return "looked at " + tried + " lots; " + table + (verdict ?? "no lot where another start helps; verdict: " + (ShortcutOn("horsehomespot") ? "SETUP" : "NOBUG"));
        }

        static void HhsForgetAll() { for (int i = 0; i < sHhsLots.Count; i++) sSpotVerdicts.Remove(sHhsLots[i].LotId); sHhsNone.Clear(); }

        static string HhsTrip(Lot lot, bool whole)
        {
            Sim horse = HhsSim(2);
            HhsForget(lot);
            if (!HhsPark(lot)) return null;
            HhsTurn(horse);
            bool there;
            float far = HhsFlat(horse.Position, lot.Position);
            if (whole)
            {
                PlhBefore(horse, lot, null, "visit");
                sPlh.Done(horse.ObjectId.Value);
                there = LotManager.GetLotAtPoint(horse.Position) == lot;
            }
            else
            {
                Vector3 pos, fwd;
                there = HhsSpot(horse, lot, lot.EntryPoint(), out pos, out fwd) && LotManager.GetLotAtPoint(pos) == lot;
            }
            return "horse " + far.ToString("0") + " m away " + (whole ? "visits " : "looks for a place at ") + lot.Name + ", set down there " + there
                + "; verdict: " + (!there ? "BROKEN" : ShortcutOn("horsehomespot") ? "FIXED" : "NOBUG");
        }

        // ---- clean and the calls -------------------------------------------------------------------------------------------
        static string HhsClean()
        {
            int bad = 0, n = sHhsMade.Count;
            for (int i = n - 1; i >= 0; i--)
                try
                {
                    SimDescription d = sHhsMade[i];
                    Sim s = d.CreatedSim;
                    if (d.Household != null) d.Household.Remove(d);  // the last one takes the test family along
                    if (s != null && !s.HasBeenDestroyed) { MovedSims().Remove(s.FullName); s.Destroy(); }
                    d.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; DiagLine("horsehome clean: " + e.GetType().Name + " " + e.Message + " " + e.StackTrace); }
            sHhsMade.Clear();
            sHhsLots.Clear();
            sHhsFamily = null;
            sHhsSaid = "";
            sHhsAsked = "";
            return "cleaned " + n + " test Sims, failed " + bad;
        }

        static object HhsCheck(string sw, string what, int slot, HhsStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sHhsBusy)
            {
                if (what == "clean" && sHhsAsked != key) sHhsCleanKey = key;
                return head + "running";
            }
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word";
            if (sHhsSaid.Length > 0 && sHhsAsked == key) return head + sHhsSaid;
            sHhsBusy = true;
            sHhsCleanKey = null;
            sHhsAsked = key;
            sHhsSaid = "";
            Simulator.AddObject(new LoopTask(delegate
            {
                try
                {
                    HhsRun(head, key, what, slot, force);
                    if (sHhsCleanKey != null) HhsRun("horsehome clean at the end of the step: ", sHhsCleanKey, "clean", slot, null);
                }
                finally { sHhsBusy = false; }
            }));
            return head + "running";
        }

        static void HhsRun(string head, string key, string what, int slot, HhsStep force)
        {
            string r;
            try
            {
                if (what == "clean") r = HhsClean();
                else if (what == "make") { HhsClean(); r = HhsMake(); }
                else
                {
                    int[] c = PatchCounters();
                    c[slot] = c[slot + 1] = c[slot + 2] = 0;
                    r = force();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sHhsSaid = r;
            sHhsAsked = key;
            DiagLine(head + r);
        }

        public static object HorseHomeSpotCheck(string what) { return HhsCheck("horsehomespot", what, kHhsSpot, HhsSpotForce); }
        public static object LotEntryFirstCheck(string what) { return HhsCheck("lotentrypet", what, kHhsEntry, HhsEntryForce); }
        public static object PetArriveCheck(string what) { return HhsCheck("petarrivepoint", what, kHhsArrive, HhsArriveForce); }
    }
}

using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Harness check of DismountRoom.cs (docs/12804). "make": a horse and its rider, a family of their own without a home, are set down 25 m or more from a building of
    // the town. The building is chosen by the game's own questions: the place for getting off near a thing indoors, the rider's way there, and the horse's plans back
    // along that way. It counts when at least kDmrRepeats plans go to a room that has already answered "locked" and a later plan outdoors works. The same place is tried
    // first in the second arm. "force": the game's own order Dismount with "go here" indoors as the next order, what a player's click gives; every point the horse asks
    // for is written down by the hook in both arms. "clean" takes horse and rider away.
    public static partial class Fixes
    {
        const string kDmrName = "Dmrtester";
        const int kDmrWait = 900, kDmrRepeats = 4, kDmrTrials = 160, kDmrPerLot = 4, kDmrPlans = 60, kDmrSearchMs = 600000;  // the search ends well before the repro stops asking (900 s)
        static SimDescription sDmrHorse, sDmrRider;
        static Vector3 sDmrStart, sDmrGoal;   // kept for the second arm
        static Vector3 sDmrOffPlace;
        static bool sDmrHavePlace, sDmrHaveOff, sDmrBusy;
        static string sDmrSaid = "", sDmrAsked = "";
        static int sDmrMost;  // most repeats any refused target had

        // "make", "force" and "clean" run in a task of their own; ask again until the answer is there.
        public static object DismountRoomCheck(string what)
        {
            bool on = ShortcutOn("dismountroom");
            string head = "dismountroom " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (sDmrBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + kDmr + "=" + c[kDmr] + ", left out " + (kDmr + 1) + "=" + c[kDmr + 1] + ", errors " + (kDmr + 2) + "=" + c[kDmr + 2] + ", locked rooms " + (kDmr + 3) + "=" + c[kDmr + 3];
                DiagLine(line);
                return line;
            }
            if (sDmrSaid.Length > 0 && sDmrAsked == key) return head + sDmrSaid;
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word; verdict: SETUP";
            sDmrBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { DmrRun(head, key, what, on); }
                finally { sDmrBusy = false; }
            }));
            return head + "running";
        }

        static void DmrRun(string head, string key, string what, bool on)
        {
            string r;
            try { r = what == "clean" ? DmrClean() : what == "make" ? DmrMake() : DmrForce(on); }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "error: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
            sDmrSaid = r;
            sDmrAsked = key;
            DiagLine(head + r);
        }

        static Sim DmrSim(SimDescription d)
        {
            Sim s = d != null ? d.CreatedSim : null;
            return s == null || s.HasBeenDestroyed ? null : s;
        }

        static void DmrStill(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < kDmrWait && !s.HasBeenDestroyed && s.InteractionQueue.Count > 0; i++) Simulator.Sleep(1);
        }

        static string DmrClean()
        {
            sDmrWatch = null;
            sDmrSeen.Clear();
            Sim rider = DmrSim(sDmrRider), horse = DmrSim(sDmrHorse);
            SimDescription[] both = new SimDescription[] { sDmrRider, sDmrHorse };
            sDmrRider = sDmrHorse = null;
            if (rider != null)
            {
                DmrStill(rider);
                if (rider.Posture is RidingPosture && horse != null) { rider.UnParent(); RidingPosture.PostDismount(rider, horse); }
            }
            foreach (Sim s in new Sim[] { rider, horse })
            {
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.SetObjectToReset();
            }
            Simulator.Sleep(10);
            foreach (SimDescription d in both)
            {
                if (d == null) continue;
                Sim s = DmrSim(d);
                if (d.Household != null) d.Household.Remove(d);
                if (s != null) s.Destroy();
            }
            return "test horse and rider taken away, failed 0";
        }

        static Sim DmrBorn(SimDescription d, string name, Household family, Vector3 at)
        {
            d.FirstName = name;
            d.LastName = kDmrName;
            family.Add(d);
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static bool DmrMounted(Sim rider, Sim horse) { return rider.Parent == horse && rider.IsInRidingPosture && horse.IsInBeingRiddenPosture; }

        // Puts the rider on the horse where it stands, with the game's own test order: no walk, no jig. Null = she rides.
        static string DmrMount(Sim rider, Sim horse)
        {
            rider.Motives.MaxEverything();
            horse.Motives.MaxEverything();
            horse.BuffManager.RemoveElement(BuffNames.PetSkillFatigue);  // a tired horse is refused
            DmrStill(rider);
            DmrStill(horse);
            Vector3 fore = horse.ForwardVector;
            rider.SetPosition(horse.Position + new Vector3(fore.z, 0f, -fore.x));
            Simulator.Sleep(5);
            InteractionInstance up = Sim.Debug_Mount.Singleton.CreateInstance(horse, rider, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!rider.InteractionQueue.Add(up)) return "the order to mount was not taken";
            for (int i = 0; i < kDmrWait && !(DmrMounted(rider, horse) && rider.InteractionQueue.Count == 0); i++) Simulator.Sleep(1);
            return DmrMounted(rider, horse) ? null : "the rider did not get on the horse";
        }

        // Community lots first (their doors are open to everybody), then the played family's home.
        static List<Lot> DmrLots()
        {
            List<Lot> lots = new List<Lot>();
            foreach (Lot l in LotManager.AllLots)
                if (!l.IsWorldLot && l.IsCommunityLot && !l.IsHouseboatLot() && !l.IsDivingLot) lots.Add(l);
            if (Household.ActiveHousehold != null && Household.ActiveHousehold.LotHome != null) lots.Add(Household.ActiveHousehold.LotHome);
            return lots;
        }

        // In every room of this lot the thing farthest from any door of its floor; the deepest rooms first, kDmrPerLot at most.
        static List<Vector3> DmrRooms(Lot lot)
        {
            List<CommonDoor> doors = new List<CommonDoor>(lot.GetObjects<CommonDoor>());
            List<string> rooms = new List<string>();
            List<float> deep = new List<float>();
            List<Vector3> at = new List<Vector3>();
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                if (o is Sim || o is CommonDoor || o.InInventory || o.Parent != null || o.RoomId <= 0) continue;
                string room = DmrRoomAt(o.Position);
                if (room == null) continue;
                float far = float.MaxValue;
                foreach (CommonDoor door in doors)
                    if (door.Level == o.Level) far = Math.Min(far, DmrFlat(door.Position, o.Position));
                if (far == float.MaxValue) continue;  // no door on this floor
                int had = rooms.IndexOf(room);
                if (had >= 0)
                {
                    if (far <= deep[had]) continue;
                    rooms.RemoveAt(had);
                    deep.RemoveAt(had);
                    at.RemoveAt(had);
                }
                int to = 0;
                while (to < deep.Count && deep[to] >= far) to++;
                rooms.Insert(to, room);
                deep.Insert(to, far);
                at.Insert(to, o.Position);
            }
            if (at.Count > kDmrPerLot) at.RemoveRange(kDmrPerLot, at.Count - kDmrPerLot);
            return at;
        }

        static void DmrCount(Dictionary<string, int> refused, string why)
        {
            int n;
            refused.TryGetValue(why, out n);
            refused[why] = n + 1;
        }

        // A free place outdoors for the horse, 25 to 60 m outside the corner circle of the lot.
        static bool DmrStand(Sim horse, Lot lot, int side)
        {
            Vector3 mid = lot.GetCenterPosition(), out1 = lot.Corners[side] - mid;
            float far = (float)Math.Sqrt(out1.x * out1.x + out1.z * out1.z);
            if (far < 1f) return false;
            Vector3 at = mid + out1 * ((far + 25f) / far);
            at.y = World.GetTerrainHeight(at.x, at.z);
            return GlobalFunctions.PlaceAtGoodLocation(horse, new World.FindGoodLocationParams(at), false) && World.IsPositionOutside(horse.Position)
                && DmrFlat(horse.Position, at) < 35f;
        }

        static float DmrFlat(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return (float)Math.Sqrt(x * x + z * z); }

        // Refusals that do not hang on the side of the lot the horse stands on: the target is not asked again from another side.
        const string kDmrNoPlace = "no place for the pair", kDmrOutdoors = "place for the pair outdoors", kDmrHorseIn = "the horse gets in";

        // The game's own search, asked beforehand. Null = this target shows the fault; else why not.
        static string DmrTrial(Sim rider, Sim horse, Vector3 goal)
        {
            SocialJigTwoPersonMountHorse jig = GlobalFunctions.CreateObjectOutOfWorld("horseMountDismountJig", ProductVersion.EP5) as SocialJigTwoPersonMountHorse;
            if (jig == null) return "no jig";
            try
            {
                jig.RegisterParticipants(rider, horse);
                jig.AddToWorld();
                Vector3 at = World.SnapToFloor(goal), fore = horse.ForwardVector;
                if (!jig.TryPlaceAtGoodLocationNearbyAndSetSide(ref at, ref fore, GlobalFunctions.FindGoodLocationStrategies.All)) return kDmrNoPlace;
                if (DmrRoomAt(at) == null) return kDmrOutdoors;
                Route walk = rider.CreateRoute();
                walk.AddObjectToIgnoreForRoute(jig.ObjectId);
                if (!walk.PlanToSlotFromPoint(horse.Position, jig, jig.GetSlotForActor(horse)).Succeeded()) return "rider has no way in";
                Route ride = horse.CreateRoute();
                ride.AddObjectToIgnoreForRoute(jig.ObjectId);
                List<string> locked = new List<string>();
                int node = 0, again = 0, plans = 0;
                for (float d = walk.GetRouteLength(); d > 0f && plans < kDmrPlans; d -= 2f)
                {
                    Vector3 p = walk.GetPointAtDistanceOnRoute(d, ref fore, ref node);
                    string room = DmrRoomAt(p);
                    plans++;
                    RoutePlanResult r = ride.PlanToPoint(p);
                    if (r.Succeeded())
                    {
                        if (room != null) return kDmrHorseIn;
                        if (again >= kDmrRepeats) return null;
                        sDmrMost = Math.Max(sDmrMost, again);
                        return "too few repeats";
                    }
                    if (room == null || r.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) continue;
                    if (locked.Contains(room)) again++;
                    else locked.Add(room);
                }
                return "the horse has no way near";
            }
            finally { jig.Destroy(); }
        }

        static string DmrMake()
        {
            DmrClean();
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; verdict: SETUP";
            List<Lot> lots = DmrLots();
            if (lots.Count == 0) return "no lot; verdict: SETUP";
            sDmrHorse = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
            sDmrRider = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (sDmrHorse == null || sDmrRider == null) return "no horse or rider made; verdict: SETUP";
            Household family = Household.Create();
            family.Name = kDmrName;
            Sim horse = DmrBorn(sDmrHorse, "Dora", family, lots[0].GetCenterPosition()), rider = DmrBorn(sDmrRider, "Dina", family, lots[0].GetCenterPosition());
            if (horse == null || rider == null) return "no horse or rider placed; verdict: SETUP";
            horse.TraitManager.RemoveAllElements();  // an untrained horse is not ridden
            Skill riding = rider.SkillManager.AddElement(SkillNames.Riding);
            if (riding == null) return "no riding skill; verdict: SETUP";
            riding.ForceSkillLevelUp(6);
            Relationship.Get(rider, horse, true).LTR.UpdateLiking(90f);
            Simulator.Sleep(10);
            int trials = 0, t0 = System.Environment.TickCount;
            string where = null;
            sDmrMost = 0;
            if (sDmrHavePlace)
            {
                horse.SetPosition(sDmrStart);
                Simulator.Sleep(5);
                string not = DmrTrial(rider, horse, sDmrGoal);
                if (not != null) return "the place of the first arm no longer works: " + not + "; verdict: SETUP";
                where = "the place of the first arm";
            }
            // every lot from one side first, then from the next side
            Dictionary<string, int> refused = new Dictionary<string, int>();
            List<Vector3>[] targets = new List<Vector3>[lots.Count];
            for (int turn = 0; where == null && turn < 4 * lots.Count && trials < kDmrTrials && System.Environment.TickCount - t0 < kDmrSearchMs; turn++)
            {
                int n = turn % lots.Count;
                if (targets[n] == null)
                {
                    targets[n] = DmrRooms(lots[n]);
                    Simulator.Sleep(0u);
                    if (targets[n].Count == 0) DmrCount(refused, "lot without a room");
                }
                List<Vector3> rooms = targets[n];
                if (rooms.Count == 0) continue;
                if (!DmrStand(horse, lots[n], turn / lots.Count)) { DmrCount(refused, "no place for the horse"); continue; }
                Simulator.Sleep(5);
                for (int i = 0; i < rooms.Count && trials < kDmrTrials && System.Environment.TickCount - t0 < kDmrSearchMs; i++)
                {
                    Vector3 goal = rooms[i];
                    trials++;
                    string no = DmrTrial(rider, horse, goal);
                    Simulator.Sleep(1);
                    if (no != null)
                    {
                        DmrCount(refused, no);
                        if (no == kDmrNoPlace || no == kDmrOutdoors || no == kDmrHorseIn) rooms.RemoveAt(i--);
                        continue;
                    }
                    sDmrStart = horse.Position;
                    sDmrGoal = goal;
                    sDmrHavePlace = true;
                    where = lots[n].CommercialLotSubType.ToString();
                    break;
                }
            }
            if (where == null)
            {
                string why = "";
                foreach (KeyValuePair<string, int> k in refused) why += ", " + k.Key + " " + k.Value;
                return "no building in " + trials + " tries on " + lots.Count + " lots shows it" + why + ", most repeats " + sDmrMost + "; verdict: SETUP";
            }
            string bad = DmrMount(rider, horse);
            if (bad != null) return bad + "; verdict: SETUP";
            return "ready True, at " + where + ", tries " + trials + ", target " + DmrFlat(horse.Position, sDmrGoal).ToString("0") + " m away in room " + DmrRoomAt(sDmrGoal);
        }

        static string DmrForce(bool on)
        {
            Sim rider = DmrSim(sDmrRider), horse = DmrSim(sDmrHorse);
            if (rider == null || horse == null || !DmrMounted(rider, horse)) return "nobody rides; verdict: SETUP";
            if (!on) sDmrHaveOff = false;
            InteractionPriority order = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            Terrain.GoHere go = Terrain.GoHere.GetSingleton(rider, sDmrGoal).CreateInstance(Terrain.Singleton, rider, order, false, true) as Terrain.GoHere;
            Sim.Dismount down = Sim.Dismount.Singleton.CreateInstance(horse, rider, order, false, true) as Sim.Dismount;
            if (go == null || down == null) return "no orders made; verdict: SETUP";
            go.SetDestination(sDmrGoal, false);
            down.NextInteraction = go;
            sDmrSeen.Clear();
            sDmrWatch = horse;
            long start = 0, end = 0;
            Vector3 place = Vector3.OutOfWorld;
            bool began = false;
            try
            {
                if (!rider.InteractionQueue.Add(down)) return "the order to dismount was not taken; verdict: SETUP";
                for (int i = 0; i < 4 * kDmrWait && !horse.HasBeenDestroyed; i++)
                {
                    Sim.BeingDismounted off = horse.CurrentInteraction as Sim.BeingDismounted;
                    if (off != null)
                    {
                        if (!began) { began = true; start = SimClock.CurrentTicks; }
                        if (off.SocialJig != null) place = off.SocialJig.Position;
                    }
                    // the search is over when the horse sets off, or when its part has ended
                    if (began && (off == null || (horse.IsRouting && sDmrSeen.Count > 0))) { end = SimClock.CurrentTicks; break; }
                    Simulator.Sleep(0u);
                }
            }
            finally { sDmrWatch = null; }
            if (!began) return "the horse was never told to let her down; verdict: SETUP";
            if (end == 0) return "the search did not end in time, " + sDmrSeen.Count + " points; verdict: SETUP";
            int asked = 0, locked = 0, again = 0, left = 0, outLeft = 0, good = 0;
            List<string> rooms = new List<string>();
            foreach (DmrSeen s in sDmrSeen)
            {
                if (s.Asked) asked++;
                else if (s.Room == null) outLeft++;
                else left++;
                if (s.Locked) locked++;
                if (s.Asked && s.Locked && s.Room != null)
                {
                    if (rooms.Contains(s.Room)) again++;
                    else rooms.Add(s.Room);
                }
                if (s.Good) good++;
            }
            float apart = sDmrHaveOff ? DmrFlat(place, sDmrOffPlace) : -1f;
            string r = "points " + sDmrSeen.Count + ", plans " + asked + ", locked answers " + locked + " in " + rooms.Count + " rooms, asked again in a locked room " + again + ", left out " + left
                + ", outdoor points left out " + outLeft + ", worked " + good + ", ticks " + (end - start) + ", place to get off " + (on ? apart.ToString("0.0") + " m from the off arm's" : "kept") + "; verdict: ";
            if (!on)
            {
                if (again < kDmrRepeats || good == 0) return r + "SETUP";
                sDmrOffPlace = place;
                sDmrHaveOff = true;
                return r + "BROKEN";
            }
            if (again > 0 || outLeft > 0) return r + "BROKEN";
            if (left < kDmrRepeats || !sDmrHaveOff) return r + "SETUP";
            return r + (good > 0 && apart < 3f ? "FIXED" : "BROKEN");
        }
    }
}

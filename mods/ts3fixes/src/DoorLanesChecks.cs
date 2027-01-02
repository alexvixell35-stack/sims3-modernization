using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // Harness checks of DoorLanes.cs (docs/12767). Each makes its own Sims ("make") and takes everything away ("clean").
    // horsepush: a barn door without a wall on free ground of a community lot, and EA's LockRoutingLane, the call every walker makes at a door. A horse has ends of her own
    // only where the door has a portal with them: when the engine has laid none for a door without a wall, the check lays it from the door's own slots with the calls of
    // NonAnimatedDoor.AddPortals, and says so ("laid here"). The two exit slots are swapped against EA's order on purpose, see DwlHorseEnds.
    // A place counts only where the game's own plan for stepping aside finds a goal from both ends she is put on. With the switch off she is not asked; the horse gets the other
    // lane when that one is free, so the scene does not show a walk through her.
    // freelane: a real two-lane opening in a wall of the family's home or a community lot. One test Sim holds the planned lane from the other side, another really walks
    // through, by an order of her own; noted are the lane she holds, the lane she is in when she passes the opening, and every part of her walk with its end.
    // No door, clock, weather or setting of the game is changed.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sDwlMade = new List<SimDescription>();
        static Household sDwlFamily;
        static Door sDwlDoor;              // the test's own
        static CommonDoor sDwlGate;        // the town's
        static readonly List<ObjectGuid> sDwlBad = new List<ObjectGuid>();  // openings the walker could not use
        static string sDwlSaid = "", sDwlAsked = "", sDwlWalkEnd = "", sDwlTrace = "", sDwlLay = "";
        static bool sDwlBusy;
        static int sDwlWalkNo;             // the walk that counts: an older one that ends late writes nothing
        static Vector3 sDwlGo, sDwlTo, sDwlIn;  // freelane: where she starts, where she goes, where her route enters the opening

        public static object HorsePushCheck(string what) { return DwlCheck("horsepush", what, kDwlPush); }
        public static object FreeLaneCheck(string what) { return DwlCheck("freelane", what, kDwlLane); }

        // "make", "force" and "clean" run in a task of their own; ask again until the answer is there.
        static object DwlCheck(string sw, string what, int slot)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sDwlBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (sDwlSaid.Length > 0 && sDwlAsked == key) return head + sDwlSaid;
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word; verdict: SETUP";
            sDwlBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { DwlRun(head, key, sw, what, slot, on); }
                finally { sDwlBusy = false; }
            }));
            return head + "running";
        }

        static void DwlRun(string head, string key, string sw, string what, int slot, bool on)
        {
            string r;
            try
            {
                if (what == "clean") r = DwlClean();
                else if (what == "make") r = sw == "freelane" ? DwlMakeLane() : DwlMakeBarn();
                else
                {
                    for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                    r = sw == "horsepush" ? DwlForcePush() : DwlForceLane();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sDwlSaid = r;
            sDwlAsked = key;
            DiagLine(head + r);
        }

        static Sim DwlSim(int i) { return i < sDwlMade.Count ? sDwlMade[i].CreatedSim : null; }

        static string DwlClean()
        {
            string bad = "";
            int n = sDwlMade.Count;
            sDwlWalkNo++;
            for (int i = 0; i < n; i++)
            {
                Sim s = DwlSim(i);
                if (s == null) continue;
                try
                {
                    if (sDwlDoor != null && !sDwlDoor.HasBeenDestroyed && sDwlDoor.PortalComponent != null) sDwlDoor.PortalComponent.FreeRoutingLane(s);
                    if (sDwlGate != null && !sDwlGate.HasBeenDestroyed && sDwlGate.PortalComponent != null) sDwlGate.PortalComponent.FreeRoutingLane(s);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " lane " + e.GetType().Name; }
            }
            for (int i = 0; i < n; i++)
                try
                {
                    SimDescription d = sDwlMade[i];
                    Sim s = d.CreatedSim;
                    if (s != null) s.InteractionQueue.CancelAllInteractions();
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " Sim " + e.GetType().Name; }
            sDwlMade.Clear();
            sDwlFamily = null;
            if (sDwlDoor != null && !sDwlDoor.HasBeenDestroyed) { sDwlDoor.Destroy(); n++; }
            sDwlDoor = null; sDwlGate = null; sDwlWalkEnd = ""; sDwlTrace = ""; sDwlLay = ""; sDwlPlan = ""; sDwlOther = null; sDwlPushSeen = null;
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static Sim DwlBorn(string first, bool horse, Vector3 at)
        {
            if (sDwlFamily == null) { sDwlFamily = Household.Create(); sDwlFamily.Name = "Dwlane"; }
            SimDescription d = horse ? GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse)
                : Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            d.FirstName = first;
            d.LastName = "Dwlane";
            sDwlFamily.Add(d);
            sDwlMade.Add(d);
            Sim s = d.Instantiate(at);
            if (s != null) { s.Autonomy.IncrementAutonomyDisabled(); s.Motives.MaxEverything(); }
            return s;
        }

        static List<Lot> DwlLots()
        {
            List<Lot> lots = new List<Lot>();
            int roomy = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l == LotManager.ActiveLot || l.IsHouseboatLot()) continue;
                string kind = l.CommercialLotSubType.ToString();
                if (kind == "kEP10_Resort" || kind == "kEP10_Diving" || kind == "kEP10_Port" || kind == "kEP6_BigShow" || kind == "kEP1_HiddenTomb") continue;
                if (kind == "kSmallPark" || kind == "kBigPark" || kind == "kBeach") lots.Insert(roomy++, l);
                else lots.Add(l);
            }
            return lots;
        }

        static bool DwlSpot(Lot l, Sim s, Vector3 near, out Vector3 at)
        {
            Vector3 facing;
            near.y = World.GetTerrainHeight(near.x, near.z);
            return GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out at, out facing) && LotManager.GetLotAtPoint(at) == l && World.IsPositionOutside(at);
        }

        static float DwlFlat(Vector3 a, Vector3 b) { return (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z)); }

        // ---- the barn door ----

        static string DwlNewBarn()
        {
            if (sDwlDoor != null && !sDwlDoor.HasBeenDestroyed) sDwlDoor.Destroy();
            object o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x000000000098ABB0ul, 0x319E4F1Du, 0x48000000u));  // doorBarn4x1 of Pets
            sDwlDoor = o as DoorDouble;
            if (sDwlDoor != null && sDwlDoor is IBarnDoor) return "";
            if (o is GameObject && sDwlDoor == null) ((GameObject)o).Destroy();
            return "the barn door's product made " + (o == null ? "nothing" : o.GetType().Name);
        }

        static string DwlMakeBarn()
        {
            string old = DwlClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; verdict: SETUP";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; verdict: SETUP";
            List<Lot> lots = DwlLots();
            if (lots.Count == 0) return "no community lot; verdict: SETUP";
            Sim horse = DwlBorn("Hilda", true, lots[0].GetCenterPosition()), person = DwlBorn("Dora", false, lots[0].GetCenterPosition());
            if (horse == null || person == null) return "horse " + (horse != null) + ", person " + (person != null) + "; verdict: SETUP";
            int tried = 0;
            string last = "no free ground";
            int began = System.Environment.TickCount;
            // The middle of every lot first, then the corners: what is wrong with one place is often wrong with the whole lot.
            for (int k = 0; k < lots.Count * 5 && tried < 20 && unchecked(System.Environment.TickCount - began) < 300000; k++)
            {
                Lot l = lots[k % lots.Count];
                int i = k / lots.Count;
                Vector3 mid = l.GetCenterPosition(), at, aside, far;
                if (i > 0) mid = new Vector3((mid.x + l.Corners[i - 1].x) * 0.5f, 0f, (mid.z + l.Corners[i - 1].z) * 0.5f);
                if (!DwlSpot(l, horse, mid, out at)) continue;
                tried++;
                if (!DwlSpot(l, horse, new Vector3(at.x, 0f, at.z + 9f), out aside) || DwlFlat(aside, at) < 5f) { last = "no room beside the door"; continue; }
                if (!DwlSpot(l, person, new Vector3(at.x + 6f, 0f, at.z), out far) || DwlFlat(far, at) < 4f) { last = "no room for the person"; continue; }
                horse.SetPosition(aside);
                person.SetPosition(far);
                last = DwlNewBarn();  // a new one for each place: a door that is moved keeps the lane ends of the old place
                if (last != "") return last + "; verdict: SETUP";
                sDwlDoor.SetPosition(at);
                sDwlDoor.SetForward(Vector3.UnitZ);
                sDwlDoor.AddToWorld();
                Simulator.Sleep(30);
                last = DwlEnds(horse, person, l);
                if (last == "") last = DwlHorseEnds(horse);
                if (last == "") last = DwlEnds(horse, person, l);
                if (last == "") last = DwlPlans(horse, person, aside, far);
                if (last == "") return "ready True, barn door on " + l.CommercialLotSubType + ", places tried " + tried + ", " + sDwlLay + ", " + sDwlPlan;
            }
            return "last of " + tried + " places: " + last + ", " + sDwlLay + "; verdict: SETUP";
        }

        static Vector3 DwlHorseSlot(uint lane, string end) { return sDwlDoor.GetPositionOfSlot((Slot)ResourceUtils.HashString32("RoutingSlot_Door" + lane + "_Horse_" + end)); }
        static string DwlAt(Vector3 v) { return v.x.ToString("0.0") + "," + v.z.ToString("0.0"); }

        // Does the door know the horse's own ends? If not, they are laid from its slots. Empty = the horse's exit lies where the door's slot says.
        // Do not put the slots into the order of NonAnimatedDoor.AddPortals (FrontEntry, RearExit, RearEntry, FrontExit). This door's model names an exit after the side
        // the horse came from: Door0_Horse_FrontExit lies behind the door (z -2.24), RearExit in front of it (z 0.44, Door1_Horse_RearExit 1.24). In EA's order the exit would lie on the entry side.
        static string DwlHorseEnds(Sim horse)
        {
            CASAgeGenderFlags kind = horse.SimDescription.AgeGenderSpecies;
            Vector3 want = DwlHorseSlot(0u, "FrontExit"), person = sDwlDoor.GetPositionOfSlot(Door.RoutingSlots.Door0_Rear), has = sDwlDoor.GetPositionOfSlot(Door.RoutingSlots.Door0_Rear, kind, true);
            sDwlLay = "the door's slot for a horse's exit " + DwlAt(want) + ", " + DwlFlat(want, person).ToString("0.00") + " m from a person's, the horse is sent to " + DwlAt(has);
            if (DwlFlat(want, person) < 0.5f || DwlFlat(want, person) > 4f) return "the door has no slot for a horse's exit";
            if (DwlFlat(want, has) < 0.1f) { sDwlLay += ", laid by the game"; return ""; }
            CASAGSAvailabilityFlags both = CASAGSAvailabilityFlags.GenderMask | CASAGSAvailabilityFlags.HandednessMask;
            Route.RemovePortals(sDwlDoor.ObjectId);
            for (uint i = 0; i < 2u; i++)
            {
                Slot[] s = sDwlDoor.PortalComponent.GetSlotsForLaneIndex(i);
                PortalHandle h = Route.AddPortal(sDwlDoor.ObjectId, sDwlDoor.GetPositionOfSlot(s[0]), sDwlDoor.GetPositionOfSlot(s[1]), 0f, PortalType.PortalTypeRouteThrough, RoutePortalFlags.None, CASAGSAvailabilityFlags.HumanAgeMask | both);
                if (h == null) return "no portal could be laid for lane " + i;
                bool front = s[0] == Door.RoutingSlots.Door0_Front || s[0] == Door.RoutingSlots.Door1_Front;
                Route.AddPortalLocationVariation(sDwlDoor.ObjectId, h, DwlHorseSlot(i, front ? "FrontEntry" : "RearEntry"), DwlHorseSlot(i, front ? "FrontExit" : "RearExit"),
                    DwlHorseSlot(i, front ? "RearEntry" : "FrontEntry"), DwlHorseSlot(i, front ? "RearExit" : "FrontExit"), CASAGSAvailabilityFlags.AllHorsesMask | both);
            }
            has = sDwlDoor.GetPositionOfSlot(Door.RoutingSlots.Door0_Rear, kind, true);
            sDwlLay += ", laid here: now sent to " + DwlAt(has);
            return DwlFlat(want, has) < 0.1f ? "" : "the horse's own end is not used";
        }

        // Is every lane end usable here? Empty = yes.
        static string DwlEnds(Sim horse, Sim person, Lot l)
        {
            if (sDwlDoor.PortalComponent == null) return "the door has no portal part";
            if (horse.LotCurrent != l || person.LotCurrent != l) return "the test Sims are not noted on the lot";
            if (DwlFlat(sDwlDoor.GetPositionOfSlot(Door.RoutingSlots.Door0_Front), sDwlDoor.GetPositionOfSlot(Door.RoutingSlots.Door1_Front)) < 1f) return "the door has no two lanes";
            if (!sDwlDoor.IsAllowedThrough(horse)) return "horses may not pass";
            BlockedStatus b;
            for (uint i = 0; i < 2u; i++)
                foreach (Slot s in sDwlDoor.PortalComponent.GetSlotsForLaneIndex(i))
                    for (int k = 0; k < 2; k++)
                    {
                        if (sDwlDoor.IsRoutingSlotObstructed(horse, s, horse, true, Route.RouteOption.None, horse.SimDescription.AgeGenderSpecies, k == 1, out b)) return "the horse's end of lane " + i + " is taken: " + b;
                        if (sDwlDoor.IsRoutingSlotObstructed(person, s, person, true, Route.RouteOption.None, person.SimDescription.AgeGenderSpecies, k == 1, out b)) return "the person's end of lane " + i + " is taken: " + b;
                    }
            return "";
        }

        // Does the game's own plan for stepping aside find a goal from both ends she will stand on? Empty = yes. Both Sims stand as in "force".
        static string DwlPlans(Sim horse, Sim person, Vector3 aside, Vector3 far)
        {
            CASAgeGenderFlags kind = horse.SimDescription.AgeGenderSpecies;
            string said = "";
            for (int e = 0; e < 2; e++)
            {
                if (e == 1) horse.SetPosition(sDwlDoor.GetPositionOfSlot(Door.RoutingSlots.Door0_Front, kind, false));
                person.SetPosition(e == 0 ? sDwlDoor.GetPositionOfSlot(Door.RoutingSlots.Door0_Rear, kind, true) : sDwlDoor.GetPositionOfSlot(Door.RoutingSlots.Door0_Rear));
                Simulator.Sleep(30);
                string bad = DwlPlanPush(person), end = e == 0 ? "the horse's end" : "the person's end";
                if (bad.Length > 0) return "no stepping aside from " + end + ": " + bad;
                said += (e == 0 ? "" : ", ") + "step aside from " + end + " " + sDwlPlan;
            }
            if (!DwlQuiet(person)) return "the person did not come to rest";
            horse.SetPosition(aside);
            person.SetPosition(far);
            Simulator.Sleep(30);
            sDwlPlan = said;
            return "";
        }

        static string sDwlPlan = "";  // the last plan for stepping aside: result, goal, distance

        // Asks the plan in her own task, where BePushed asks it. Empty = a goal far enough away for DwlGone to see the walk.
        static string DwlPlanPush(Sim person)
        {
            sDwlPlan = "no plan";
            sDwlPlanFar = -1f;
            string bad = DwlAskBy(person, 3);
            return bad.Length > 0 ? bad : sDwlPlanFar > kDwlStep ? "" : sDwlPlan;
        }

        static float sDwlPlanFar;
        delegate Route DwlPlanFn(Sim pushee, Sim pusher, float min, float max);

        static void DwlPlanRun(Sim person)
        {
            MethodInfo m = typeof(SimRoutingComponent).GetMethod("PlanRouteForPush", BindingFlags.Static | BindingFlags.NonPublic);
            if (m == null) { sDwlAskErr = "the game's plan for stepping aside was not found"; return; }
            Route r = ((DwlPlanFn)Bind(typeof(DwlPlanFn), null, m))(person, DwlSim(0), SimRoutingComponent.PushSimsAwayDistanceMin, SimRoutingComponent.PushSimsAwayDistanceMax);
            RoutePlanResult p = r.PlanResult;
            sDwlPlan = p.ToString();
            Vector3 goal;
            if (p.Succeeded() && r.GetDestPoint(out goal))
            {
                sDwlPlanFar = DwlFlat(goal, person.Position);
                sDwlPlan += " to " + DwlAt(goal) + ", " + sDwlPlanFar.ToString("0.0") + " m";
            }
            else sDwlPlan += ", points tried " + p.mNumCandidatePointsGenerated + ", good " + p.mNumAcceptedPoints + ", blocked by " + p.mBlockerType;
            sDwlPlan += " (room " + person.RoomId + ")";
        }

        static bool DwlReady() { return sDwlDoor != null && !sDwlDoor.HasBeenDestroyed && sDwlDoor.PortalComponent != null && DwlSim(0) != null && DwlSim(1) != null; }

        static string DwlForcePush()
        {
            if (!DwlReady()) return "no barn door or test Sims, run make first; verdict: SETUP";
            Sim horse = DwlSim(0), person = DwlSim(1);
            Slot entry = Door.RoutingSlots.Door0_Front, exit = Door.RoutingSlots.Door0_Rear;
            CASAgeGenderFlags kind = horse.SimDescription.AgeGenderSpecies;
            Vector3 spot = sDwlDoor.GetPositionOfSlot(exit, kind, true);
            float off = DwlFlat(spot, sDwlDoor.GetPositionOfSlot(exit));
            person.InteractionQueue.CancelAllInteractions();
            person.SetPosition(spot);
            Simulator.Sleep(30);
            BlockedStatus b;
            sDwlDoor.IsRoutingSlotObstructed(horse, exit, horse, true, Route.RouteOption.None, kind, true, out b);
            string line = "idle person on the horse's end, " + off.ToString("0.0") + " m from a person's end, orders " + person.InteractionQueue.Count + ", end " + b + ", stands " + DwlFlat(person.Position, spot).ToString("0.0") + " m off, may be asked " + RoutingComponent.IsSimPushable(horse, person);
            if (off <= kDwlEnd + 0.1f || b != BlockedStatus.BlockedBySim || person.InteractionQueue.Count > 0 || DwlFlat(person.Position, spot) > 0.3f || !RoutingComponent.IsSimPushable(horse, person)) return line + "; verdict: SETUP";
            // Asking aside waits with an idle of the horse, and EA lets only her own task start that: the horse does it by an order.
            Vector3 stood = person.Position;
            string bad = DwlAskBy(horse, 1);
            if (bad.Length > 0) return line + "; " + bad + "; verdict: SETUP";
            bool got = sDwlAskGot;
            bool moved = DwlGone(person, stood);
            line += ", lane " + sDwlAskLane + " of 0 and 1";
            line += "; horse got a lane " + got + ", the person stepped aside " + moved;
            // Control: EA asks a Sim who stands on a person's end when a person comes.
            if (!DwlQuiet(person) || !DwlQuiet(horse)) return line + "; the Sims did not come to rest; verdict: SETUP";
            Vector3 mine = sDwlDoor.GetPositionOfSlot(exit);
            horse.SetPosition(sDwlDoor.GetPositionOfSlot(entry, kind, false));
            person.SetPosition(mine);
            Simulator.Sleep(30);
            mine = person.Position;
            sDwlWatch = person; sDwlFrom = mine; sDwlFar = 0f; sDwlBefore = sDwlPushed = ""; sDwlPushSeen = null; sDwlPushEnd = ""; sDwlPushAt = System.Environment.TickCount;
            bool can;
            InteractionQueue hers = person.InteractionQueue;
            hers.QueueChanged += DwlQueueLook;
            try
            {
                bad = DwlAskBy(horse, 2);
                can = bad.Length == 0 && DwlGone(person, mine);
            }
            finally { hers.QueueChanged -= DwlQueueLook; sDwlWatch = null; }
            line += "; right before the push: " + sDwlBefore + "; " + sDwlPushed + ", BePushed queued " + (sDwlPushSeen != null) + (sDwlPushSeen == null ? "" : sDwlPushEnd.Length > 0 ? sDwlPushEnd : ", no end seen")
                + ", her exit reasons now " + person.ExitReason + ", farthest " + sDwlFar.ToString("0.0") + " m";
            if (bad.Length > 0) return line + "; " + bad + "; verdict: SETUP";
            if (!can)
            {
                string why = DwlPlanPush(person);
                line += ", her plan asked again: " + (why.Length > 0 ? why : sDwlPlan);
            }
            line += "; asked by the game's push alone she steps aside " + can;
            return line + "; verdict: " + (!got || !can ? "SETUP" : moved ? "FIXED" : "BROKEN");
        }

        // What the control saw: answers right before the push, the push itself, her BePushed and its end, the farthest she got.
        static Sim sDwlWatch;
        static Vector3 sDwlFrom;
        static float sDwlFar;
        static string sDwlBefore = "", sDwlPushed = "", sDwlPushEnd = "";
        static SimRoutingComponent.BePushed sDwlPushSeen;
        static int sDwlPushAt;

        static string DwlSince() { return (unchecked(System.Environment.TickCount - sDwlPushAt) / 1000f).ToString("0.0") + " s"; }

        static void DwlWatchStep()
        {
            if (sDwlWatch == null || sDwlWatch.HasBeenDestroyed) return;
            float d = DwlFlat(sDwlWatch.Position, sDwlFrom);
            if (d > sDwlFar) sDwlFar = d;
        }

        // Called by her queue at every change, also in the very moment the push puts BePushed in.
        static void DwlQueueLook()
        {
            try
            {
                Sim s = sDwlWatch;
                if (s == null || s.InteractionQueue == null) return;
                bool there = false;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    SimRoutingComponent.BePushed b = i as SimRoutingComponent.BePushed;
                    if (b == null) continue;
                    if (sDwlPushSeen == null) { sDwlPushSeen = b; b.OnInteractionEnded += DwlPushEnded; }
                    if (b == sDwlPushSeen) there = true;
                }
                if (sDwlPushSeen != null && !there && sDwlPushEnd.Length == 0) sDwlPushEnd = ", it left her queue after " + DwlSince() + " without an end of its run, exit reasons " + s.ExitReason;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { sDwlPushEnd = ", look failed: " + e.GetType().Name; }
        }

        static void DwlPushEnded()
        {
            Sim s = sDwlWatch;
            if (s == null) return;
            DwlWatchStep();
            sDwlPushEnd = ", its run ended after " + DwlSince() + ", route " + (s.HasExitReason(ExitReason.RouteFailed) ? "failed" : "not failed") + ", exit reasons " + s.ExitReason + ", " + DwlFlat(s.Position, sDwlFrom).ToString("0.0") + " m away";
        }

        static void DwlPushNow(Sim horse, Sim person)
        {
            InteractionInstance busy = RoutingComponent.GetPushRelevantInteractionForSim(person);
            sDwlBefore = "may be asked " + RoutingComponent.IsSimPushable(horse, person) + ", busy with " + (busy == null ? "nothing" : busy.GetType().Name) + ", posture " + (person.Posture == null ? "none" : person.Posture.GetType().Name)
                + ", on the door's lot " + (person.LotCurrent == sDwlDoor.LotCurrent) + ", room " + person.RoomId + " (door " + sDwlDoor.RoomId + "), orders " + person.InteractionQueue.Count;
            List<Sim> ask = new List<Sim>();
            ask.Add(person);
            sDwlPushAt = System.Environment.TickCount;
            bool ok = RoutingComponent.PushSimsStatic(horse, ask, SimRoutingComponent.PushSimsAwayDistanceMin, SimRoutingComponent.PushSimsAwayDistanceMax, true, true);
            sDwlPushed = "push answered " + ok + " after " + DwlSince() + ", the horse's exit reasons " + horse.ExitReason;
        }

        static int sDwlAskNo;  // the order that counts: one that comes late does nothing
        static bool sDwlAskGot, sDwlAskDone;
        static uint sDwlAskLane;
        static string sDwlAskErr = "";

        // Gives a Sim the order and waits for its end. Empty = done. Jobs: 1 the horse takes the lane, 2 the horse asks by the game's push alone, 3 the person plans to step aside.
        static string DwlAskBy(Sim by, int job)
        {
            string who = by == DwlSim(0) ? "the horse" : "the person";
            sDwlAskGot = sDwlAskDone = false; sDwlAskLane = 9u; sDwlAskErr = "";
            DwlAskOrder order = DwlAskOrder.Singleton.CreateInstance(by, by, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as DwlAskOrder;
            if (order == null) return "no order could be made for " + who;
            order.Job = job;
            order.No = ++sDwlAskNo;
            if (!by.InteractionQueue.Add(order)) return who + " did not take order " + job;
            int t = System.Environment.TickCount;
            while (!sDwlAskDone)
            {
                if (unchecked(System.Environment.TickCount - t) > 30000) { sDwlAskNo++; return who + " did not end order " + job + " in 30 s"; }
                DwlWatchStep();
                Simulator.Sleep(5);
            }
            return sDwlAskErr;
        }

        [DoesntRequireTuning]
        public class DwlAskOrder : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            public int Job, No;

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, DwlAskOrder>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Ask aside"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback why) { return a == target; }
            }

            protected override bool Run() { return DwlAskRun(Actor, Job, No); }
        }

        static bool DwlAskRun(Sim me, int job, int no)
        {
            if (no != sDwlAskNo) return false;
            try
            {
                if (!DwlReady()) { sDwlAskErr = "no barn door"; return false; }
                if (job == 1)
                {
                    bool pref;
                    PortalComponent pc = sDwlDoor.PortalComponent;
                    sDwlAskGot = pc.LockRoutingLane(me, sDwlDoor.GetPositionOfSlot(Door.RoutingSlots.Door0_Front, me.SimDescription.AgeGenderSpecies, false), false, Route.RouteOption.None, out pref);
                    sDwlAskLane = DwlLaneOf(me);
                    pc.FreeRoutingLane(me);
                }
                else if (job == 2) DwlPushNow(me, DwlSim(1));
                else DwlPlanRun(me);
                return true;
            }
            catch (ResetException) { if (no == sDwlAskNo) sDwlAskErr = "reset while asking"; throw; }
            catch (Exception e) { if (no == sDwlAskNo) sDwlAskErr = "asking failed: " + e.GetType().Name + " " + e.Message; return false; }
            finally { if (no == sDwlAskNo) sDwlAskDone = true; }
        }

        static uint DwlLaneOf(Sim s) { PortalComponent.LaneInfo li; return sDwlDoor.PortalComponent.GetLaneInfo(s, out li) ? li.mLaneIndex : 9u; }

        // The game asks a Sim to go 0.6 to 2.5 m aside. 0.6 as the limit missed the shortest step (run multi-29a, 2 Jan 2027).
        const float kDwlStep = 0.5f;

        static bool DwlGone(Sim s, Vector3 from)
        {
            int t = System.Environment.TickCount;
            while (unchecked(System.Environment.TickCount - t) < 15000)
            {
                DwlWatchStep();
                if (DwlFlat(s.Position, from) > kDwlStep) return true;
                Simulator.Sleep(10);
            }
            return false;
        }

        static bool DwlQuiet(Sim s)
        {
            int t = System.Environment.TickCount;
            while (s.IsRouting || s.InteractionQueue.Count > 0)
            {
                if (unchecked(System.Environment.TickCount - t) > 30000) return false;
                Simulator.Sleep(10);
            }
            return true;
        }

        // ---- the two-lane opening of the town ----

        static List<CommonDoor> DwlGates(Lot l)
        {
            List<CommonDoor> found = new List<CommonDoor>();
            foreach (CommonDoor d in l.GetObjects<CommonDoor>())
            {
                if (d is GateDouble || d is IBarnDoor || d.PortalComponent == null || d.PortalComponent.GetPortalObjectType() != PortalObjectType.RouteThroughPortalObject || d.PortalComponent.GetNumLanes() != 2u) continue;
                int[] rooms = d.GetRoomConnections();
                if (rooms == null || rooms.Length < 2 || rooms[0] == rooms[1]) continue;
                float apart = DwlFlat(d.GetPositionOfSlot(d.PortalComponent.GetSlotsForLaneIndex(0u)[0]), d.GetPositionOfSlot(d.PortalComponent.GetSlotsForLaneIndex(1u)[0]));
                if (apart > 0.6f && apart < 3f) found.Add(d);
            }
            return found;
        }

        static string DwlMakeLane()
        {
            string old = DwlClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; verdict: SETUP";
            sDwlBad.Clear();
            Lot home = LotManager.ActiveLot;
            List<Lot> lots = DwlLots();
            Vector3 at = home != null && !home.IsWorldLot ? home.GetCenterPosition() : lots.Count > 0 ? lots[0].GetCenterPosition() : Vector3.Zero;
            if (at == Vector3.Zero) return "no lot; verdict: SETUP";
            if (DwlBorn("Dora", false, at) == null || DwlBorn("Dina", false, at) == null) return "test Sims missing; verdict: SETUP";
            return DwlPick();
        }

        // The next opening the walker has not failed at.
        static string DwlPick()
        {
            Sim walker = DwlSim(0), other = DwlSim(1);
            sDwlGate = null;
            List<Lot> lots = DwlLots();
            if (LotManager.ActiveLot != null && !LotManager.ActiveLot.IsWorldLot) lots.Insert(0, LotManager.ActiveLot);
            int doors = 0;
            string last = "";
            for (int i = 0; i < lots.Count && doors < 30; i++)
            {
                List<CommonDoor> gates = DwlGates(lots[i]);
                for (int k = 0; k < gates.Count && doors < 30; k++)
                {
                    if (sDwlBad.Contains(gates[k].ObjectId)) continue;
                    doors++;
                    if (!gates[k].IsAllowedThrough(walker)) { last = "locked"; continue; }
                    for (int side = 0; side < 2; side++)
                    {
                        last = DwlTryGate(gates[k], walker, other, lots[i], side);
                        if (last != "") continue;
                        sDwlGate = gates[k];
                        return "ready True, " + sDwlGate.GetType().Name + " on " + (lots[i] == LotManager.ActiveLot ? "the home lot" : lots[i].CommercialLotSubType.ToString()) + ", openings tried " + doors;
                    }
                }
            }
            return "two-lane openings tried " + doors + ", last: " + last + "; verdict: SETUP";
        }

        // Puts the walker on one side and looks for a planned way through the opening. Empty = good.
        static string DwlTryGate(CommonDoor d, Sim walker, Sim other, Lot l, int side)
        {
            Slot[] lane = d.PortalComponent.GetSlotsForLaneIndex(0u);
            Vector3 a = d.GetPositionOfSlot(lane[side]), b = d.GetPositionOfSlot(lane[1 - side]), way = a - b;
            way.y = 0f;
            way = way.Normalize();
            if (d.GetRoomIdOfSlot(lane[side]) == 0) return "starts outside";  // a visitor may not plan into a closed venue from outside
            sDwlGo = a + way * 1.5f;
            sDwlTo = b - way * 1.5f;
            walker.SetPosition(sDwlGo);
            Vector3 corner = l.Corners[0];  // the other Sim only holds the lane, she stands out of the way
            corner.y = World.GetTerrainHeight(corner.x, corner.z);
            other.SetPosition(corner);
            Simulator.Sleep(30);
            for (uint i = 0; i < 2u; i++)
            {
                Slot[] s = d.PortalComponent.GetSlotsForLaneIndex(i);
                if (!d.PortalComponent.IsLaneUnobstructed(new Slot[] { s[side], s[1 - side] }, walker, true, Route.RouteOption.None)) return "lane " + i + " is not free";
            }
            Route r = DwlRoute(walker, d);
            if (!DwlOk(r)) return "no way: " + r.PlanResult.mType;
            return DwlEntry(r, d, out sDwlIn) && r.GetNumPaths() > 2u ? "" : "the way does not lead through it";
        }

        static Route DwlRoute(Sim s, CommonDoor d)
        {
            Route r = s.CreateRoute();
            r.ExecutionFromNonSimTaskIsSafe = true;
            r.IgnoreGreetedStatusOnLot = true;
            r.DoRouteFail = false;
            PointDestination to = new PointDestination();
            to.mPoint = sDwlTo;
            r.AddDestination(to);
            r.SetPreferredPortal(d.ObjectId);
            r.Plan();
            return r;
        }

        static bool DwlEntry(Route r, CommonDoor d, out Vector3 at)
        {
            at = Vector3.Zero;
            for (uint i = 0; i < r.GetNumPaths(); i++)
            {
                PathData p = r.GetPathData(i);
                if (p.PathType != PathType.PortalPath || p.ObjectId != d.ObjectId) continue;
                at = p.PortalStartPos;
                return i == 0u;
            }
            return false;
        }

        // EA's plan through a lane, and the piece that is laid instead.
        static string DwlPlans(CommonDoor d, Sim s, PortalComponent.LaneInfo lane, out bool eaOk)
        {
            Route r = s.CreateRoute();
            r.ExecutionFromNonSimTaskIsSafe = true;
            r.SetOption(Route.RouteOption.CreateSubPaths, false);
            r.AddObjectToIgnoreForRoute(d.ObjectId);
            r.PlanToPointFromPoint(d.GetPositionOfSlot(lane.mLaneSlots[0], s.SimDescription.AgeGenderSpecies, false), d.GetPositionOfSlot(lane.mLaneSlots[1], s.SimDescription.AgeGenderSpecies, true));
            eaOk = DwlOk(r);
            Route laid = DwlStraight(d.PortalComponent, d, s, lane);
            return "the game's plan through the free lane " + r.PlanResult.mType + ", as a laid piece " + (laid == null ? "False" : "True of " + laid.GetPathLength(0u).ToString("0.0") + " m");
        }

        // The walker's own order: EA's DoRoute in her own task, as for every walk of the game.
        [DoesntRequireTuning]
        public class DwlWalk : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, DwlWalk>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Walk"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback why) { return a == target; }
            }

            protected override bool Run() { return DwlWalkRun(Actor); }
        }

        static bool DwlWalkRun(Sim s)
        {
            if (s != DwlSim(0) || sDwlGate == null) return false;
            bool ok = false;
            int no = sDwlWalkNo;
            try
            {
                Route r = DwlRoute(s, sDwlGate);
                if (!DwlOk(r) || !DwlEntry(r, sDwlGate, out sDwlIn)) { DwlWalkEnded(no, "no way at the start: " + r.PlanResult.mType); return false; }
                ok = s.RoutingComponent.DoRoute(r);
                DwlWalkEnded(no, "walk ended " + ok + (ok ? "" : " (plan " + r.PlanResult.mType + ", exit " + s.ExitReason + ")"));
            }
            catch (Exception e) { DwlWalkEnded(no, "walk " + e.GetType().Name); throw; }
            return ok;
        }

        static void DwlWalkEnded(int no, string how) { if (no == sDwlWalkNo) sDwlWalkEnd = how; }

        // Ends the walker's order and waits until she has left it: in the middle of an opening she hears a cancel only when she is through. Empty = at rest.
        static string DwlRest(Sim walker)
        {
            sDwlWalkNo++;
            walker.InteractionQueue.CancelAllInteractions();
            if (DwlQuiet(walker)) return "";
            InteractionInstance head = walker.InteractionQueue.GetHeadInteraction();
            return "the walker does not come to rest within 30 s: walking " + walker.IsRouting + ", order " + (head == null ? "none" : head.GetType().Name) + ", part " + DwlPart(walker);
        }

        static readonly FieldInfo sDwlActs = typeof(RoutingComponent).GetField("mRouteActions", kInstAll);

        // The part of the walk she is in, with how it is going.
        static string DwlPart(Sim s)
        {
            List<RouteAction> acts = sDwlActs == null ? null : sDwlActs.GetValue(s.RoutingComponent) as List<RouteAction>;
            if (acts == null || acts.Count == 0 || acts[0] == null) return "";
            FollowRouteAction f = acts[0] as FollowRouteAction;
            return acts[0].GetType().Name + (f == null ? "" : " " + f.RouteKillType) + " " + acts[0].FailureExplanations;
        }

        // Where between the lanes a point lies: 0 = lane 0, 1 = lane 1. through: metres before (+) or behind (-) the opening on her way.
        static float DwlWhere(Vector3 p, out float through)
        {
            Slot[] l0 = sDwlGate.PortalComponent.GetSlotsForLaneIndex(0u), l1 = sDwlGate.PortalComponent.GetSlotsForLaneIndex(1u);
            Vector3 m0 = (sDwlGate.GetPositionOfSlot(l0[0]) + sDwlGate.GetPositionOfSlot(l0[1])) / 2f, m1 = (sDwlGate.GetPositionOfSlot(l1[0]) + sDwlGate.GetPositionOfSlot(l1[1])) / 2f, way = m1 - m0, on = sDwlGo - sDwlTo;
            on.y = 0f;
            on = on.Normalize();
            through = (p.x - m0.x) * on.x + (p.z - m0.z) * on.z;
            return ((p.x - m0.x) * way.x + (p.z - m0.z) * way.z) / (way.x * way.x + way.z * way.z);
        }

        // Up to three openings: a walk that never reaches the opening says nothing about the lanes, so the next one is taken.
        static string DwlForceLane()
        {
            string line = "", r = "";
            for (int i = 0; i < 3; i++)
            {
                if (DwlSim(0) == null || DwlSim(1) == null) return line + "no test Sims, run make first; verdict: SETUP";
                if (sDwlGate == null || sDwlGate.HasBeenDestroyed) return line + "no opening, run make first; verdict: SETUP";
                r = DwlForceGate();
                if (r.IndexOf("verdict: SETUP", StringComparison.Ordinal) < 0 || i == 2) return line + r;
                line += r.Replace("; verdict: SETUP", "") + " || next: ";
                sDwlBad.Add(sDwlGate.ObjectId);
                string rest = DwlRest(DwlSim(0));  // she is moved next
                if (rest != "") return line + rest + "; verdict: SETUP";
                r = DwlPick();
                line += r.Replace("; verdict: SETUP", "") + "; ";
                if (sDwlGate == null) return line + "verdict: SETUP";
                Simulator.Sleep(30);
            }
            return line;
        }

        static string DwlForceGate()
        {
            Sim walker = DwlSim(0), other = DwlSim(1);
            PortalComponent pc = sDwlGate.PortalComponent;
            string line = sDwlGate.GetType().Name + ": ";
            string rest = DwlRest(walker);
            if (rest != "") return line + rest + "; verdict: SETUP";
            walker.SetPosition(sDwlGo);
            Simulator.Sleep(30);
            Route way = DwlRoute(walker, sDwlGate);
            if (!DwlOk(way) || !DwlEntry(way, sDwlGate, out sDwlIn)) return line + "no way through it any more: " + way.PlanResult.mType + "; verdict: SETUP";
            bool pref = true;
            List<Slot> mine = pc.GetStartSlotsForApproachingSim(walker, sDwlIn, ref pref);
            mine.RemoveAll(delegate(Slot one) { return one == Slot.None; });
            if (mine.Count != 2) return line + "start ends " + mine.Count + "; verdict: SETUP";
            Slot planned = sDwlGate.GetNearestSlot(walker, false, sDwlIn, mine.ToArray()), free = mine[0] == planned ? mine[1] : mine[0];
            uint busyLane = pc.GetLaneIndexFromSlot(planned), freeLane = pc.GetLaneIndexFromSlot(free);
            bool eaOk, pr;
            line += DwlPlans(sDwlGate, walker, new PortalComponent.LaneInfo(freeLane, new Slot[] { free, pc.GetPairedSlot(free) }, PortalComponent.LaneInfoFlags.PortalPlanIgnoresPortalObject), out eaOk);
            PortalComponent.LaneInfo li;
            bool held = pc.LockRoutingLane(other, sDwlGate.GetPositionOfSlot(pc.GetPairedSlot(planned)), false, Route.RouteOption.None, out pr) && pc.GetLaneInfo(other, out li) && li.mLaneIndex == busyLane;
            if (!held || eaOk) { pc.FreeRoutingLane(other); return line + "; planned lane held by the other Sim " + held + "; verdict: SETUP"; }
            sDwlWalkNo++;
            sDwlWalkEnd = "";
            sDwlTrace = "";
            bool asked = walker.InteractionQueue.Add(DwlWalk.Singleton.CreateInstance(walker, walker, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            string has = "none", passed = "nowhere", part = "", now;
            int from = System.Environment.TickCount, parts = 0;
            float before = 9f, z = 9f, w = 0f;
            while (asked && sDwlWalkEnd == "" && unchecked(System.Environment.TickCount - from) < 60000)
            {
                if (walker.HasBeenDestroyed || sDwlGate.HasBeenDestroyed) break;
                if (pc.GetLaneInfo(walker, out li)) has = li.mLaneIndex == busyLane ? "taken" : "free";
                w = DwlWhere(walker.Position, out z);
                if (passed == "nowhere" && before > 0f && before < 2f && z <= 0f) passed = Math.Abs(w - busyLane) < Math.Abs(w - freeLane) ? "taken" : "free";
                before = z;
                now = DwlPart(walker);
                if (now != part && now != "" && parts++ < 8) sDwlTrace += (sDwlTrace == "" ? "" : " > ") + now;
                part = now;
                Simulator.Sleep(0);
            }
            string head = walker.InteractionQueue.GetHeadInteraction() == null ? "none" : walker.InteractionQueue.GetHeadInteraction().GetType().Name;
            if (sDwlWalkEnd == "") walker.InteractionQueue.CancelAllInteractions();
            pc.FreeRoutingLane(other);
            pc.FreeRoutingLane(walker);
            line += "; order taken " + asked + ", she holds the " + has + " lane and passes in the " + passed + " lane, " + (sDwlWalkEnd == "" ? "walk not ended, running order " + head : sDwlWalkEnd);
            bool there = DwlFlat(walker.Position, sDwlTo) < 1f;
            line += ", last seen " + z.ToString("0.0") + " m before the opening, lane line " + w.ToString("0.0") + ", planned lane " + busyLane + ", parts: " + sDwlTrace + ", arrived " + there;
            return line + "; verdict: " + (has != "free" || passed == "nowhere" ? "SETUP" : !there ? "WRONG" : passed == "free" ? "FIXED" : "BROKEN");
        }
    }
}

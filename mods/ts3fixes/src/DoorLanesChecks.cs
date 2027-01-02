using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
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
    // bothwings, horsepush: a barn door without a wall on free ground of a community lot, and EA's LockRoutingLane, the call every walker makes at a door.
    // freelane: a real two-lane opening in a wall of the family's home or a community lot. One test Sim holds the planned lane from the other side, another really walks
    // through; noted are the lane she holds and the lane she is in when she passes the opening. No door, clock, weather or setting of the game is changed.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sDwlMade = new List<SimDescription>();
        static Household sDwlFamily;
        static Door sDwlDoor;              // the test's own
        static CommonDoor sDwlGate;        // the town's
        static string sDwlSaid = "", sDwlAsked = "", sDwlWalkEnd = "";
        static bool sDwlBusy;
        static Vector3 sDwlGo, sDwlTo, sDwlIn;  // freelane: where she starts, where she goes, where her route enters the opening

        public static object BothWingsCheck(string what) { return DwlCheck("bothwings", what, kDwlWing); }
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
                else if (what == "make") r = sw == "freelane" ? DwlMakeLane() : DwlMakeBarn(sw == "horsepush");
                else
                {
                    for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                    r = sw == "bothwings" ? DwlForceWings(on) : sw == "horsepush" ? DwlForcePush() : DwlForceLane();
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
            sDwlDoor = null; sDwlGate = null; sDwlWalkEnd = "";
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

        static string DwlMakeBarn(bool woman)
        {
            string old = DwlClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old + "; verdict: SETUP";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; verdict: SETUP";
            object o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x000000000098ABB0ul, 0x319E4F1Du, 0x48000000u));  // doorBarn4x1 of Pets
            sDwlDoor = o as DoorDouble;
            if (sDwlDoor == null || !(sDwlDoor is IBarnDoor))
            {
                if (o is GameObject && sDwlDoor == null) ((GameObject)o).Destroy();
                return "the barn door's product made " + (o == null ? "nothing" : o.GetType().Name) + "; verdict: SETUP";
            }
            List<Lot> lots = DwlLots();
            if (lots.Count == 0) return "no community lot; verdict: SETUP";
            Sim horse = DwlBorn("Hilda", true, lots[0].GetCenterPosition()), person = DwlBorn("Dora", false, lots[0].GetCenterPosition());
            if (horse == null || person == null) return "horse " + (horse != null) + ", person " + (person != null) + "; verdict: SETUP";
            int tried = 0;
            string last = "no free ground";
            for (int k = 0; k < lots.Count * 5 && tried < 40; k++)
            {
                Lot l = lots[k / 5];
                int i = k % 5;
                Vector3 mid = l.GetCenterPosition(), at, aside;
                if (i > 0) mid = new Vector3((mid.x + l.Corners[i - 1].x) * 0.5f, 0f, (mid.z + l.Corners[i - 1].z) * 0.5f);
                if (!DwlSpot(l, horse, mid, out at)) continue;
                tried++;
                sDwlDoor.SetPosition(at);
                sDwlDoor.SetForward(Vector3.UnitZ);
                if (tried == 1) sDwlDoor.AddToWorld();
                if (!DwlSpot(l, horse, new Vector3(at.x, 0f, at.z + 9f), out aside) || DwlFlat(aside, at) < 5f) { last = "no room beside the door"; continue; }
                horse.SetPosition(aside);
                if (!DwlSpot(l, person, new Vector3(at.x + 6f, 0f, at.z), out aside) || DwlFlat(aside, at) < 4f) { last = "no room for the person"; continue; }
                person.SetPosition(aside);
                Simulator.Sleep(30);
                last = DwlEnds(horse, person, l);
                if (last == "") return "ready True, barn door on " + l.CommercialLotSubType + ", places tried " + tried + ", horse's way between the wings at " + DwlAcross(sDwlDoor, horse, Door.RoutingSlots.Door0_Front, 0u).ToString("0.00");
            }
            return "last of " + tried + " places: " + last + "; verdict: SETUP";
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

        static bool DwlReady() { return sDwlDoor != null && !sDwlDoor.HasBeenDestroyed && sDwlDoor.PortalComponent != null && DwlSim(0) != null && DwlSim(1) != null; }

        static bool DwlBothIdle()
        {
            int from = System.Environment.TickCount;
            while (!DwlIdle(sDwlDoor, 0u) || !DwlIdle(sDwlDoor, 1u))
            {
                if (unchecked(System.Environment.TickCount - from) > 40000) return false;
                Simulator.Sleep(10);
            }
            return true;
        }

        static int DwlOpened(CommonDoor.tSide side)
        {
            int n = 0;
            for (uint i = 0; i < 2u; i++) if (DwlSide(i) == side.ToString()) n++;
            return n;
        }
        static string DwlSide(uint wing)
        {
            object st = DwlStateOf(sDwlDoor, wing);
            return st == null ? "none" : sDwlFirst.GetValue(st).ToString();
        }
        static int DwlTimers() { return (DwlClosing(sDwlDoor, 0u) != AlarmHandle.kInvalidHandle ? 1 : 0) + (DwlClosing(sDwlDoor, 1u) != AlarmHandle.kInvalidHandle ? 1 : 0); }
        static int DwlLeft() { return DwlUses(sDwlDoor, 0u) + DwlUses(sDwlDoor, 1u); }

        static bool sDwlLocked;
        static int sDwlOpen, sDwlCount, sDwlShutting;

        // One way through as far as the door knows: the lane is taken and given back. how: 1 = all lanes of the door are freed at once, 2 = our note is lost on the way, as by a load.
        static void DwlPass(Sim s, bool front, int how)
        {
            bool pref;
            PortalComponent pc = sDwlDoor.PortalComponent;
            for (uint i = 0; i < 2u; i++)  // both wings are shut: note the other side, so that an opening is seen
                DwlKeepSide(sDwlDoor, i, (int)(front ? CommonDoor.tSide.Back : CommonDoor.tSide.Front));
            sDwlLocked = pc.LockRoutingLane(s, sDwlDoor.GetPositionOfSlot(front ? Door.RoutingSlots.Door0_Front : Door.RoutingSlots.Door0_Rear, s.SimDescription.AgeGenderSpecies, false), false, Route.RouteOption.None, out pref);
            sDwlOpen = DwlOpened(front ? CommonDoor.tSide.Front : CommonDoor.tSide.Back);
            sDwlCount = DwlLeft();
            Simulator.Sleep(20);
            if (how == 2) sDwlWings.Clear();
            if (how == 1) pc.FreeAllRoutingLanes(); else pc.FreeRoutingLane(s);
            sDwlShutting = DwlTimers();
        }

        static string sDwlMeetSays = "";
        static bool sDwlMeetReal, sDwlMeetKept;

        // The horse from the front and the person from behind are at the door together. A wing that stands open must keep the side it was opened to until it closes.
        // horseFirst: she gets the wing the horse holds open. Otherwise the horse needs the wing she opened, and she leaves first.
        static void DwlMeet(bool horseFirst, bool on)
        {
            Sim horse = DwlSim(0), person = DwlSim(1);
            PortalComponent pc = sDwlDoor.PortalComponent;
            sDwlMeetReal = sDwlMeetKept = false;
            for (uint i = 0; i < 2u; i++) DwlKeepSide(sDwlDoor, i, (int)(horseFirst ? CommonDoor.tSide.Back : CommonDoor.tSide.Front));
            uint wing = 1u;
            bool a, b, idle = false;
            string opened, held = "";
            if (horseFirst)
            {
                a = DwlTake(horse, Door.RoutingSlots.Door0_Front);
                wing = 1u - DwlLaneOf(horse);
                if (wing > 1u) a = false;
                idle = a && DwlHeld(sDwlDoor, wing, person) && DwlIdle(sDwlDoor, wing);
                opened = a ? DwlSide(wing) : "none";
                b = a && DwlTake(person, wing == 1u ? Door.RoutingSlots.Door1_Rear : Door.RoutingSlots.Door0_Rear) && DwlLaneOf(person) == wing && DwlUses(sDwlDoor, wing) == 1;
                held = b ? DwlSide(wing) : "none";
                if (!on) opened = held;  // she opened it herself
                Simulator.Sleep(20);
                pc.FreeRoutingLane(horse);
                pc.FreeRoutingLane(person);
            }
            else
            {
                b = DwlTake(person, Door.RoutingSlots.Door1_Rear) && DwlLaneOf(person) == 1u && DwlUses(sDwlDoor, 1u) == 1;
                opened = b ? DwlSide(1u) : "none";
                a = b && DwlTake(horse, Door.RoutingSlots.Door0_Front) && DwlLaneOf(horse) == 0u;
                Simulator.Sleep(20);
                pc.FreeRoutingLane(person);
                idle = a && DwlHeld(sDwlDoor, 1u, person) && DwlIdle(sDwlDoor, 1u);
                held = b ? DwlSide(1u) : "none";
                pc.FreeRoutingLane(horse);
            }
            string end = wing > 1u ? "none" : DwlSide(wing);
            // the case is real when EA's Open met the wing open, unused and without a timer; with the switch off nobody holds it so
            sDwlMeetReal = a && b && idle == on && opened == (horseFirst && on ? CommonDoor.tSide.Front : CommonDoor.tSide.Back).ToString();
            sDwlMeetKept = held == opened && end == opened && DwlTimers() == 2 && DwlLeft() == 0;
            sDwlMeetSays = (horseFirst ? "; person behind the horse's other wing: " : "; horse after the person, she leaves first: ") + "lanes " + a + "/" + b + ", wing held open unused " + idle + ", opened to " + opened + ", then noted " + held + ", closing as " + end;
        }
        static bool DwlTake(Sim s, Slot from)
        {
            bool pref;
            return sDwlDoor.PortalComponent.LockRoutingLane(s, sDwlDoor.GetPositionOfSlot(from, s.SimDescription.AgeGenderSpecies, false), false, Route.RouteOption.None, out pref);
        }
        static uint DwlLaneOf(Sim s) { PortalComponent.LaneInfo li; return sDwlDoor.PortalComponent.GetLaneInfo(s, out li) ? li.mLaneIndex : 9u; }

        static string DwlForceWings(bool on)
        {
            if (!DwlReady()) return "no barn door or test Sims, run make first; verdict: SETUP";
            Sim horse = DwlSim(0), person = DwlSim(1);
            if (!DwlBetween(sDwlDoor, horse, new PortalComponent.LaneInfo(0u, new Slot[] { Door.RoutingSlots.Door0_Front, Door.RoutingSlots.Door0_Rear }, PortalComponent.LaneInfoFlags.PortalPlanIgnoresPortalObject)))
                return "the horse does not go between the wings; verdict: SETUP";
            string line = "";
            bool good = true, off = true;
            // from behind first: a wing that was never opened is noted as opened from the front
            for (int i = 0; i < 2; i++)
            {
                if (!DwlBothIdle()) return line + "a wing did not close in time; verdict: SETUP";
                DwlPass(horse, i == 1, 0);
                if (!sDwlLocked || sDwlCount == 0) return line + "horse took a lane " + sDwlLocked + ", door opened " + (sDwlCount > 0) + "; verdict: SETUP";
                line += (i == 0 ? "horse from behind: wings opened " : "; from the front: wings opened ") + sDwlOpen + ", closing after " + sDwlShutting + ", in use after " + DwlLeft();
                good &= sDwlOpen == 2 && sDwlShutting == 2 && DwlLeft() == 0 && sDwlCount == 1;
                off &= sDwlOpen == 1 && sDwlShutting == 1 && DwlLeft() == 0;
            }
            if (!DwlBothIdle()) return line + "; a wing did not close in time; verdict: SETUP";
            DwlPass(person, false, 0);
            line += "; person: wings opened " + sDwlOpen + ", closing after " + sDwlShutting;
            bool same = sDwlLocked && sDwlOpen == 1 && sDwlShutting == 1;
            if (!DwlBothIdle()) return line + "; a wing did not close in time; verdict: SETUP";
            int want = on ? 2 : 1;
            DwlPass(horse, true, 1);
            bool even = DwlLeft() == 0 && DwlTimers() == 0;
            line += "; all lanes freed at once: wings opened " + sDwlOpen + ", in use " + DwlLeft() + ", timers " + DwlTimers();
            if (!sDwlLocked || sDwlOpen != want) return line + ", lane taken " + sDwlLocked + "; verdict: SETUP";
            DwlPass(horse, false, 2);
            line += "; note lost on the way: wings opened " + sDwlOpen + ", in use " + DwlLeft() + ", closing after " + sDwlShutting;
            if (!sDwlLocked || sDwlOpen != want) return line + ", lane taken " + sDwlLocked + "; verdict: SETUP";
            even &= DwlLeft() == 0 && sDwlShutting == want;
            for (int i = 0; i < 2; i++)
            {
                if (!DwlBothIdle()) return line + "; a wing did not close in time; verdict: SETUP";
                DwlMeet(i == 0, on);
                line += sDwlMeetSays;
                if (!sDwlMeetReal) return line + "; verdict: SETUP";
                even &= sDwlMeetKept;
            }
            return line + "; verdict: " + (!same || !even ? "WRONG" : good ? "FIXED" : off ? "BROKEN" : "WRONG");
        }

        static string DwlForcePush()
        {
            if (!DwlReady()) return "no barn door or test Sims, run make first; verdict: SETUP";
            Sim horse = DwlSim(0), person = DwlSim(1);
            PortalComponent pc = sDwlDoor.PortalComponent;
            Slot entry = Door.RoutingSlots.Door0_Front, exit = Door.RoutingSlots.Door0_Rear;
            CASAgeGenderFlags kind = horse.SimDescription.AgeGenderSpecies;
            Vector3 spot = sDwlDoor.GetPositionOfSlot(exit, kind, true);
            float off = DwlFlat(spot, sDwlDoor.GetPositionOfSlot(exit));
            person.InteractionQueue.CancelAllInteractions();
            person.SetPosition(spot);
            Simulator.Sleep(30);
            BlockedStatus b;
            sDwlDoor.IsRoutingSlotObstructed(horse, exit, horse, true, Route.RouteOption.None, kind, true, out b);
            string line = "idle person on the horse's end, " + off.ToString("0.0") + " m from a person's end, orders " + person.InteractionQueue.Count + ", end " + b;
            if (off <= kDwlEnd + 0.1f || b != BlockedStatus.BlockedBySim || person.InteractionQueue.Count > 0 || DwlFlat(person.Position, spot) > 0.3f || !RoutingComponent.IsSimPushable(horse, person)) return line + "; verdict: SETUP";
            bool pref;
            bool got = pc.LockRoutingLane(horse, sDwlDoor.GetPositionOfSlot(entry, kind, false), false, Route.RouteOption.None, out pref);
            bool moved = DwlGone(person, spot);
            pc.FreeRoutingLane(horse);
            line += "; horse got a lane " + got + ", the person stepped aside " + moved;
            // Control: EA asks a Sim who stands on a person's end when a person comes.
            if (!DwlQuiet(person) || !DwlQuiet(horse)) return line + "; the Sims did not come to rest; verdict: SETUP";
            Vector3 mine = sDwlDoor.GetPositionOfSlot(exit);
            horse.SetPosition(sDwlDoor.GetPositionOfSlot(entry, kind, false));
            person.SetPosition(mine);
            Simulator.Sleep(30);
            List<Sim> ask = new List<Sim>();
            ask.Add(person);
            RoutingComponent.PushSimsStatic(horse, ask, SimRoutingComponent.PushSimsAwayDistanceMin, SimRoutingComponent.PushSimsAwayDistanceMax, true, true);
            bool can = DwlGone(person, mine);
            line += "; asked by the game's push alone she steps aside " + can;
            return line + "; verdict: " + (!got || !can ? "SETUP" : moved ? "FIXED" : "BROKEN");
        }

        static bool DwlGone(Sim s, Vector3 from)
        {
            int t = System.Environment.TickCount;
            while (unchecked(System.Environment.TickCount - t) < 15000)
            {
                if (DwlFlat(s.Position, from) > 0.6f) return true;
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
            List<Lot> lots = DwlLots();
            if (LotManager.ActiveLot != null && !LotManager.ActiveLot.IsWorldLot) lots.Insert(0, LotManager.ActiveLot);
            if (lots.Count == 0) return "no lot; verdict: SETUP";
            Sim walker = DwlBorn("Dora", false, lots[0].GetCenterPosition()), other = DwlBorn("Dina", false, lots[0].GetCenterPosition());
            if (walker == null || other == null) return "test Sims missing; verdict: SETUP";
            int doors = 0;
            string last = "";
            for (int i = 0; i < lots.Count && doors < 30; i++)
            {
                List<CommonDoor> gates = DwlGates(lots[i]);
                for (int k = 0; k < gates.Count && doors < 30; k++)
                {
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

        // EA's plan through a lane, and the same with the walls not counted.
        static string DwlPlans(CommonDoor d, Sim s, PortalComponent.LaneInfo lane, out bool eaOk)
        {
            Route r = s.CreateRoute();
            r.SetOption(Route.RouteOption.CreateSubPaths, false);
            r.AddObjectToIgnoreForRoute(d.ObjectId);
            r.PlanToPointFromPoint(d.GetPositionOfSlot(lane.mLaneSlots[0], s.SimDescription.AgeGenderSpecies, false), d.GetPositionOfSlot(lane.mLaneSlots[1], s.SimDescription.AgeGenderSpecies, true));
            eaOk = DwlOk(r);
            return "the game's plan through the free lane " + r.PlanResult.mType + ", as a plain piece " + (DwlStraight(d.PortalComponent, d, s, lane) != null);
        }

        static void DwlWalkTask()
        {
            try
            {
                Sim s = DwlSim(0);
                s.ClearExitReasons();
                Route r = DwlRoute(s, sDwlGate);
                Vector3 at;
                if (!DwlOk(r) || !DwlEntry(r, sDwlGate, out at)) { sDwlWalkEnd = "no way"; return; }
                sDwlWalkEnd = "walk ended " + s.RoutingComponent.DoRoute(r);
            }
            catch (Exception e) { sDwlWalkEnd = "walk " + e.GetType().Name; throw; }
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

        static string DwlForceLane()
        {
            Sim walker = DwlSim(0), other = DwlSim(1);
            if (sDwlGate == null || sDwlGate.HasBeenDestroyed || walker == null || other == null) return "no opening or test Sims, run make first; verdict: SETUP";
            PortalComponent pc = sDwlGate.PortalComponent;
            walker.SetPosition(sDwlGo);
            Simulator.Sleep(30);
            bool pref = true;
            List<Slot> mine = pc.GetStartSlotsForApproachingSim(walker, sDwlIn, ref pref);
            mine.RemoveAll(delegate(Slot one) { return one == Slot.None; });
            if (mine.Count != 2) return "start ends " + mine.Count + "; verdict: SETUP";
            Slot planned = sDwlGate.GetNearestSlot(walker, false, sDwlIn, mine.ToArray()), free = mine[0] == planned ? mine[1] : mine[0];
            uint busyLane = pc.GetLaneIndexFromSlot(planned), freeLane = pc.GetLaneIndexFromSlot(free);
            bool eaOk, pr;
            string line = DwlPlans(sDwlGate, walker, new PortalComponent.LaneInfo(freeLane, new Slot[] { free, pc.GetPairedSlot(free) }, PortalComponent.LaneInfoFlags.PortalPlanIgnoresPortalObject), out eaOk);
            PortalComponent.LaneInfo li;
            bool held = pc.LockRoutingLane(other, sDwlGate.GetPositionOfSlot(pc.GetPairedSlot(planned)), false, Route.RouteOption.None, out pr) && pc.GetLaneInfo(other, out li) && li.mLaneIndex == busyLane;
            if (!held || eaOk) { pc.FreeRoutingLane(other); return line + "; planned lane held by the other Sim " + held + "; verdict: SETUP"; }
            sDwlWalkEnd = "";
            Simulator.AddObject(new LoopTask(DwlWalkTask));
            string has = "none", passed = "nowhere";
            int from = System.Environment.TickCount;
            float before = 9f, z;
            while (sDwlWalkEnd == "" && unchecked(System.Environment.TickCount - from) < 90000)
            {
                if (walker.HasBeenDestroyed || sDwlGate.HasBeenDestroyed) break;
                if (pc.GetLaneInfo(walker, out li)) has = li.mLaneIndex == busyLane ? "taken" : "free";
                float w = DwlWhere(walker.Position, out z);
                if (passed == "nowhere" && before > 0f && before < 2f && z <= 0f) passed = Math.Abs(w - busyLane) < Math.Abs(w - freeLane) ? "taken" : "free";
                before = z;
                Simulator.Sleep(0);
            }
            if (sDwlWalkEnd == "") walker.RoutingComponent.KillRoute(false);
            pc.FreeRoutingLane(other);
            line += "; she holds the " + has + " lane and passes in the " + passed + " lane, " + (sDwlWalkEnd == "" ? "walk not ended" : sDwlWalkEnd);
            bool there = DwlFlat(walker.Position, sDwlTo) < 1f;
            return line + ", arrived " + there + "; verdict: " + (has != "free" || passed == "nowhere" ? "SETUP" : !there ? "WRONG" : passed == "free" ? "FIXED" : "BROKEN");
        }
    }
}

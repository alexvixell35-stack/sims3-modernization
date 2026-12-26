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
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Repro grouptrip-force (docs/9300): four household Sims, one car with one passenger seat, and the order a player gives on the map,
    // "Visit With..." on a community lot with the three others picked. Nothing of the trip itself is made by the test.
    //   grouptrip_force {op: setup, who?: near|far|busy|lost|eacancel|click|save}   near: all four are up and at home, wherever they are; far: the last one stands off the lot, as far as EA's
    //       picker allows (kMaxDistanceForGoHereWith); busy: the last one is in the middle of another order;
    //       lost: a fright takes the last one out of the group while he walks to the car (r22-tr1: a coward ran away and stayed at home). Missing people are made (three grown-ups, one
    //       child). Every other vehicle of the family counts as taken until undo.
    //       eacancel: the same with EA's own CancelAllInteractions; click: the player clicks the leader's trip away on the queue on screen (HudModel.CancelInteraction)
    //       when the leader has arrived and somebody has not: nobody may be told to come after him then.
    //       save: the game is paused as soon as three of them have got into a vehicle and nobody is there yet, for a save in the middle of the trip.
    //   Every arm takes the same four people and, while the menu offers it, the same lot. Whoever is ready waits for the others (r22-rt3b: free will took them inside again, and the
    //       four were never ready together); setup says for each who is missing why. Nobody has work or school that day.
    //   {op: mark}  for a save on the way: the state of the four into the log, the watch of the test ends. {op: settled} after the load: {settled, line}, and the verdict of the load.
    //   From setup to trigger the four stand still, all on the ground floor: r22-tr2 had the leader and a rider nose to nose at the lift of the flat
    //       for 20 sim-minutes, and the trip was over before she reached a car.
    //   {op: trigger}  gives the order. {op: over}  {over}: all four arrived, or the trip has ended. {op: read}  the verdict. {op: undo}  brings them home.
    // While the trip lasts, one line per Sim every 3 sim-minutes goes to ts3native.log: vehicle, seat, riding unseen, lot, arrival,
    // and one line for every change of what a Sim does or of his exit reasons. Each trip has a prefix of its own (ts3native keeps 400 lines per prefix).
    // A Sim on a route who has not moved for 3 sim-minutes gets a line of his own: EA's route action (what he waits for), his route's plan, who stands within 1.5 m.
    // verdict NO CASE: the trip was over before anybody got into a vehicle, so nothing of docs/9300 was asked.
    // Riding unseen: seated without a slot (Slot.None); Vehicle.RouteToAndGetIn then never fades him in again.
    public static partial class Handlers
    {
        static void RegisterForceGroupTrip() { Dispatcher.Register("grouptrip_force", FgtRun); }

        sealed class FgtBusy : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, FgtBusy>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "busy"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public float Minutes = float.MaxValue;
            protected override bool Run()
            {
                float from = FgtNow();
                while (FgtNow() - from < Minutes && !Actor.WaitForExitReason(Sim.kWaitForExitReasonDefaultTime, ExitReason.Default)) { }
                return true;
            }
        }

        const int kFgtWould = 80003, kFgtSeats = 80000, kFgtBack = 80009;
        static readonly List<Sim> sFgtSims = new List<Sim>();  // the leader first
        static readonly List<IOwnableVehicle> sFgtHeld = new List<IOwnableVehicle>();
        static readonly Dictionary<Sim, float> sFgtArrived = new Dictionary<Sim, float>();
        static readonly Dictionary<Sim, string> sFgtRode = new Dictionary<Sim, string>();
        static CarOwnable sFgtCar;
        static Lot sFgtTo;
        static string sFgtWho1762;
        static int[] sFgtBase;
        static bool sFgtOn;
        static int sFgtUnseen, sFgtRun;
        static float sFgtFrom;
        static string sFgtEnd, sFgtTag;
        static int sFgtTrips;
        static bool sFgtSame;
        const string kFgtPaused = "paused for the save";
        static float sFgtClick;       // when the player clicked, < 0 = not yet
        static int sFgtClickAway;     // riders who were not there at the click
        // kept from arm to arm and over a load: numbers only, looked up again in the household and the town
        static readonly List<ulong> sFgtFour = new List<ulong>();
        static ulong sFgtLotId;

        static float FgtNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        static object FgtRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFgtBack + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup") { FgtSetup(a.Str("who", "near"), a); r["lot"] = sFgtTo.Name; r["who"] = sFgtWho1762; return r; }
            if (op == "undo") { FgtUndo(); FgtRelease(); return r; }
            if (op == "settled") return FgtSettled(c);
            if (sFgtTo == null) throw new McpException("grouptrip_force: run op setup first");
            if (op == "trigger") { sFgtBase = (int[])c.Clone(); FgtTrigger(); return r; }
            if (sFgtBase == null) throw new McpException("grouptrip_force: run op trigger before " + op);
            if (op == "mark") { r["line"] = FgtMark(); return r; }
            if (op == "over") { r["over"] = sFgtEnd != null; r["arrived"] = sFgtArrived.Count; return r; }
            if (op != "read") throw new McpException("grouptrip_force: op setup|trigger|over|read|mark|settled|undo");
            int would = c[kFgtWould] - sFgtBase[kFgtWould], fixd = c[kFgtWould + 1] - sFgtBase[kFgtWould + 1], err = c[kFgtWould + 2] - sFgtBase[kFgtWould + 2] + c[kFgtSeats + 2] - sFgtBase[kFgtSeats + 2];
            int backWould = c[kFgtBack] - sFgtBase[kFgtBack], backFixed = c[kFgtBack + 1] - sFgtBase[kFgtBack + 1];
            err += c[kFgtBack + 2] - sFgtBase[kFgtBack + 2];
            bool all = sFgtArrived.Count == sFgtSims.Count, lost = sFgtWho1762 == "lost" || sFgtWho1762 == "eacancel";
            string rode = "";
            foreach (Sim s in sFgtSims)
            {
                string v; float t;
                rode += (rode == "" ? "" : ", ") + (s == sFgtSims[0] ? "leader " : "") + (sFgtRode.TryGetValue(s, out v) ? v : "no car") + (sFgtArrived.TryGetValue(s, out t) ? " there after " + (t - sFgtFrom).ToString("0") + " min" : " NOT THERE");
            }
            bool noCase = sFgtEnd != null && err == 0 && would == 0 && fixd == 0 && backWould == 0 && backFixed == 0 && sFgtRode.Count == 0 && !all;
            string verdict = noCase ? "NO CASE (the trip ended before anybody got into a vehicle)" : err > 0 || sFgtEnd == null ? "NOBUG" : !sFgtOn && fixd == 0 && backFixed == 0 && (lost ? backWould > 0 && !all : would > 0 && sFgtUnseen > 0) ? "BROKEN"
                : sFgtOn && fixd > 0 && would == 0 && backWould == 0 && (!lost || backFixed > 0) && sFgtUnseen == 0 && all ? "FIXED" : "NOBUG";
            if (sFgtWho1762 == "click")  // no off arm: EA leaves them alone as well, the question is whether the fix does
                verdict = sFgtClick < 0f ? "NO CASE (no click: " + (sFgtEnd ?? "still under way") + ")" : err > 0 || sFgtEnd == null || !sFgtOn ? "NOBUG" : backFixed + backWould > 0 ? "FAULT (told to come after the player's click)" : "LEFT ALONE";
            string line = "grouptrip force (switch " + (sFgtOn ? "on" : "off") + "): " + sFgtWho1762 + ", four in a car with one passenger seat, riding unseen " + sFgtUnseen + ", arrived " + sFgtArrived.Count + " of " + sFgtSims.Count
                + " (" + rode + "; " + (sFgtEnd ?? "still under way") + "); " + (sFgtSame ? "same four and lot as the arm before, " : "") + (sFgtClick >= 0f ? "clicked away after " + (sFgtClick - sFgtFrom).ToString("0") + " min with " + sFgtClickAway + " not there, " : "") + "would " + would + ", fixed " + fixd + ", told to come after " + backFixed + " (would " + backWould + "), errors " + err + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line; r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgtSetup(string who, Args a)
        {
            if (who != "near" && who != "far" && who != "busy" && who != "lost" && who != "eacancel" && who != "click" && who != "save") throw new McpException("grouptrip_force: who near|far|busy|lost|eacancel|click|save");
            FgtUndo();
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) throw new McpException("grouptrip_force: no active household with a home lot");
            // four people: a grown-up leads, a child rides along if there is one
            List<Sim> fit = new List<Sim>();
            foreach (Sim s in h.Sims) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.ChildOrAbove && !s.SimDescription.IsPregnant && !s.SimInRabbitHolePosture) fit.Add(s);
            List<Sim> same = FgtSame(h);
            if (same != null) fit = same;  // the same four in every arm
            else fit.Sort(delegate(Sim x, Sim y) { return FgtOrder(x).CompareTo(FgtOrder(y)); });
            if (fit.Count == 0 || !fit[0].SimDescription.YoungAdultOrAbove) throw new McpException("grouptrip_force: no adult household Sim is in the world");
            if (fit.Count < 4)
            {
                Vector3 spot;
                if (!RrSpot(h.LotHome, null, false, out spot)) throw new McpException("grouptrip_force: the home lot has no free ground outside");
                CASAgeGenderFlags age = fit.Count == 3 && fit[2].SimDescription.TeenOrAbove ? CASAgeGenderFlags.Child : CASAgeGenderFlags.YoungAdult;
                Sim made = Sim.MakeRandomSim(spot, age, fit.Count % 2 == 0 ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female);
                if (made == null || made.Household != h) throw new McpException("grouptrip_force: could not add a Sim to the household");
                string not = "";
                foreach (Sim s in h.Sims) if (s != null && s.IsHuman && s.SimDescription.ChildOrAbove && !fit.Contains(s)) not += "; " + FgtWhy(s, false);
                throw new McpException("grouptrip_force: the household is not four people yet, " + fit.Count + " fit" + not);
            }
            List<Sim> four = fit.GetRange(0, 4);
            if (same == null && fit.Count > 4) foreach (Sim s in fit) if (s.SimDescription.Child) { if (!four.Contains(s)) four[3] = s; break; }
            Util.SelectGuard(four[0], a);
            if (PlumbBob.SelectedActor != four[0]) PlumbBob.ForceSelectActor(four[0]);
            sFgtFour.Clear();
            foreach (Sim s in four) sFgtFour.Add(s.SimDescription.SimDescriptionId);
            string missing = "";
            foreach (Sim s in four)
            {
                FgtDayOff(s);
                bool off = s == four[3] && who == "far" && FgtFar(s, four[0]);
                if (!off && !FgtHome(s, s == four[0])) missing += "; " + FgtWhy(s, s == four[0]);
                FgtWait(s);  // also behind the order that brings him
            }
            if (missing != "") throw new McpException("grouptrip_force: the four are not up and at home yet" + missing);
            Lot to = LotManager.GetLot(sFgtLotId);
            bool again = to != null && to.IsCommunityLot && FgtOrderFor(to, four).Test();
            if (!again) to = FgtLot(h.LotHome, four);
            if (who == "far" && !FgtFar(four[3], four[0]))
            {
                // the order that takes him there runs over several asks: it is not given again while it is there (that would stop it)
                if (four[3].InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere))) throw new McpException("grouptrip_force: the last one is on the way off the lot");
                List<Vector3> free = new List<Vector3>();
                for (float d = Terrain.GoHereWith.kMaxDistanceForGoHereWith - 3f; d > 10f; d -= 3f)
                    for (int k = 0; k < 16; k++)
                    {
                        Vector3 q = four[0].Position + new Vector3((float)Math.Cos(k * Math.PI / 8) * d, 0f, (float)Math.Sin(k * Math.PI / 8) * d);
                        q.y = World.GetTerrainHeight(q.x, q.z);
                        Lot l = LotManager.GetLotAtPoint(q);
                        if (l != h.LotHome && World.GetTerrainType(q) != TerrainType.WorldRoad && four[3].IsPointInLotSafelyRoutable(l, q)) free.Add(q);
                    }
                if (free.Count == 0) throw new McpException("grouptrip_force: no ground off the home lot within EA's distance for company");
                Vector3 off = free[sFgtSpot++ % free.Count];  // another place each time: the first may be one he cannot be put on
                string at = "at home " + (four[3].LotCurrent == four[0].LotCurrent) + ", walking " + four[3].IsRouting + ", " + four[0].GetDistanceToObject(four[3]).ToString("0") + " m away, places " + free.Count;
                SetupSimsAt(new List<Sim>(new Sim[] { four[3] }), null, off, true, false, false, true);
                FgtWait(four[3]);
                throw new McpException("grouptrip_force: the last one is not off the lot yet (" + at + ")");
            }
            // every arm starts from the same state, whatever ran before: no group, no trip, no vehicle, nothing to do
            string left = "";
            foreach (Sim s in four)
            {
                GroupingSituation g = s.GetSituationOfType<GroupingSituation>();
                if (g != null) g.Exit();
                if (s.GetReservedVehicle() != null) s.SetReservedVehicle(null);
                if (s.GetSituationOfType<GroupingSituation>() != null) left += " " + s.FullName + " in a group;";
                if (s.GetSituationOfType<GoHereWithSituation>() != null) left += " " + s.FullName + " on a trip;";
                if (s.GetReservedVehicle() != null) left += " " + s.FullName + " out with a vehicle;";
                if (s.Posture is SittingInVehicle) left += " " + s.FullName + " in a vehicle;";
            }
            if (left != "") throw new McpException("grouptrip_force: something of the last trip is still there:" + left);
            Route way = four[0].CreateRoute();
            way.SetOption(Route.RouteOption.EnablePlanningAsCar, true);
            to.PlanToLotEx(way);
            if (!way.PlanResult.Succeeded())
            {
                Vector3 spot;
                if (RrSpot(h.LotHome, null, false, out spot)) SetupSimsAt(new List<Sim>(new Sim[] { four[0] }), h.LotHome, spot, true, true, true, true);
                throw new McpException("grouptrip_force: the leader has no way to the lot from where he stands yet (" + way.PlanResult.mType + ")");
            }
            foreach (Sim s in h.Sims) if (s != null && s.Inventory != null) foreach (IOwnableVehicle v in s.Inventory.FindAll<IOwnableVehicle>(false)) FgtHold(v);
            foreach (Vehicle v in Sims3.Gameplay.Queries.GetObjects<Vehicle>()) if (v.GetOwnerLot() == h.LotHome) FgtHold(v as IOwnableVehicle);
            sFgtCar = GlobalFunctions.CreateObjectOutOfWorld("CarSports") as CarOwnable;
            if (sFgtCar == null) throw new McpException("grouptrip_force: no sports car");
            sFgtCar.SetOwnerLot(h.LotHome);
            sFgtCar.LotHome = h.LotHome;
            bool parked = false;
            foreach (ParkingSpace p in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(h.LotHome))
                if (!parked && p.GetType() == typeof(ParkingSpace) && p.ReservedVehicle == null && p.GetParkedVehicle() == null) parked = p.TryParkVehicle(sFgtCar);
            if (!parked && !four[0].Inventory.TryToAdd(sFgtCar)) throw new McpException("grouptrip_force: no place for the car");
            // the wait of the four is also the other order of the one in busy
            sFgtSims.AddRange(four);
            string state = "";
            foreach (Sim s in four) state += ", " + s.FullName + " " + s.Position.x.ToString("0") + "/" + s.Position.y.ToString("0.0") + "/" + s.Position.z.ToString("0") + " room " + s.RoomId + (s.IsAtHome ? " at home" : " away");
            sFgtTag = "grouptrip-" + who + "-" + ++sFgtTrips;
            DiagLine(sFgtTag + ": start (switch groupcarsecond " + (ModOn("groupcarsecond") == true ? "on" : "off") + "), to " + to.Name + ", car " + (parked ? "parked at home" : "in the leader's pocket") + ", other vehicles held " + sFgtHeld.Count + state);
            sFgtWho1762 = who; sFgtTo = to;
            sFgtSame = same != null && again;
            sFgtLotId = to.LotId;
        }

        // The four of the arm before, if they all still belong to this family.
        static List<Sim> FgtSame(Household h)
        {
            List<Sim> r = new List<Sim>();
            foreach (ulong id in sFgtFour) foreach (Sim s in h.Sims) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription.SimDescriptionId == id) r.Add(s);
            return r.Count == 4 ? r : null;
        }

        // No car pool, school bus or shift takes one of them away in the middle of an arm.
        static void FgtDayOff(Sim s)
        {
            Sims3.Gameplay.Careers.Occupation job = s.Occupation;
            if (job != null && !job.IsDayOff) job.TakePaidTimeOff(1);
            Sims3.Gameplay.Careers.School school = s.CareerManager != null ? s.CareerManager.School : null;
            if (school != null && !school.IsDayOff) school.TakePaidTimeOff(1);
        }

        // He stands and waits for the others, with his needs up. An order that is already there (EA's teleport home) runs first.
        static void FgtWait(Sim s)
        {
            if (s.InteractionQueue.HasInteractionOfType(typeof(FgtBusy))) return;
            if (!s.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere))) s.InteractionQueue.CancelAllInteractions();
            if (s.Motives != null) foreach (CommodityKind k in kShownMotives) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            if (!s.InteractionQueue.Add(FgtBusy.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("grouptrip_force: " + s.FullName + " does not take the order to wait");
        }

        // After a setup that failed they would wait for ever.
        static void FgtRelease()
        {
            Household h = Household.ActiveHousehold;
            if (h != null) foreach (Sim s in h.Sims) if (s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteractionOfType(typeof(FgtBusy))) s.InteractionQueue.CancelAllInteractions();
        }

        // Who is missing, and why.
        static string FgtWhy(Sim s, bool outside)
        {
            if (s.HasBeenDestroyed || !s.InWorld) return s.FullName + ": not in the world";
            InteractionInstance i = s.CurrentInteraction;
            string why = (s.SimInRabbitHolePosture ? " in a rabbit hole," : "") + (s.SimDescription.IsPregnant ? " pregnant," : "") + (s.IsAtHome ? "" : " not at home,") + (s.IsSleeping ? " asleep," : "") + (s.Parent != null ? " held by " + s.Parent.GetType().Name + "," : "")
                + (Math.Abs(s.Position.y - World.GetTerrainHeight(s.Position.x, s.Position.z)) < 0.5f ? "" : " not on the ground floor,") + (outside && s.RoomId != 0 ? " inside," : "") + (s.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere)) ? " the order that brings him has not run," : "");
            return s.FullName + ":" + why + " at " + s.Position.x.ToString("0") + "/" + s.Position.y.ToString("0.0") + "/" + s.Position.z.ToString("0") + " room " + s.RoomId + ", " + (s.Posture != null ? s.Posture.GetType().Name : "no posture") + ", doing " + (i != null ? i.GetType().Name : "nothing") + ", in the queue " + s.InteractionQueue.Count;
        }

        // Before a save on the way: what each of them does. The test's own task and marks do not go into the save.
        static string FgtMark()
        {
            if (sFgtEnd != kFgtPaused) throw new McpException("grouptrip_force: no save on the way, the trip did not get there: " + (sFgtEnd ?? "still under way"));
            sFgtRun++;
            AppDomain.CurrentDomain.SetData("ts3fixes.carseats.trace", null);
            foreach (IOwnableVehicle v in sFgtHeld) if (v != null && !v.HasBeenDestroyed) v.PendingUse = false;
            string line = "grouptrip save on the way (switch " + (sFgtOn ? "on" : "off") + ")";
            foreach (Sim s in sFgtSims) line += "; " + FgtState(s);
            DiagLine(line);
            sFgtSims.Clear(); sFgtHeld.Clear(); sFgtArrived.Clear(); sFgtRode.Clear();
            sFgtCar = null; sFgtTo = null; sFgtWho1762 = null; sFgtFrom = -1f;
            return line;
        }

        static string FgtState(Sim s)
        {
            SittingInVehicle p = s.Posture as SittingInVehicle;
            Vehicle v = p != null ? p.Container as Vehicle : null, mine = s.GetReservedVehicle();
            InteractionInstance i = s.CurrentInteraction;
            return s.FullName + " " + (p == null ? "on foot" : v == null || v.HasBeenDestroyed ? "in a vehicle that is GONE" : "in " + v.GetType().Name + (v.Driver == s ? " driving" : p.SeatSlot == Slot.None ? " without a seat" : ""))
                + (mine != null ? ", his vehicle " + mine.GetType().Name + (mine.HasBeenDestroyed ? " GONE" : "") : "") + (s.IsAtHome ? ", at home" : s.LotCurrent != null && s.LotCurrent.LotId == sFgtLotId ? ", at the goal" : ", away") + ", doing " + (i != null ? i.GetType().Name : "nothing") + ", in the queue " + s.InteractionQueue.Count;
        }

        // After the load: settled = all four are in the world, out of every vehicle and rid of the orders of the trip.
        static object FgtSettled(int[] c)
        {
            if (sFgtBase == null || sFgtFour.Count != 4) throw new McpException("grouptrip_force: run setup, trigger and mark before the save");
            if (sFgtSims.Count > 0) throw new McpException("grouptrip_force: run op mark before the save");
            if (sFgtFrom < 0f) sFgtFrom = FgtNow();
            Dictionary<string, object> r = Util.Obj();
            int there = 0;
            bool rest = true;
            string line = "";
            Household h = Household.ActiveHousehold;
            foreach (ulong id in sFgtFour)
                foreach (Sim s in h.Sims)
                {
                    if (s == null || s.SimDescription.SimDescriptionId != id) continue;
                    if (s.HasBeenDestroyed || !s.InWorld) { line += "; " + FgtWhy(s, false); continue; }
                    there++;
                    line += "; " + FgtState(s);
                    Vehicle mine = s.GetReservedVehicle();
                    if (s.Posture is SittingInVehicle || s.InteractionQueue.HasInteractionOfType(typeof(VisitCommunityLot)) || s.InteractionQueue.HasInteractionOfType(typeof(FollowerMeetUpAtPoint)) || s.GetSituationOfType<GoHereWithSituation>() != null || mine != null && mine.HasBeenDestroyed) rest = false;
                }
            int err = 0;
            for (int i = kFgtSeats + 2; i <= kFgtBack + 2; i += 3) err += Math.Max(0, c[i] - sFgtBase[i]);
            bool done = there == 4 && rest;
            line = "grouptrip load (" + (FgtNow() - sFgtFrom).ToString("0") + " min after the load): in the world " + there + " of 4" + line + "; errors " + err + "; verdict: " + (done && err == 0 ? "SETTLED" : "NOT SETTLED");
            r["settled"] = done; r["line"] = line; r["errors"] = err;
            DiagLine(line);
            return r;
        }

        static int FgtOrder(Sim s) { return s == PlumbBob.SelectedActor && s.SimDescription.YoungAdultOrAbove ? 0 : s.SimDescription.YoungAdultOrAbove ? 1 : s.SimDescription.Teen ? 2 : 3; }

        // Up and at home, inside or out, on the ground floor (no lift or stairs on the way out); else he is brought home. The leader outside: a trip in which he
        // did not get out of a room for 40 minutes ended before anybody drove (r22-tr2-2350), and that says nothing about the seats.
        static bool FgtHome(Sim s, bool outside)
        {
            if (s.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere))) return false;
            bool ground = Math.Abs(s.Position.y - World.GetTerrainHeight(s.Position.x, s.Position.z)) < 0.5f;  // not upstairs, not on a roof
            return (s.IsAtHome && !s.IsSleeping && s.Parent == null && ground && (!outside || s.RoomId == 0)) || FcsReady(s);
        }

        static int sFgtSpot;  // which of the free places off the lot is tried next
        static bool FgtFar(Sim s, Sim leader) { return s.LotCurrent != leader.LotCurrent && !s.IsRouting && !s.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere)) && leader.GetDistanceToObject(s) <= Terrain.GoHereWith.kMaxDistanceForGoHereWith; }

        static void FgtHold(IOwnableVehicle v)
        {
            if (v == null || v is Boat || v.PendingUse || sFgtHeld.Contains(v)) return;
            v.PendingUse = true;
            sFgtHeld.Add(v);
        }

        static InteractionInstance FgtOrderFor(Lot lot, List<Sim> four)
        {
            Type t = typeof(Terrain).Assembly.GetType("Sims3.Gameplay.Core.VisitCommunityLotWith");
            InteractionDefinition d = (InteractionDefinition)t.GetField("VisitWithSingleton", BindingFlags.Static | BindingFlags.Public).GetValue(null);
            InteractionInstance i = d.CreateInstance(lot, four[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            i.SelectedObjects = new List<object>(new object[] { four[1], four[2], four[3] });
            return i;
        }

        // The nearest community lot to which nobody walks and which the menu offers.
        static Lot FgtLot(Lot home, List<Sim> four)
        {
            Lot best = null;
            float bestD = float.MaxValue;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l.IsHouseboatLot() || l.FindFrontDoor() == null) continue;
                float d = (l.Position - home.Position).Length();
                if (d < 2f * Car.GetWorldDrivingMinimumDistance() || d >= bestD || !Terrain.ArePointsConnectedByLand(home.Position, l.Position) || !FgtOrderFor(l, four).Test()) continue;
                best = l; bestD = d;
            }
            if (best == null) throw new McpException("grouptrip_force: the menu offers no community lot at driving distance");
            return best;
        }

        static void FgtTrigger()
        {
            bool? on = ModOn("groupcarsecond");
            sFgtOn = on == true;
            sFgtFrom = FgtNow(); sFgtEnd = null; sFgtUnseen = 0; sFgtClick = -1f; sFgtClickAway = 0;
            sFgtArrived.Clear(); sFgtRode.Clear();
            AppDomain.CurrentDomain.SetData("ts3fixes.carseats.trace", "on");  // ts3fixes says which way each rider goes ("carseats: ..." lines)
            Sim leader = sFgtSims[0];
            InteractionInstance trip = FgtOrderFor(sFgtTo, sFgtSims);
            foreach (Sim s in sFgtSims) if (!(sFgtWho1762 == "busy" && s == sFgtSims[3])) s.InteractionQueue.CancelAllInteractions();  // the wait of setup
            if (!leader.InteractionQueue.Add(trip)) throw new McpException("grouptrip_force: the leader takes no order");
            int run = ++sFgtRun;
            Simulator.AddObject(new OneShotFunctionTask(delegate { FgtWatch(run, trip); }));
        }

        static void FgtWatch(int run, InteractionInstance trip)
        {
            float said = float.MinValue, idle = FgtNow();
            Dictionary<Sim, bool> hidden = new Dictionary<Sim, bool>();
            Dictionary<Sim, string> doing = new Dictionary<Sim, string>();
            Dictionary<Sim, Vector3> stood = new Dictionary<Sim, Vector3>();
            Dictionary<Sim, float> since = new Dictionary<Sim, float>();
            bool ea = sFgtWho1762 == "eacancel", frightened = sFgtWho1762 != "lost" && !ea;
            while (run == sFgtRun && sFgtEnd == null)
            {
                Simulator.Sleep(5u);
                if (run != sFgtRun) return;
                float now = FgtNow();
                bool tell = now - said >= 3f, moving = false;
                if (tell) said = now;
                foreach (Sim s in sFgtSims)
                {
                    if (s.HasBeenDestroyed) { sFgtEnd = s.FullName + " is gone"; break; }
                    SittingInVehicle p = s.Posture as SittingInVehicle;
                    Vehicle v = p != null ? p.Container as Vehicle : null;
                    bool unseen = v != null && p.SeatSlot == Slot.None;
                    if (v != null)
                    {
                        moving = true;
                        sFgtRode[s] = v.GetType().Name + (v == sFgtCar ? "" : " #" + (v.ObjectId.Value % 1000)) + (v.Driver == s ? " driving" : "");
                    }
                    if (unseen && !hidden.ContainsKey(s)) { hidden[s] = true; sFgtUnseen++; }
                    if (v == null && !(s.Posture is RidingPosture) && s.LotCurrent == sFgtTo && !sFgtArrived.ContainsKey(s)) sFgtArrived[s] = now;
                    InteractionInstance i = s.CurrentInteraction;
                    if (!frightened && s == sFgtSims[3] && i is FollowerMeetUpAtPoint && s.IsRouting)
                    {
                        if (ea)
                        {
                            s.InteractionQueue.CancelAllInteractions();  // what lightning, a meteor or an answered phone call
                            frightened = true;
                            DiagLine(sFgtTag + ": t+" + (now - sFgtFrom).ToString("0") + " " + s.FullName + ": all orders cancelled by EA's own method");
                            continue;
                        }
                        // as a reaction does it: a higher order for a short time, which ends the one he has
                        FgtBusy fright = (FgtBusy)FgtBusy.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false);
                        fright.Minutes = 8f;
                        frightened = s.InteractionQueue.AddNext(fright);
                        DiagLine(sFgtTag + ": t+" + (now - sFgtFrom).ToString("0") + " " + s.FullName + " is frightened, taken " + frightened);
                    }
                    string does = (i != null ? i.GetType().Name + (i.Autonomous ? " by himself" : "") : "nothing") + ", exit reason " + s.ExitReason + ", in the queue " + s.InteractionQueue.Count + (v != null ? ", in " + v.GetType().Name + (v.HasBeenDestroyed ? " that is GONE" : "") : "");
                    string did;
                    if (!doing.TryGetValue(s, out did) || did != does)
                    {
                        doing[s] = does;
                        DiagLine(sFgtTag + ": t+" + (now - sFgtFrom).ToString("0.0") + " " + s.FullName + " now: " + does);
                    }
                    if (!sFgtArrived.ContainsKey(s) && s.InteractionQueue.HasInteractionOfType(typeof(VisitCommunityLot))) moving = true;  // on his way after the group
                    Vector3 was;
                    if (v != null || !s.IsRouting || !stood.TryGetValue(s, out was) || (s.Position - was).Length() > 0.3f) { stood[s] = s.Position; since[s] = now; }
                    else if (tell && now - since[s] >= 3f) DiagLine(sFgtTag + ": t+" + (now - sFgtFrom).ToString("0") + " " + s.FullName + " stands on his route for " + (now - since[s]).ToString("0") + " min: " + FgtWaits(s));
                    if (tell)
                    {
                        DiagLine(sFgtTag + ": " + (sFgtOn ? "on" : "off") + " t+" + (now - sFgtFrom).ToString("0") + " " + s.FullName + (s == sFgtSims[0] ? " (leader)" : "") + (s.SimDescription.Child ? " (child)" : "")
                            + ": vehicle " + (v != null ? v.GetType().Name + " #" + (v.ObjectId.Value % 1000) : "none") + ", seat " + (v == null ? "-" : v.Driver == s ? "driver" : unseen ? "NONE" : "0x" + ((uint)p.SeatSlot).ToString("X8")) + ", unseen " + unseen
                            + ", at " + s.Position.x.ToString("0") + "/" + s.Position.z.ToString("0") + (s.LotCurrent == sFgtTo ? ", at the goal" : "") + ", y " + s.Position.y.ToString("0.0") + ", doing " + (i != null ? i.GetType().Name : "nothing") + (s.IsRouting ? " routing" : ""));
                    }
                }
                if (sFgtEnd != null) break;
                if (sFgtWho1762 == "save" && sFgtRode.Count >= 3 && sFgtArrived.Count == 0)
                {
                    SetSpeed(new Args(new Dictionary<string, object> { { "speed", "pause" } }));
                    sFgtEnd = kFgtPaused;
                    break;
                }
                if (sFgtWho1762 == "click")
                {
                    Sim lead = sFgtSims[0];
                    if (sFgtClick < 0f && sFgtArrived.ContainsKey(lead) && sFgtArrived.Count < sFgtSims.Count && lead.InteractionQueue.HasInteraction(trip))
                    {
                        if (PlumbBob.SelectedActor != lead) { Util.SelectGuard(lead, new Args(new Dictionary<string, object>())); PlumbBob.ForceSelectActor(lead); }
                        sFgtClickAway = sFgtSims.Count - sFgtArrived.Count;
                        bool took = Sims3.Gameplay.UI.Responder.Instance.HudModel.CancelInteraction(trip.Id);  // the queue on screen
                        DiagLine(sFgtTag + ": t+" + (now - sFgtFrom).ToString("0") + " the player clicks the trip away, taken " + took + ", not there yet " + sFgtClickAway);
                        if (!took) { sFgtEnd = "the click was not taken"; break; }
                        sFgtClick = now;
                    }
                    if (sFgtClick >= 0f)
                    {
                        if (now - sFgtClick > 30f) { sFgtEnd = "30 min after the click"; break; }  // six looks of the fix (every 5 min)
                        continue;
                    }
                }
                if (sFgtArrived.Count == sFgtSims.Count) { sFgtEnd = "all there"; break; }
                if (moving || sFgtSims[0].InteractionQueue.HasInteraction(trip)) idle = now;
                else if (now - idle > 30f) sFgtEnd = "the trip ended " + (now - sFgtFrom).ToString("0") + " min after the order";  // time to walk in from the car
                if (now - sFgtFrom > 300f) sFgtEnd = "300 min are over";
            }
        }

        // What a Sim waits for on his route: EA's route action, the plan, the Sims around him.
        static string FgtWaits(Sim s)
        {
            Sims3.Gameplay.Routing.RouteAction act = s.SimRoutingComponent.GetCurrentRouteAction();
            Route way = s.SimRoutingComponent.GetCurrentRoute();
            string near = "";
            foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>(s.Position, 1.5f))
            {
                if (o == s || Math.Abs(o.Position.y - s.Position.y) > 1f) continue;
                InteractionInstance i = o.CurrentInteraction;
                Sims3.Gameplay.Routing.RouteAction his = o.SimRoutingComponent.GetCurrentRouteAction();
                near += (near == "" ? "" : "; ") + o.FullName + " " + (o.Position - s.Position).Length().ToString("0.0") + " m, " + (i != null ? i.GetType().Name : "nothing") + (o.IsRouting ? " routing, " + (his != null ? his.GetType().Name : "no action") : "");
            }
            return "action " + (act != null ? act.GetType().Name : "none") + ", plan " + (way != null ? way.PlanResult.mType + " blocker " + way.PlanResult.mBlockerType : "none")
                + ", exact " + s.Position.x.ToString("0.0") + "/" + s.Position.y.ToString("0.0") + "/" + s.Position.z.ToString("0.0") + " room " + s.RoomId + ", near " + (near == "" ? "nobody" : near);
        }

        static void FgtUndo()
        {
            sFgtRun++;
            AppDomain.CurrentDomain.SetData("ts3fixes.carseats.trace", null);
            foreach (Sim s in sFgtSims)
                if (s != null && !s.HasBeenDestroyed)
                {
                    GroupingSituation g = s.GetSituationOfType<GroupingSituation>();
                    if (g != null) g.Exit();
                    s.InteractionQueue.CancelAllInteractions();
                }
            if (sFgtCar != null && !sFgtCar.HasBeenDestroyed)
            {
                foreach (Sim o in sFgtCar.Occupants) if (o != null) sFgtCar.GetOut(o, true);
                foreach (Sim s in sFgtSims) if (s != null && !s.HasBeenDestroyed && s.GetReservedVehicle() == sFgtCar) s.SetReservedVehicle(null);
                if (sFgtCar.Parent != null) sFgtCar.UnParent();
                if (sFgtCar.InInventory && sFgtCar.ItemComp.InventoryParent != null) sFgtCar.ItemComp.InventoryParent.RemoveByForce(sFgtCar);
                if (!sFgtCar.HasBeenDestroyed) sFgtCar.Destroy();
            }
            foreach (IOwnableVehicle v in sFgtHeld) if (v != null && !v.HasBeenDestroyed) v.PendingUse = false;
            sFgtSims.Clear(); sFgtHeld.Clear(); sFgtArrived.Clear(); sFgtRode.Clear();
            sFgtCar = null; sFgtTo = null; sFgtBase = null; sFgtWho1762 = null; sFgtEnd = null;
        }
    }
}

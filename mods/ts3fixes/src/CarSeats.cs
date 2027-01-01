using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Seats for a group that drives together (docs/9300). Four switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   groupcarseats   [80000-80002] the leader of a group takes the household car that seats the most of them
    //   groupcarsecond  [80003-80005] riders without a seat take a second household car, or a taxi together, in place of riding unseen
    //   vehrespecttrip  [80006-80008] a car another member drove to this lot is taken only when no other car will do
    //   groupfollowback [80009-80011] a rider who loses the trip on the way (fright, need, no way) is told to come after the group
    //
    // Never touched: the car the player picked, the vehicle a Sim is out with, his own preferred vehicle.
    // The hook is on Sim.GetVehicle, above GetOwnedAndUsableVehicle, so it also works on top of a mod that replaces that one.
    public static partial class Fixes
    {
        const int kCstSeats = 80000, kCstSecond = 80003, kCstTrip = 80006, kCstBack = 80009;
        const BindingFlags kCstAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CstDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CstTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CstDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CstHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void CstDestFn(Route route, out Vector3 point, out Vector3 dir);
        static readonly MethodInfo sCstDest = typeof(GoHereWithSituation).GetMethod("GetRouteDestination", kCstAll);
        static readonly Type sCstState = typeof(GoHereWithSituation).GetNestedType("GoToPointState", kCstAll);
        static readonly MethodInfo sCstAsk = sCstState != null ? sCstState.GetMethod("ShouldAddInteraction", kCstAll) : null, sCstClock = typeof(GoHereWithSituation).GetMethod("TimeoutTimerCallback", kCstAll);

        static void ApplyCarSeats()
        {
            if (ShortcutOn("groupcarseats") || ShortcutOn("vehrespecttrip"))
                Patch(typeof(Sim), "GetVehicle", new Type[] { typeof(Lot), typeof(bool) }, typeof(CstPickHook), "GetHook", "GetOrig");  // for groupcarseats
            if (ShortcutOn("groupcarsecond") && CstHave("groupcarsecond", sCstDest, "GoHereWithSituation.GetRouteDestination") && CstHave("groupcarsecond", sCstAsk, "GoToPointState.ShouldAddInteraction")
                && CstHave("groupcarsecond", sCstClock, "GoHereWithSituation.TimeoutTimerCallback"))
            {
                CstWorld();
                Patch(typeof(GetInCarPassenger), "Run", Type.EmptyTypes, typeof(CstRideHook), "RideHook", "RideOrig");
                Patch(typeof(SimRoutingComponent), "TriggerOnPreCarFollowRouteEvent", Type.EmptyTypes, typeof(CstLeaveHook), "LeaveHook", "LeaveOrig");
                Patch(sCstState, "ShouldAddInteraction", new Type[] { typeof(Sim) }, typeof(CstAskHook), "AskHook", "AskOrig");
                Patch(typeof(GoHereWithSituation), "TimeoutTimerCallback", Type.EmptyTypes, typeof(CstClockHook), "ClockHook", "ClockOrig");
            }
            if (ShortcutOn("groupfollowback") && CstHave("groupfollowback", sCstDest, "GoHereWithSituation.GetRouteDestination"))
            {
                CstWorld();
                ApplyPlayerClick();
                Patch(typeof(GoHereWithSituation), "RemoveFollower", new Type[] { typeof(Sim), typeof(bool) }, typeof(CstLostHook), "LostHook", "LostOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // How good a car is for a group: seats that get used first, then a car nobody else counts on.
        internal static int CstRank(int seats, int need, bool claimed) { return Math.Min(seats, need) * 2 + (claimed ? 0 : 1); }

        // Who rides where. own[i]: passenger seats of the car rider i can bring, 0 = he can only call a taxi, -1 = neither (a child).
        // cab: passenger seats of a taxi, the caller sits in one of them. Result: -1 = the leader's car, i = a car of his own, j = with rider j.
        internal static int[] CstSplit(int seats, int[] own, int cab)
        {
            int[] with = new int[own.Length];
            for (int i = 0; i < with.Length; i++) with[i] = -1;
            int over = own.Length - Math.Max(0, seats);
            while (over > 0)
            {
                int d = -1;
                for (int i = 0; i < own.Length; i++) if (with[i] == -1 && own[i] >= 0 && (d < 0 || own[i] > own[d])) d = i;
                if (d < 0) break;
                with[d] = d;
                over--;
                // children keep the seats in the leader's car as long as somebody older can go
                for (int room = own[d] > 0 ? own[d] : cab - 1; room > 0 && over > 0; room--, over--)
                {
                    int r = -1;
                    for (int i = 0; i < own.Length; i++) if (with[i] == -1 && (r < 0 || (own[r] < 0 && own[i] >= 0))) r = i;
                    with[r] = d;
                }
            }
            for (int i = own.Length - 1; i >= 0 && over > 0; i--) if (with[i] == -1) { with[i] = i; over--; }
            return with;
        }

        internal static bool CstIs(int[] a, params int[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ---- the riders of a group ---------------------------------------------------------------------------------------

        // EA's test for who gets into the car by himself (GoToPointState.ShouldAddInteraction), people only
        static List<Sim> CstRiders(GoHereWithSituation sit)
        {
            List<Sim> riders = new List<Sim>();
            foreach (Sim f in sit.Followers)
                if (f != null && f != sit.Leader && !f.HasBeenDestroyed && f.SimDescription != null && f.IsHuman && !f.SimDescription.ToddlerOrBelow && !(f.Posture is RidingPosture)) riders.Add(f);
            if (sit.Owner != null && sit.Owner != sit.Leader && sit.Owner.IsHuman && !riders.Contains(sit.Owner)) riders.Add(sit.Owner);
            return riders;
        }

        static GoHereWithSituation CstLed(Sim s)
        {
            LeaderGoHereWith l = s.InteractionQueue != null ? s.InteractionQueue.RunningInteraction as LeaderGoHereWith : null;  // EA's way to the group in RequestBoat
            return l != null ? l.Situation : null;
        }

        static int CstFree(Car car) { return car.GetPassengerSlots().Length - car.Passengers.Length; }

        // ---- groupcarseats, vehrespecttrip -------------------------------------------------------------------------------

        // Another member drove it to this lot and is still here, and is not one of the group.
        static bool CstOutWith(Sim s, IOwnableVehicle v, List<Sim> group)
        {
            GameObject g = v as GameObject;
            if (g == null || s.Household == null || v.InInventory || g.LotCurrent == null || g.LotCurrent == s.LotHome) return false;
            foreach (Sim m in s.Household.Sims)
                if (m != null && m != s && !m.HasBeenDestroyed && m.LotCurrent == g.LotCurrent && m.GetReservedVehicle() == g && (group == null || !group.Contains(m))) return true;
            return false;
        }

        static bool CstClaimed(Sim s, IOwnableVehicle v, List<Sim> group)
        {
            if (CstOutWith(s, v, group)) return true;
            foreach (Sim m in s.Household.Sims) if (m != null && m != s && m.GetPreferredVehicle() == v && (group == null || !group.Contains(m))) return true;
            return false;
        }

        static void CstParked(Lot lot, bool bikes, List<IOwnableVehicle> into)
        {
            if (lot == null) return;
            foreach (ParkingSpace p in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>(lot)) into.Add(p.GetContainedOwnableCar());
            if (!bikes) return;
            foreach (BikeRack r in Sims3.Gameplay.Queries.GetObjects<BikeRack>(lot)) foreach (Bicycle b in r.GetContainedBikes()) into.Add(b as IOwnableVehicle);
        }

        // A better vehicle than EA's pick v, or null. EA's order (inventory, this lot, home) stays for a Sim alone.
        static Vehicle CstBetter(Sim s, Lot lot, Vehicle v)
        {
            IOwnableVehicle ea = v as IOwnableVehicle;
            CarOwnable made = v as CarOwnable;
            if (ea == null || v is Boat || v is CarUFO || (made != null && made.GeneratedOwnableForNpc) || s.IsPet || s.Household == null || s.Inventory == null) return null;
            if (v == s.GetReservedVehicle() || ea == s.GetPreferredVehicle() || !ea.PendingUse) return null;
            Sim.ISelectVehicleInteraction picked = s.CurrentInteraction as Sim.ISelectVehicleInteraction;
            if (picked != null && picked.SelectedVehicle != null) return null;
            GoHereWithSituation sit = CstLed(s);
            List<Sim> group = sit != null ? CstRiders(sit) : CstWith(s);
            Car eaCar = v as Car;
            int need = eaCar != null ? group.Count : 0, seats = eaCar != null ? eaCar.GetPassengerSlots().Length : 0;
            bool out_ = CstOutWith(s, ea, group);
            if (need <= seats && !out_) return null;

            bool bikes = need == 0 && s.SimRoutingComponent.AllowBikes && !s.Posture.Satisfies(CommodityKind.CarryingChild, null);
            List<IOwnableVehicle>[] tiers = { s.Inventory.FindAll<IOwnableVehicle, Vehicle>(true), new List<IOwnableVehicle>(), new List<IOwnableVehicle>() };
            CstParked(lot, bikes, tiers[1]);
            if (lot != s.LotHome) CstParked(s.LotHome, bikes, tiers[2]);
            bool eaHome = !ea.InInventory && lot != s.LotHome && v.LotCurrent == s.LotHome;
            IOwnableVehicle best = null;
            int bestRank = CstRank(seats, need, out_ || CstClaimed(s, ea, group)), eaRank = bestRank;
            for (int t = 0; t < 3; t++)
            {
                if (t == 2 && need > 0 && !eaHome) break;  // a car at home does not leave the driveway for more seats
                foreach (IOwnableVehicle x in tiers[t])
                {
                    if (x == null || x == ea || x is CarUFO || !(x is Car || (bikes && x is Bicycle)) || !s.CanUseVehicleRightNow(x, true, false)) continue;
                    Car c = x as Car;
                    int rank = CstRank(c != null ? c.GetPassengerSlots().Length : 0, need, CstClaimed(s, x, group));
                    if (rank > bestRank || (best != null && rank == bestRank && x.Value > best.Value)) { best = x; bestRank = rank; }
                }
                if (need == 0 && best != null) break;
            }
            if (best == null) return null;
            bool moreSeats = bestRank / 2 > eaRank / 2;
            if (!moreSeats && !out_) return null;  // only another member's preferred car: vehrespectowner's case
            int slot = moreSeats ? kCstSeats : kCstTrip;
            if (!CstTry(moreSeats ? "groupcarseats" : "vehrespecttrip", slot)) return null;
            ea.PendingUse = false;
            best.PendingUse = true;
            CstDone(!ea.PendingUse && best.PendingUse, slot);
            return (Vehicle)best;
        }

        static bool CstWatch(Sim s) { return AppDomain.CurrentDomain.GetData("ts3fixes.carseats.trace") != null && IsPlayerSim(s); }

        public class CstPickHook
        {
            public Vehicle GetHook(Lot lot, bool allowUFO)
            {
                Vehicle v = GetOrig(lot, allowUFO);
                Vehicle w = null;
                try { if (v != null) w = CstBetter((Sim)(object)this, lot, v); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCstSeats + 2]++; }
                if (v != null && CstWatch((Sim)(object)this)) CstSay(CstName((Sim)(object)this) + ": EA picks " + v.GetType().Name + (w != null ? ", taken " + w.GetType().Name : ""));
                return w ?? v;
            }
            public Vehicle GetOrig(Lot lot, bool allowUFO) { return null; }
        }

        // ---- groupcarsecond ----------------------------------------------------------------------------------------------

        // One group at one car. The list is not saved (a waiting task keeps its own plan): after a load it is made again from who sits in the car by then.
        [Persistable]
        public sealed class CstPlan
        {
            public Car Car;
            public GoHereWithSituation Sit;
            public Dictionary<Sim, Sim> With = new Dictionary<Sim, Sim>();  // rider without a seat -> the rider who brings the car (himself = alone or driver)
            public List<Sim> Seated = new List<Sim>(), Aboard = new List<Sim>();
            public List<Sim> Had = new List<Sim>();                         // had his order to get in; EA gives everybody a second one
            public List<Sim> Holds = new List<Sim>(), Gone = new List<Sim>();  // drivers whose car waits for its riders, or has left
            public List<Sim> Away = new List<Sim>();                        // on the way by another car than the leader's
            public bool Told;
        }
        static readonly List<CstPlan> sCstPlans = new List<CstPlan>();
        const float kCstIdle = 10f;  // sim-minutes without a sign of the second car before a rider goes on his own (our own limit; EA's pause before a route is under 1)

        // One line per decision into ts3native.log, only while a test asks for it (AppDomain data "ts3fixes.carseats.trace", set by grouptrip_force).
        static void CstSay(string s) { if (AppDomain.CurrentDomain.GetData("ts3fixes.carseats.trace") != null) DiagLine("carseats: " + s); }
        static string CstName(Sim s) { return s != null ? s.FullName : "nobody"; }

        const int kCstCab = 3;  // passenger seats of every taxi and limousine of EA

        // those who ride with this Sim in the second car
        static List<Sim> CstWith(Sim driver)
        {
            List<Sim> r = new List<Sim>();
            foreach (CstPlan p in sCstPlans)
                if (p.Sit.IsRunning) foreach (KeyValuePair<Sim, Sim> k in p.With) if (k.Value == driver && k.Key != driver) r.Add(k.Key);
            return r;
        }

        // passenger seats of the car this rider can bring; 0 = he can call a taxi, -1 = neither
        static int CstOwn(Sim s, Car leaders)
        {
            if (!s.CanDriveOrCallTaxi()) return -1;
            Vehicle v = s.GetOwnedAndUsableVehicle(s.LotCurrent, false, false, false, false);
            if (v == null) return 0;
            Car c = v as Car;
            int n = c != null && c != leaders ? c.GetPassengerSlots().Length : 0;
            if (v.DestroyOnRelease) v.Destroy();  // made for the question (a career limousine), as in ShouldCarBeUsed
            return n;
        }

        static CstPlan CstPlanFor(Sim a, Car car)
        {
            GoHereWithSituation sit = a.GetSituationOfType<GoHereWithSituation>();
            if (sit == null || !sit.IsRunning || sit.Leader == null || sit.Leader.Posture == null || sit.Leader.Posture.Container != car || TravelUtil.PlayerMadeTravelRequest) return null;
            sCstPlans.RemoveAll(delegate(CstPlan q) { return !q.Sit.IsRunning || q.Car == null || q.Car.HasBeenDestroyed; });
            foreach (CstPlan q in sCstPlans) if (q.Car == car && q.Sit == sit) return q;
            CstPlan p = new CstPlan();
            p.Car = car; p.Sit = sit;
            List<Sim> riders = CstRiders(sit);
            bool player = IsPlayerSim(sit.Leader);
            foreach (Sim r in riders) player |= IsPlayerSim(r);
            riders.RemoveAll(delegate(Sim r) { return r.Posture != null && r.Posture.Container == car; });
            int free = CstFree(car);
            if (player && riders.Count > free)
            {
                int[] own = new int[riders.Count];
                for (int i = 0; i < own.Length; i++) own[i] = CstOwn(riders[i], car);
                int[] with = CstSplit(free, own, kCstCab);
                for (int i = 0; i < with.Length; i++) if (with[i] >= 0) p.With[riders[i]] = riders[with[i]];
            }
            foreach (Sim r in riders) if (player && !p.With.ContainsKey(r)) p.Seated.Add(r);
            sCstPlans.Add(p);
            string who = "";
            foreach (Sim r in riders) { Sim d; who += ", " + CstName(r) + (!p.With.TryGetValue(r, out d) ? " in the leader's car" : d == r ? " brings a car or taxi" : " with " + CstName(d)); }
            CstSay("plan for " + car.GetType().Name + " of " + CstName(sit.Leader) + ": free seats " + free + ", riders " + riders.Count + who);
            return p;
        }

        // The way to where the group goes, planned as EA plans it for a follower (GoHereWithHoldingInteraction.AddRouteDest), but by car only: the subway and the
        // hover train split the trip, and whoever rides with this Sim would be left at the station (r22-tr1).
        static Route CstWay(Sim a, GoHereWithSituation sit, bool lotOnly)
        {
            Vector3 point, dir;
            ((CstDestFn)Bind(typeof(CstDestFn), sit, sCstDest))(sit.RouteToFollow, out point, out dir);
            if (point == Vector3.Zero || point == Vector3.Invalid) return null;
            Route way = a.CreateRoute();
            way.SetOption(Route.RouteOption.EnablePlanningAsCar, true);
            way.SetOption(Route.RouteOption.EnableSubwayPlanning, false);
            way.SetOption2(Route.RouteOption2.EnableHoverTrainPlanning, false);
            way.SetOption(Route.RouteOption.PushSimsAtDestination, true);
            way.DoRouteFail = false;
            if (lotOnly)
            {
                Lot lot = LotManager.GetLotAtPoint(point);
                if (lot == null || lot.IsWorldLot) return null;
                lot.PlanToLotEx(way);
                return way;
            }
            LotLocation at = default(LotLocation);
            ulong id = World.GetLotLocation(point, ref at);
            way.SetValidRooms(id, new int[] { at.mRoom });
            Sims3.SimIFace.RouteDestinations.RadialRangeDestination goal = new Sims3.SimIFace.RouteDestinations.RadialRangeDestination();
            goal.mCenterPoint = point;
            goal.mfMinRadius = GoHereWithSituation.MinFollowerRadius;
            goal.mfMaxRadius = GoHereWithSituation.MaxFollowerRadius + 1.5f;
            way.AddDestination(goal);
            way.Plan();
            return way;
        }

        static bool CstCan(Sim a, GoHereWithSituation sit)
        {
            if (!sit.IsRunning) return false;
            Route way = CstWay(a, sit, false);
            if (way == null || !way.PlanResult.Succeeded()) way = CstWay(a, sit, true);
            return way != null && way.PlanResult.Succeeded();
        }

        // Travels there. True = he is there. EA's number of tries, then the lot itself in place of the exact spot.
        static bool CstDrive(Sim a, GoHereWithSituation sit)
        {
            for (int i = 0; i <= GoHereWithSituation.NumberOfTimesToRoute && sit.IsRunning && !a.HasBeenDestroyed && !a.HasExitReason(ExitReason.Default); i++)
            {
                Route way = CstWay(a, sit, i == GoHereWithSituation.NumberOfTimesToRoute);
                if (way != null && way.PlanResult.Succeeded() && a.DoRoute(way)) { CstSay(CstName(a) + ": has arrived"); return true; }
                CstSay(CstName(a) + ": try " + (i + 1) + " failed (plan " + (way != null ? way.PlanResult.mType.ToString() : "none") + ", exit reason " + a.ExitReason + ")");
                a.RemoveExitReason(ExitReason.RouteFailed);
                Simulator.Sleep(10u);
            }
            return false;
        }

        // He counts as seated for the leader, who may drive off; his order itself lasts until he is there. EA then gives him the group's next meeting point.
        static int CstTravel(GetInCarPassenger order, Sim a, CstPlan p)
        {
            if (!p.Away.Contains(a)) p.Away.Add(a);
            order.CallCallbackOnCompletion(a);
            try
            {
                bool there = CstDrive(a, p.Sit);
                // not there and nobody cancelled him: he stays in the group, and EA plans again for him when the leader has arrived
                return there || !a.HasExitReason(ExitReason.Default) ? 1 : 2;
            }
            finally { p.Away.Remove(a); }
        }

        static bool CstStill(CstPlan p, Sim a) { return CstStill(p.Sit, a); }
        static bool CstStill(GoHereWithSituation sit, Sim a) { return sit.IsRunning && a != null && !a.HasBeenDestroyed && (sit.Followers.Contains(a) || sit.Owner == a); }

        // 0 = EA's way into the leader's car, 1 = handled (he sits in the second car or goes on his own), 2 = given up (cancelled)
        static int CstRide(GetInCarPassenger order, Sim a, Car car, CstPlan p)
        {
            Sim d;
            if (!p.With.TryGetValue(a, out d))
            {
                // a pet waits until the people have their seats; a pet without a seat rides as EA has it
                if (!a.IsPet || p.Seated.Count == 0 || CstFree(car) >= p.Sit.Followers.Count) return 0;
                float t = SimClock.ElapsedTime(TimeUnit.Minutes);
                while (p.Sit.IsRunning && !a.HasExitReason(ExitReason.Default) && SimClock.ElapsedTime(TimeUnit.Minutes) - t < GoHereWithSituation.MintuesToStart)
                {
                    bool all = true;
                    foreach (Sim s in p.Seated) if (CstStill(p, s) && (s.Posture == null || s.Posture.Container != car)) { all = false; break; }
                    if (all) break;
                    Simulator.Sleep(10u);
                }
                return 0;
            }
            if (!p.Told)
            {
                p.Told = true;
                if (!CstTry("groupcarsecond", kCstSecond)) { CstSay("switch off: EA's way"); p.With.Clear(); return 0; }
            }
            if (d == a)
            {
                bool can = CstCan(a, p.Sit);
                CstDone(can, kCstSecond);
                CstSay(CstName(a) + (can ? ": goes by a car of his own" : ": no way of his own, EA's way, into the leader's car"));
                if (!can) { p.With.Remove(a); return 0; }
                return CstTravel(order, a, p);
            }
            float start = SimClock.ElapsedTime(TimeUnit.Minutes), sign = start;
            // only while the second car stands and waits: a car that has left is not run after
            while (CstStill(p, a) && CstStill(p, d) && p.With.ContainsKey(d) && !p.Gone.Contains(d) && SimClock.ElapsedTime(TimeUnit.Minutes) - sign < kCstIdle && !a.HasExitReason(ExitReason.Default)
                && SimClock.ElapsedTime(TimeUnit.Minutes) - start < GoHereWithSituation.MintuesToStart)
            {
                Car second = p.Holds.Contains(d) && d.Posture is SittingInVehicle ? d.Posture.Container as Car : null;
                if (second != null && second != car)
                {
                    if (CstFree(second) <= 0 || !second.RouteToAndGetIn(a, false)) break;
                    p.Aboard.Add(a);
                    if (!p.Away.Contains(a)) p.Away.Add(a);
                    SittingInVehicle seat = a.Posture as SittingInVehicle;
                    CstSay(CstName(a) + ": sits in the " + second.GetType().Name + " of " + CstName(d) + ", seat " + (seat == null ? "lost" : seat.SeatSlot == Slot.None ? "NONE" : "yes"));
                    order.CallCallbackOnCompletion(a);
                    while (!a.HasBeenDestroyed && !second.HasBeenDestroyed && a.Posture != null && a.Posture.Container == second && !a.HasExitReason(ExitReason.Default)) Simulator.Sleep(10u);
                    p.Away.Remove(a);
                    if (a.HasBeenDestroyed) return 2;
                    if (a.Posture is SittingInVehicle && a.Posture.Container == second)
                    {
                        CstSay(CstName(a) + ": leaves the second car on the way (" + (second.HasBeenDestroyed ? "it is gone" : "exit reason " + a.ExitReason) + ")");
                        if (!second.HasBeenDestroyed) { second.GetOut(a, false); return 2; }
                        CstOnFoot(a, d);
                    }
                    if (a.HasExitReason(ExitReason.Default)) return 2;
                    return CstTravel(order, a, p);  // from the curb to the door, or on by himself from wherever the car has set him down
                }
                if (d.IsRouting) sign = SimClock.ElapsedTime(TimeUnit.Minutes);
                Simulator.Sleep(10u);
            }
            p.With.Remove(a);  // the second car does not wait for him any more
            if (a.HasExitReason(ExitReason.Default) || !CstStill(p, a)) { CstSay(CstName(a) + ": gives up, exit reason " + a.ExitReason); return 2; }
            bool alone = CstCan(a, p.Sit);
            CstSay(CstName(a) + ": the second car did not come, has left or is full, " + (alone ? "goes by a car of his own" : "EA's way, into the leader's car"));
            return alone ? CstTravel(order, a, p) : 0;
        }

        // His car does not exist any more: on his feet again beside the driver, else at a free spot near by.
        static void CstOnFoot(Sim a, Sim d)
        {
            Vector3 pos = d != null && !d.HasBeenDestroyed && d.InWorld ? d.Position : a.Position, fwd;
            a.UnParent();
            a.RoutingComponent.RoutingParent = null;
            a.PopPosture();
            if (Sims3.Gameplay.GlobalFunctions.FindGoodLocation(a, new World.FindGoodLocationParams(pos), out pos, out fwd)) a.SetPosition(pos);
            a.AddToWorld();
            a.FadeIn(false);
        }

        // As CstRide; 3 = EA's second order. The plan is [Persistable]: riders wait with it, and a save writes it.
        static int CstRideFirst(GetInCarPassenger i)
        {
            CstPlan p = i.Actor != null && i.Target != null ? CstPlanFor(i.Actor, i.Target) : null;
            if (p == null) return 0;
            if (p.Had.Contains(i.Actor) && p.With.ContainsKey(i.Actor) && p.Told) return 3;  // he travels or has travelled already
            if (!p.Had.Contains(i.Actor)) p.Had.Add(i.Actor);
            return CstRide(i, i.Actor, i.Target, p);
        }

        public class CstRideHook
        {
            public bool RideHook()
            {
                int way = 0;
                try
                {
                    way = CstRideFirst((GetInCarPassenger)(object)this);
                    if (way == 3) return true;
                }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    // the trip goes on in EA's way, into the leader's car, unless he already sits in another one
                    PatchCounters()[kCstSecond + 2]++;
                    CstSay("error " + e.GetType().Name + ": EA's way");
                    Sim a = ((InteractionInstance)(object)this).InstanceActor;
                    if (a != null && a.Posture is SittingInVehicle) way = 1;
                }
                return way == 0 ? RideOrig() : way == 1;
            }
            public bool RideOrig() { return false; }
        }

        // The next plan in which this Sim brings a car that has not left. Only its game parts: the hook below waits with them, and a save
        // writes those (its riders wait with the same lists, so the group stays together after a load).
        static bool CstBrings(Sim d, out GoHereWithSituation sit, out Dictionary<Sim, Sim> with, out List<Sim> aboard, out List<Sim> holds, out List<Sim> gone)
        {
            foreach (CstPlan p in sCstPlans)
            {
                Sim w;
                if (!p.With.TryGetValue(d, out w) || w != d || p.Gone.Contains(d)) continue;
                sit = p.Sit; with = p.With; aboard = p.Aboard; holds = p.Holds; gone = p.Gone;
                return true;
            }
            sit = null; with = null; aboard = null; holds = null; gone = null;
            return false;
        }

        // Is one of his riders still to get in?
        static bool CstRiderOut(Sim d, GoHereWithSituation sit, Dictionary<Sim, Sim> with, List<Sim> aboard)
        {
            foreach (KeyValuePair<Sim, Sim> k in with) if (k.Value == d && k.Key != d && CstStill(sit, k.Key) && !aboard.Contains(k.Key)) return true;
            return false;
        }

        public class CstLeaveHook
        {
            // the second car waits for those who ride in it, as the leader's car does in EA's PreCarRouteCallback
            public void LeaveHook()
            {
                LeaveOrig();
                try
                {
                    if (sCstPlans.Count == 0) return;
                    Sim d = ((SimRoutingComponent)(object)this).OwnerSim;
                    GoHereWithSituation sit;
                    Dictionary<Sim, Sim> with;
                    List<Sim> aboard, holds, gone;
                    while (CstBrings(d, out sit, out with, out aboard, out holds, out gone))  // ends: each round puts him into Gone
                    {
                        float start = SimClock.ElapsedTime(TimeUnit.Minutes);
                        holds.Add(d);
                        while (CstStill(sit, d) && !d.HasExitReason(ExitReason.Default) && SimClock.ElapsedTime(TimeUnit.Minutes) - start < GoHereWithSituation.MintuesToStart)
                        {
                            if (!CstRiderOut(d, sit, with, aboard)) break;
                            Simulator.Sleep(10u);
                        }
                        gone.Add(d);
                        holds.Remove(d);
                        CstSay(CstName(d) + ": drives off with the second car");
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCstSecond + 2]++; }
            }
            public void LeaveOrig() { }
        }

        // Has this Sim his order to get in, or had it?
        static bool CstAsked(Sim sim, object child)
        {
            foreach (CstPlan p in sCstPlans)
            {
                if ((object)p.Sit.Child != child || p.Sit.Leader == null || p.Sit.Leader.Posture == null || p.Sit.Leader.Posture.Container != p.Car) continue;
                if (p.Had.Contains(sim)) return true;
                foreach (InteractionInstance i in sim.InteractionQueue.InteractionList) if (i is GetInCarPassenger && i.Target == p.Car) return true;
            }
            return false;
        }

        public class CstAskHook
        {
            // EA gives every follower the order to get in twice, when he has reached the car and again when all have. The second one waits behind the first,
            // so the leader waited at home until the second car had arrived (r22-tr1). While he stands at the curb, one order is enough.
            public bool AskHook(Sim sim)
            {
                if (!AskOrig(sim)) return false;
                try
                {
                    if (!ShortcutOn("groupcarsecond")) return true;
                    return !CstAsked(sim, this);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCstSecond + 2]++; }
                return true;
            }
            public bool AskOrig(Sim sim) { return false; }
        }

        static void CstOnWay(object sit)
        {
            foreach (CstPlan p in sCstPlans)
                if ((object)p.Sit == sit) foreach (Sim a in p.Away) if (CstStill(p, a) && (a.IsRouting || a.Posture is SittingInVehicle)) { p.Sit.ResetTimeoutTimer(); break; }
        }

        public class CstClockHook
        {
            // EA ends a trip after an hour without a sign of life. A rider who is still on the way by another car is one.
            public void ClockHook()
            {
                try
                {
                    CstOnWay(this);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCstSecond + 2]++; }
                ClockOrig();
            }
            public void ClockOrig() { }
        }

        // ---- groupfollowback ---------------------------------------------------------------------------------------------

        // One who lost the trip. Not saved: the trip itself does not survive a load for him either.
        sealed class CstLost
        {
            public Sim Who, Leader;
            public GoHereWithSituation Sit;
            public Lot To;
            public int Tries;
            public ulong Since;  // EA numbers the orders in the order they are given: a later one than the trip has a higher number
            public float Next;   // sim-minutes: not told to come before then
            public InteractionInstance Order;
            public InteractionInstance Trip, Carried;  // the leader's and the owner's order for the trip itself
        }
        static readonly List<CstLost> sCstLost = new List<CstLost>();
        static AlarmHandle sCstLook = AlarmHandle.kInvalidHandle;
        static bool sCstWorld;

        // Nothing of one world may reach the next: there the old alarm's number can belong to another alarm, which RemoveAlarm would end.
        static void CstWorld()
        {
            if (sCstWorld) return;
            sCstWorld = true;
            World.OnWorldQuitEventHandler += delegate { sCstLost.Clear(); sCstPlans.Clear(); sCstLook = AlarmHandle.kInvalidHandle; };
        }
        const float kCstLookEvery = 5f;  // sim-minutes, as EA's own look at a trip (GoHereWithSituation's alarm)
        const float kCstSeeEvery = 1f;   // sim-minutes: a short order of the player must not come and go unseen

        // Pure (also used by the check). What to do for a lost rider: 0 = nothing yet, 1 = tell him to come, 2 = forget him.
        internal static int CstLostStep(bool alive, bool there, bool groupOnWay, bool leaderThere, bool cancelled, bool orderOpen, bool busy, int tries, int most)
        {
            if (!alive || there || cancelled || !(groupOnWay || leaderThere)) return 2;
            if (orderOpen || busy) return 0;
            return tries >= most ? 2 : 1;
        }

        static bool CstBusy(Sim a)
        {
            if (a.IsSleeping || a.SimInRabbitHolePosture || a.Posture is SittingInVehicle || a.Autonomy == null) return true;
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (!i.Autonomous && !i.Hidden) return true;  // something else is ordered, or a reaction runs
            return false;
        }

        // Did the player give him another order after the one for the trip? That one counts, he is left alone then. Not the player's: what belongs
        // to the trip or to our order, what somebody else does with him, and EA's own reactions. Those are not autonomous either and take the level of
        // the order they interrupt (a fright; a meteor, which he can even click away). What tells a player's order from them is the flag the pie
        // menu gives it, and it stays on what EA makes of that order.
        static bool CstNewer(CstLost l)
        {
            foreach (InteractionInstance i in l.Who.InteractionQueue.InteractionList)
            {
                if (i == null || i.Hidden || i.GroupId <= l.Since || l.Order != null && PlcSame(i.Id, i.GroupId, l.Order.Id, l.Order.GroupId)) continue;
                InteractionInstanceParameters p = i.GetInteractionParameters();
                if (p.EffectivelyAutonomous || i.Autonomous || i is SocialInteractionB || i is Sim.WaitToBeTalkedTo) continue;
                bool level = i.GetPriority().Level == InteractionPriorityLevel.UserDirected;
                FollowerMeetUpAtPoint.Definition along = i.InteractionDefinition as FollowerMeetUpAtPoint.Definition;
                if (along != null && along.ParentSituation != l.Sit && level) return true;  // he was picked for the next trip: a newer order too
                if (along != null || i.PartOfGoHereSituation) continue;
                if (p.UserDirected || level && i.CancellableByPlayer && !p.SituationSpecificInteraction && CstButton(i, l.To)) return true;
            }
            return false;
        }

        // The buttons for home, work and school (HudModel.PushGoHome, PushGoWork, PushGoSchool) and the opportunity panel give orders without the flag. They are known by
        // what they are: home, work, or the way to another place. The same order from EA (time for work) counts too: it takes him elsewhere.
        static bool CstButton(InteractionInstance i, Lot to)
        {
            InteractionDefinition d = i.InteractionDefinition;
            if (d == Sims3.Gameplay.Core.GoHome.Singleton || d == InsideShellGoHome.Singleton || d == Helm.ReturnToPort.Singleton || i is ICountsAsWorking) return true;
            if (i is ITakeSimToWorkLocation && !(i is Sim.Dismount) && i.Target != to) return true;
            // A click in the opportunity or the relationship panel; some of these classes are not public
            string n = i.GetType().Name;
            return n == "DeliverOpportunity" || n == "AskToRepairTimePortal" || n == "CallTurnInOpportunity" || n == "CallInviteOverFromRelationPanel";
        }

        // EA's own order to come to the place the group went to
        static InteractionInstance CstCome(Sim who, Lot to)
        {
            InteractionDefinition d = to == who.LotHome ? Sims3.Gameplay.Core.GoHome.Singleton : to.IsCommunityLot ? VisitCommunityLot.Singleton : VisitLot.Singleton;
            return d.CreateInstance(to, who, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static void CstLook()
        {
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            foreach (CstLost l in sCstLost.ToArray())
                try
                {
                    bool alive = l.Who != null && !l.Who.HasBeenDestroyed && l.Who.InWorld && !l.Who.IsDying() && l.Leader != null && !l.Leader.HasBeenDestroyed && l.To != null;
                    if (alive && CstNewer(l)) { CstSay(CstName(l.Who) + ": has a newer order from the player, not looked after any more"); sCstLost.Remove(l); continue; }
                    if (now < l.Next) continue;
                    l.Next = now + kCstLookEvery;
                    bool open = false;
                    if (alive && l.Order != null) foreach (InteractionInstance i in l.Who.InteractionQueue.InteractionList) open |= i == l.Order;
                    int step = CstLostStep(alive, alive && l.Who.LotCurrent == l.To, l.Sit.IsRunning, alive && l.Leader.LotCurrent == l.To, PlcByPlayer(l.Order) || PlcByPlayer(l.Trip) || PlcByPlayer(l.Carried), open, alive && CstBusy(l.Who), l.Tries, GoHereWithSituation.NumberOfTimesToRoute);
                    if (step == 0) continue;
                    if (step == 2) { CstSay(CstName(l.Who) + ": not looked after any more" + (alive && l.Who.LotCurrent == l.To ? ", he is there" : "")); sCstLost.Remove(l); continue; }
                    l.Tries++;
                    if (!CstTry("groupfollowback", kCstBack)) { sCstLost.Remove(l); continue; }
                    l.Order = CstCome(l.Who, l.To);
                    bool taken = l.Who.InteractionQueue.Add(l.Order);
                    CstSay(CstName(l.Who) + ": told to come after the group, try " + l.Tries + (taken ? "" : ", EA refuses"));
                    if (l.Tries == 1 || taken) CstDone(taken, kCstBack);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCstBack + 2]++; sCstLost.Remove(l); }
            if (sCstLost.Count == 0 && sCstLook != AlarmHandle.kInvalidHandle) { AlarmManager.Global.RemoveAlarm(sCstLook); sCstLook = AlarmHandle.kInvalidHandle; }
        }

        // Apart from the hook, which must hold nothing of ours while EA's method waits: a save cannot write it.
        static void CstLostNote(Sim s, GoHereWithSituation sit, Lot to)
        {
            sCstLost.RemoveAll(delegate(CstLost o) { return o.Who == s; });
            CstLost l = new CstLost();
            l.Who = s; l.Leader = sit.Leader; l.Sit = sit; l.To = to;
            l.Trip = sit.LeaderInteraction; l.Carried = sit.OwnerInteraction;
            l.Next = SimClock.ElapsedTime(TimeUnit.Minutes) + kCstLookEvery;
            FollowerMeetUpAtPoint along;
            InteractionInstance first = l.Trip ?? l.Carried;
            if (first == null && sit.FollowerInteractions.TryGetValue(s, out along)) first = along;
            if (first != null) l.Since = first.GroupId;
            else foreach (InteractionInstance i in s.InteractionQueue.InteractionList) l.Since = Math.Max(l.Since, i.GroupId);
            sCstLost.Add(l);
        }

        public class CstLostHook
        {
            public bool LostHook(Sim s, bool bShouldTeleport)
            {
                try
                {
                    GoHereWithSituation sit = (GoHereWithSituation)(object)this;
                    // the player's people only; not when he was cancelled by the player, is carried, or the leader himself has gone
                    if (s != null && sit.IsRunning && sit.Leader != null && s != sit.Leader && sit.RouteToFollow != null && !bShouldTeleport && !TravelUtil.PlayerMadeTravelRequest && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.ChildOrAbove && s.IsSelectable)
                    {
                        Vector3 point, dir;
                        ((CstDestFn)Bind(typeof(CstDestFn), sit, sCstDest))(sit.RouteToFollow, out point, out dir);
                        Lot to = LotManager.GetLotAtPoint(point);
                        InteractionInstance now = s.CurrentInteraction;
                        // his order to go along is still known here. Not by the exit reason: EA's own CancelAllInteractions leaves UserCanceled too (PlayerClick.cs)
                        FollowerMeetUpAtPoint along;
                        bool player = sit.FollowerInteractions.TryGetValue(s, out along) && PlcByPlayer(along) || PlcByPlayer(now)
                            || PlcByPlayer(sit.LeaderInteraction) || PlcByPlayer(sit.OwnerInteraction);  // the whole trip clicked away: EA then drops the riders one by one while it still runs, also when the leader has arrived
                        CstSay(CstName(s) + ": out of the group, exit reason " + s.ExitReason + ", by the player " + player + ", doing " + (now != null ? now.GetType().Name : "nothing") + ", queue " + s.InteractionQueue.Count);
                        if (to != null && !to.IsWorldLot && !player && s.LotCurrent != to)
                        {
                            CstLostNote(s, sit, to);
                            AlarmManager.Global.RemoveAlarm(sCstLook);
                            sCstLook = AlarmManager.Global.AddAlarmRepeating(kCstSeeEvery, TimeUnit.Minutes, CstLook, kCstSeeEvery, TimeUnit.Minutes, "Lost rider", AlarmType.NeverPersisted, null);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCstBack + 2]++; }
                return LostOrig(s, bShouldTeleport);
            }
            public bool LostOrig(Sim s, bool bShouldTeleport) { return false; }
        }
    }
}

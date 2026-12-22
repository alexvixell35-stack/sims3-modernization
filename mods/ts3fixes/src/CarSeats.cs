using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Seats for a group that drives together (docs/9300). Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   groupcarseats   [80000-80002] the leader of a group takes the household car that seats the most of them
    //   groupcarsecond  [80003-80005] riders without a seat take a second household car, or a taxi together, in place of riding unseen
    //   vehrespecttrip  [80006-80008] a car another member drove to this lot is taken only when no other car will do
    //
    // Never touched: the car the player picked, the vehicle a Sim is out with, his own preferred vehicle.
    // The hook is on Sim.GetVehicle, above GetOwnedAndUsableVehicle, so it also works on top of a mod that replaces that one.
    public static partial class Fixes
    {
        const int kCstSeats = 80000, kCstSecond = 80003, kCstTrip = 80006;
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
        delegate void CstMeetFn(Vector3 point, Vector3 cone, bool useRadius, bool snapToSidewalk, float order, bool useHoverTrain, ObjectGuid station, GoHereWithSituation.RouteCompleteDelegate callback);

        static readonly MethodInfo sCstDest = typeof(GoHereWithSituation).GetMethod("GetRouteDestination", kCstAll), sCstMeet = typeof(GoHereWithHoldingInteraction).GetMethod("SetMeetingPoint", kCstAll);
        static readonly Type sCstState = typeof(GoHereWithSituation).GetNestedType("GoToPointState", kCstAll);
        static readonly MethodInfo sCstDone = sCstState != null ? sCstState.GetMethod("RouteCompleteCallback", kCstAll) : null;

        static void ApplyCarSeats()
        {
            if (ShortcutOn("groupcarseats") || ShortcutOn("vehrespecttrip"))
                Patch(typeof(Sim), "GetVehicle", new Type[] { typeof(Lot), typeof(bool) }, typeof(CstPickHook), "GetHook", "GetOrig");  // for groupcarseats
            if (ShortcutOn("groupcarsecond") && CstHave("groupcarsecond", sCstDest, "GoHereWithSituation.GetRouteDestination") && CstHave("groupcarsecond", sCstMeet, "GoHereWithHoldingInteraction.SetMeetingPoint")
                && CstHave("groupcarsecond", sCstDone, "GoToPointState.RouteCompleteCallback"))
            {
                Patch(typeof(GetInCarPassenger), "Run", Type.EmptyTypes, typeof(CstRideHook), "RideHook", "RideOrig");
                Patch(typeof(SimRoutingComponent), "TriggerOnPreCarFollowRouteEvent", Type.EmptyTypes, typeof(CstLeaveHook), "LeaveHook", "LeaveOrig");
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

        // The rider goes to where the group goes, on his own: EA's own order for a group whose leader has no car (PreCarRouteCallback).
        static bool CstSend(Sim a, GoHereWithSituation sit)
        {
            FollowerMeetUpAtPoint f;
            Situation state = sit.Child;
            if (!sit.IsRunning || state == null || !sCstState.IsAssignableFrom(state.GetType()) || !sit.FollowerInteractions.TryGetValue(a, out f) || f == null) return false;
            Vector3 point, dir;
            ((CstDestFn)Bind(typeof(CstDestFn), sit, sCstDest))(sit.RouteToFollow, out point, out dir);
            if (point == Vector3.Zero || point == Vector3.Invalid) return false;
            // Can he get there from here by himself? Without a way EA drops a rider from the group; then the leader's car is better, seat or no seat.
            Route way = a.CreateRoute();
            way.SetOption(Route.RouteOption.EnablePlanningAsCar, true);
            way.DoRouteFail = false;
            way.PlanToPointRadialRange(point, GoHereWithSituation.MinFollowerRadius, GoHereWithSituation.MaxFollowerRadius * 2f);
            if (!way.PlanResult.Succeeded()) { CstSay(CstName(a) + ": no way of his own to the goal"); return false; }
            GoHereWithSituation.RouteCompleteDelegate done = (GoHereWithSituation.RouteCompleteDelegate)Bind(typeof(GoHereWithSituation.RouteCompleteDelegate), state, sCstDone);
            ((CstMeetFn)Bind(typeof(CstMeetFn), f, sCstMeet))(point, dir, true, false, 1f, false, ObjectGuid.InvalidObjectGuid, done);
            return true;
        }

        static bool CstStill(CstPlan p, Sim a) { return p.Sit.IsRunning && a != null && !a.HasBeenDestroyed && (p.Sit.Followers.Contains(a) || p.Sit.Owner == a); }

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
                bool sent = CstSend(a, p.Sit);
                CstDone(sent, kCstSecond);
                if (!sent) p.With.Remove(a);
                CstSay(CstName(a) + (sent ? ": sent on by a car of his own" : ": EA's way, into the leader's car"));
                return sent ? 1 : 0;
            }
            float start = SimClock.ElapsedTime(TimeUnit.Minutes), sign = start;
            while (CstStill(p, a) && CstStill(p, d) && p.With.ContainsKey(d) && SimClock.ElapsedTime(TimeUnit.Minutes) - sign < kCstIdle && !a.HasExitReason(ExitReason.Default) && SimClock.ElapsedTime(TimeUnit.Minutes) - start < GoHereWithSituation.MintuesToStart)
            {
                Car second = d.Posture is SittingInVehicle ? d.Posture.Container as Car : null;
                if (second != null && second != car)
                {
                    if (CstFree(second) <= 0 || !second.RouteToAndGetIn(a, false)) break;
                    p.Aboard.Add(a);
                    CstSay(CstName(a) + ": sits in the " + second.GetType().Name + " of " + CstName(d));
                    // He counts as seated for the leader, who may drive off. The order itself lasts as long as the ride: the group gives out its next
                    // meeting point when the leader has arrived, and a rider who took it up in a moving car would get out in the road.
                    order.CallCallbackOnCompletion(a);
                    while (!a.HasBeenDestroyed && a.Posture != null && a.Posture.Container == second && !a.HasExitReason(ExitReason.Default)) Simulator.Sleep(10u);
                    if (a.Posture == null || a.Posture.Container != second) return 1;
                    second.GetOut(a, false);  // cancelled on the way: as EA does in the leader's car
                    return 2;
                }
                if (d.IsRouting) sign = SimClock.ElapsedTime(TimeUnit.Minutes);
                Simulator.Sleep(10u);
            }
            p.With.Remove(a);  // the second car does not wait for him any more
            if (a.HasExitReason(ExitReason.Default) || !CstStill(p, a)) return 2;
            bool alone = CstSend(a, p.Sit);
            CstSay(CstName(a) + ": the second car did not come or is full, " + (alone ? "goes on his own" : "EA's way, into the leader's car"));
            return alone ? 1 : 0;
        }

        public class CstRideHook
        {
            public bool RideHook()
            {
                int way = 0;
                try
                {
                    GetInCarPassenger i = (GetInCarPassenger)(object)this;
                    CstPlan p = i.Actor != null && i.Target != null ? CstPlanFor(i.Actor, i.Target) : null;
                    if (p != null) way = CstRide(i, i.Actor, i.Target, p);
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
                    foreach (CstPlan p in sCstPlans.ToArray())
                    {
                        Sim w;
                        if (!p.With.TryGetValue(d, out w) || w != d) continue;
                        float start = SimClock.ElapsedTime(TimeUnit.Minutes);
                        while (CstStill(p, d) && !d.HasExitReason(ExitReason.Default) && SimClock.ElapsedTime(TimeUnit.Minutes) - start < GoHereWithSituation.MintuesToStart)
                        {
                            bool wait = false;
                            foreach (KeyValuePair<Sim, Sim> k in p.With) if (k.Value == d && k.Key != d && CstStill(p, k.Key) && !p.Aboard.Contains(k.Key)) { wait = true; break; }
                            if (!wait) break;
                            Simulator.Sleep(10u);
                        }
                        CstSay(CstName(d) + ": drives off with the second car");
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCstSecond + 2]++; }
            }
            public void LeaveOrig() { }
        }
    }
}

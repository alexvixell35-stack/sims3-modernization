// docs/12392 package VH, game side: reads the vehicle and its Sims into OtherSimsVehicleCore and carries out its steps.
// No sleep and no wait here: the bounded wait for a route end is the core's kWait, asked again in a later pass.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        // memory only, no mod data in saves
        static readonly Dictionary<ulong, OtherSimsVehicleCore.Record> sOsVhCars = new Dictionary<ulong, OtherSimsVehicleCore.Record>();
        static readonly Dictionary<ulong, OtherSimsVehicleCore.Record> sOsVhDrivers = new Dictionary<ulong, OtherSimsVehicleCore.Record>();

        static readonly Dictionary<OtherSimsVehicleCore.Record, double> sOsVhAsked = new Dictionary<OtherSimsVehicleCore.Record, double>();

        sealed class OsVhView
        {
            public int Kind;
            public bool Routing, OneByOne = true, Boarding;
            public Sim Driver;
            public List<Sim> Sims = new List<Sim>();   // same index as Occ; a null Sim is the owner who could not be named
            public List<OtherSimsVehicleCore.Occupant> Occ = new List<OtherSimsVehicleCore.Occupant>();
        }

        static double OsVhNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        static Vehicle OsVhOf(Sim s) { return (s.Parent as Vehicle) ?? (s.Posture == null ? null : s.Posture.Container as Vehicle); }

        // both household tests; a test that throws counts as household
        static bool OsVhOurs(Sim s)
        {
            string why;
            return CqHousehold(s, out why) || IsPlayerSim(s);
        }

        static int OsVhKind(Vehicle v)
        {
            if (v is CarPolice) return OtherSimsVehicleCore.kPolice;
            if (v is CarOwnable) return OtherSimsVehicleCore.kOwnCar;
            if (v is Car) return OtherSimsVehicleCore.kCar;
            if (v is Motorcycle) return OtherSimsVehicleCore.kMotorcycle;
            if (v is Bicycle) return OtherSimsVehicleCore.kBike;
            if (v is MagicBroom) return OtherSimsVehicleCore.kBroom;
            if (v is HoverTrain) return OtherSimsVehicleCore.kHoverTrain;
            return v is Boat ? OtherSimsVehicleCore.kBoat : OtherSimsVehicleCore.kOther;
        }

        static void OsVhAdd(OsVhView w, Sim s, int role, bool ours, bool seen)
        {
            OtherSimsVehicleCore.Occupant o = new OtherSimsVehicleCore.Occupant();
            o.Role = role;
            o.Scope = ours ? OtherSimsVehicleCore.kHouseholdSim : OtherSimsVehicleCore.kOtherSim;
            o.Seen = seen;
            w.Sims.Add(s); w.Occ.Add(o);
        }

        // read-only. null = not read, which holds the lot. officer and others are the police package's: others are teens and caller
        // shortcut: scans every Sim per vehicle asked; keep one scan per round if step times show it
        static OsVhView OsVhLook(Vehicle v, Sim officer, Sim[] others)
        {
            try
            {
                if (v == null || v.HasBeenDestroyed) return null;
                OsVhView w = new OsVhView();
                w.Kind = officer != null ? OtherSimsVehicleCore.kPolice : OsVhKind(v);
                // ShouldRelease of these has not been read: they may release themselves at the first get-out
                w.OneByOne = !((v is CarNpcWithNoDriver && !(v is CarService)) || v is FireEngine || v is FoodTruckBase);
                w.Driver = v.Driver;
                w.Routing = v.RoutingComponent != null && v.RoutingComponent.IsRouting;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s.HasBeenDestroyed) continue;
                    bool sits = OsVhOf(s) == v;
                    bool boards = !sits && s.SimRoutingComponent != null && s.SimRoutingComponent.RoutingParent == v;
                    bool named = s == officer || (others != null && Array.IndexOf(others, s) >= 0);
                    if (!sits && !boards && !named) continue;
                    if (boards) w.Boarding = true;
                    if (s.RoutingComponent != null && s.RoutingComponent.IsRouting) w.Routing = true;
                    int role = !sits ? OtherSimsVehicleCore.kNotInCar
                        : s == officer ? OtherSimsVehicleCore.kOfficer   // before the pool driver test: the officer gets out
                        : s == w.Driver ? (CarNpcManager.Singleton.NpcDriversManager.IsNpcDriver(s) ? OtherSimsVehicleCore.kPoolDriver : OtherSimsVehicleCore.kDriver)
                        : s.SimDescription.Teen ? OtherSimsVehicleCore.kTeen : OtherSimsVehicleCore.kPassenger;
                    OsVhAdd(w, s, role, OsVhOurs(s), !TownieUnseen(s, null));
                }
                // an owned vehicle: unknown owner or the active household's is the household's, as BoatPlace reads it
                if (v is IOwnableVehicle)
                {
                    Lot home = v.GetOwnerLot();
                    Household owner = home != null ? home.Household : null;
                    if (owner == null || owner == Household.ActiveHousehold) OsVhAdd(w, null, OtherSimsVehicleCore.kNotInCar, true, false);
                }
                return w;
            }
            catch (Exception) { return null; }
        }

        // the record of this vehicle, else the driver's from the same trip in another vehicle
        static OtherSimsVehicleCore.Record OsVhRecord(Vehicle v, Sim driver)
        {
            ulong car = v.ObjectId.Value, who = driver != null && driver.SimDescription != null ? driver.SimDescription.SimDescriptionId : 0;
            OtherSimsVehicleCore.Record rec, old;
            if (!sOsVhCars.TryGetValue(car, out rec)) sOsVhCars[car] = rec = who != 0 && sOsVhDrivers.TryGetValue(who, out old) ? old : new OtherSimsVehicleCore.Record();
            // nobody asked for a whole ride: a later trip, with its own grace and kill. While it is asked the kill is remembered
            double asked, now = OsVhNow();
            if (sOsVhAsked.TryGetValue(rec, out asked) && now - asked > Instantiator.kCloudedOtherSimsRideMin) sOsVhCars[car] = rec = new OtherSimsVehicleCore.Record();
            sOsVhAsked[rec] = now;
            if (who != 0) sOsVhDrivers[who] = rec;
            return rec;
        }

        static int OsVhPlan(Vehicle v, OsVhView w, bool policeRule, out OtherSimsVehicleCore.Record rec, out string why)
        {
            rec = null;
            if (w == null) { why = "vehicle not read"; return OtherSimsVehicleCore.kHold; }
            rec = OsVhRecord(v, w.Driver);
            int step = OtherSimsVehicleCore.Plan(w.Kind, w.Occ.ToArray(), w.Routing, w.OneByOne, policeRule, rec, OsVhNow(),
                Instantiator.kCloudedOtherSimsVehicleGraceMin, Instantiator.kCloudedOtherSimsVehicleKillLimitMin, Instantiator.kCloudedOtherSimsVehicleKillLimitMin, out why);
            if (w.Boarding && step != OtherSimsVehicleCore.kWait) { why = why ?? "getting in"; return OtherSimsVehicleCore.kHold; }
            return step;
        }

        // the answer for a Sim sitting in v; only kKill and kGetOut ask for a push
        static OsAnswer OsVhAsk(Vehicle v, Sim asked)
        {
            OtherSimsVehicleCore.Record rec; string why;
            OsVhView w = OsVhLook(v, null, null);
            int step = OsVhPlan(v, w, false, out rec, out why);
            string seat = w != null && w.Driver == asked ? "driver, " : "passenger, ";
            OsAnswer a = OsHold(OtherSimsCore.kVehicle, seat + (why ?? "in vehicle"));
            if (step == OtherSimsVehicleCore.kKill || step == OtherSimsVehicleCore.kGetOut)
            {
                a.Act = OtherSimsCore.kPush;
                a.Why = seat + (step == OtherSimsVehicleCore.kKill ? "kill route" : "get out");
            }
            return a;
        }

        // one push per vehicle and pass, asked again with fresh reads
        static void OsVhPush(Vehicle v, Lot lot)
        {
            if (!Instantiator.kCloudedOtherSims || OtherSimsCore.HeldBack(OtherSimsCore.kVehicle, Instantiator.kCloudedOtherSimsHold)) return;
            OsVhView w = OsVhLook(v, null, null);
            OtherSimsVehicleCore.Record rec; string why;
            int step = OsVhPlan(v, w, false, out rec, out why);
            if (step == OtherSimsVehicleCore.kKill) OsVhKill(v, lot, w, rec);
            else if (step == OtherSimsVehicleCore.kGetOut) OsVhGetOut(v, lot, w, rec);
            else if (rec != null && OtherSimsVehicleCore.Line(rec, step, why)) OsVhSay(lot, w, "hold", why);
        }

        static void OsVhSay(Lot lot, OsVhView w, string act, string why)
        {
            foreach (Sim s in w.Sims)
                if (s != null && !s.HasBeenDestroyed) { OsLog(s, lot, OtherSimsCore.kVehicle, act, why, true); return; }
        }

        // every Sim of the view and the owner row, asked again right before an act
        static bool OsVhStillOthers(OsVhView w)
        {
            for (int i = 0; i < w.Sims.Count; i++)
                if (w.Sims[i] == null ? w.Occ[i].Scope != OtherSimsVehicleCore.kOtherSim : OsVhOurs(w.Sims[i])) return false;
            return true;
        }

        static void OsVhKill(Vehicle v, Lot lot, OsVhView w, OtherSimsVehicleCore.Record rec)
        {
            try
            {
                // noted before the calls: a kill that throws half way is never repeated
                OtherSimsVehicleCore.Killed(rec, OsVhNow());
                if (v.RoutingComponent != null && v.RoutingComponent.IsRouting && OsVhStillOthers(w)) v.RoutingComponent.KillRoute(false);
                foreach (Sim s in w.Sims)
                    if (s != null && !s.HasBeenDestroyed && s.RoutingComponent != null && s.RoutingComponent.IsRouting && OsVhStillOthers(w)) s.RoutingComponent.KillRoute(false);
                OsVhSay(lot, w, "push", "kill route");
            }
            catch (Exception x) { OsVhSay(lot, w, "failed", "kill threw " + x.GetType().Name); }
        }

        // get-outs, then Park, in one step. Returns the core's kPark, kExit, kDone or kHold
        static int OsVhGetOut(Vehicle v, Lot lot, OsVhView w, OtherSimsVehicleCore.Record rec)
        {
            bool all = true; string why = null;
            try
            {
                foreach (int i in OtherSimsVehicleCore.Order(w.Occ.ToArray()))
                {
                    Sim s = w.Sims[i];
                    if (v.HasBeenDestroyed || s.HasBeenDestroyed || !OsVhStillOthers(w)) { all = false; break; }
                    v.GetOut(s);
                    SimRoutingComponent rc = s.HasBeenDestroyed ? null : s.SimRoutingComponent;
                    bool valid = !s.HasBeenDestroyed && s.SimDescription != null;
                    if (!OtherSimsVehicleCore.Out(valid && s.Parent == null, rc == null || rc.RoutingParent == null, valid && OsVhOf(s) != v, valid)) { all = false; break; }
                }
                int step = OtherSimsVehicleCore.After(w.Kind, all, rec, OsVhNow(), out why);
                if (step == OtherSimsVehicleCore.kPark)
                {
                    // with no lot and no driver EA's Park does nothing
                    CarOwnable car = v as CarOwnable;
                    if (car != null && !car.HasBeenDestroyed && w.Driver != null && !w.Driver.HasBeenDestroyed && OsVhStillOthers(w)) car.Park(null, w.Driver);
                }
                OsVhSay(lot, w, step == OtherSimsVehicleCore.kHold ? "failed" : "left", why ?? "out of the vehicle");
                return step;
            }
            catch (Exception x)
            {
                OtherSimsVehicleCore.After(w.Kind, false, rec, OsVhNow(), out why);
                OsVhSay(lot, w, "failed", "get-out threw " + x.GetType().Name);
                return OtherSimsVehicleCore.kHold;
            }
        }

        // the police package's call (docs/handoff/clouded-vehicles-1228.md, answer 2). kExit or kDone: nobody is in the car, its
        // topic, buff, Exit() and MakeSimGoHome may run in the same step. kWait: ask again next pass. kHold: the lot stays loaded.
        // others: every teen of the situation and the caller, in the car or not. policeRule: the police rule, asked again this pass
        internal static int OsVhEmptyPolice(Vehicle car, Sim officer, Sim[] others, Lot lot, bool policeRule, out string why)
        {
            why = "vehicle not read";
            if (car == null || officer == null || others == null) return OtherSimsVehicleCore.kHold;
            // the household question first and for every Sim, also with an empty car: the core answers kDone there
            foreach (Sim s in others)
                if (OsVhOurs(s)) { why = "vehicle with the household"; return OtherSimsVehicleCore.kHold; }
            if (OsVhOurs(officer)) { why = "vehicle with the household"; return OtherSimsVehicleCore.kHold; }
            OsVhView w = OsVhLook(car, officer, others);
            OtherSimsVehicleCore.Record rec;
            int step = OsVhPlan(car, w, policeRule, out rec, out why);
            if (step == OtherSimsVehicleCore.kKill) { OsVhKill(car, lot, w, rec); why = "route ending"; return OtherSimsVehicleCore.kWait; }
            if (step == OtherSimsVehicleCore.kGetOut) return OsVhGetOut(car, lot, w, rec);
            return step;
        }
    }
}

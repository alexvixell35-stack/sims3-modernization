using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // carpoolreload_force (docs/2287): the school bus of the active household over a save and a load. Keeps no state: everything is looked up again.
    //   {op: "setup"}   selects a household with a pupil and a street, and puts the pupils at home with nothing to do
    //   {op: "look"}    ride: 0 no bus, 1 on its way, 2 waits at the lot, 3 pupils in it
    //   {op: "verdict"} an hour after the drop-off time: does every pupil go to school, or is there already?
    //   {op: "visit"}   after school: a pupil goes to a friend's home by one-shot bus, as in School.FriendsAfterSchool (dialog and dice left out)
    //   {op: "trip"}    EA's field trip for a pupil
    //   {op: "visitlook" | "triplook" | "visitverdict" | "tripverdict"}  the same questions for these two
    public static partial class Handlers
    {
        static void RegisterForceCarpoolReload() { Dispatcher.Register("carpoolreload_force", CrlForce); }

        static bool CrlPupil(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.IsHuman && (s.SimDescription.Child || s.SimDescription.Teen) && s.School != null
                && s.School.CareerLoc != null && s.School.CareerLoc.Owner != null && s.LotHome != null;
        }

        static List<Sim> CrlPupils()
        {
            List<Sim> r = new List<Sim>();
            if (Household.ActiveHousehold != null) foreach (Sim s in Household.ActiveHousehold.Sims) if (CrlPupil(s)) r.Add(s);
            return r;
        }

        static object CrlOneShot(string op)
        {
            List<Sim> pupils = CrlPupils();
            if (pupils.Count == 0) throw new Exception("no pupil in the household");
            Sim s = pupils[0];
            Lot schoolLot = s.School.CareerLoc.Owner.RabbitHoleProxy.LotCurrent;
            bool trip = op.StartsWith("trip");
            if (op == "visit" || op == "trip")
            {
                s.InteractionQueue.CancelAllInteractions();
                s.SetPosition(schoolLot.EntryPoint());
                if (trip) s.InteractionQueue.Add(s.School.CreateWorkInteractionInstance());   // in class, as on a real trip day
            }
            if (op == "visit")
            {
                Sim friend = null;
                foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (CrlPupil(o) && o.Household != s.Household && !o.Household.IsSpecialHousehold) { friend = o; break; }
                if (friend == null) throw new Exception("no other pupil with a home");
                friend.InteractionQueue.CancelAllInteractions();
                friend.SetPosition(schoolLot.EntryPoint());
                s.GreetSimOnLot(friend.LotHome);
                s.School.SimToVisit = friend; friend.School.SimToBringOver = s;
                CarpoolManager.CarpoolTuning t = new CarpoolManager.CarpoolTuning();
                t.TimeOfPickUp = s.School.StartTime + s.School.DayLength;
                t.TimeOfDropOff = t.TimeOfPickUp + Career.kHoursBeforeStartCarpoolArrives;
                CarpoolManager.CarpoolData.CreateOneShotCarpool(CarNpcManager.NpcCars.CarBusSchool, s.School.SimsGoingToVisit, t, schoolLot, friend.LotHome, s.School.SendChildHome,
                    "Gameplay/Objects/Vehicles/CarpoolManager:GoToFriendsHouse");
            }
            if (op == "trip")
            {
                RabbitHole hole = null;
                foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                    if (h is IFieldTrippable && h.RabbitHoleProxy.LotCurrent != null && !h.RabbitHoleProxy.LotCurrent.IsWorldLot) { hole = h; break; }
                if (hole == null) throw new Exception("no place for a field trip");
                List<SimDescription> who = new List<SimDescription>(); who.Add(s.SimDescription);
                FieldTripSituation.Create(who, s.SimDescription.Age, s.School, hole);
            }
            int ride = 0;
            foreach (CarpoolWithDriver car in Sims3.Gameplay.Queries.GetObjects<CarpoolWithDriver>())
            {
                if (car.HasBeenDestroyed || !(car is CarBusSchool)) continue;
                ride = Math.Max(ride, Array.IndexOf(car.Passengers, s) >= 0 ? 3 : car.InWorld && (car.Position - schoolLot.Position).Length() < 90f
                    && (car.CarRoutingComponent == null || !car.CarRoutingComponent.IsRouting) ? 2 : 1);
            }
            Lot dest = !trip && s.School.SimToVisit != null ? s.School.SimToVisit.LotHome : null;
            FieldTripSituation situation = trip ? FieldTripSituation.GetFieldTripSituation(s) : null;
            Sim adult = situation == null ? null : situation.Adult;
            InteractionInstance i = s.CurrentInteraction;
            bool fine = trip ? s.InteractionQueue.HasInteractionOfType(FieldTripSituation.RabbitHoleFieldTrip.Singleton)
                : dest != null && (s.LotCurrent == dest || i is GoToLot && i.Target == dest);
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["ride"] = ride; r["there"] = trip ? fine : dest != null && s.LotCurrent == dest; r["trip"] = situation != null;
            r["line"] = "carpoolreload " + op + ": ride " + ride + ", " + SimClock.CurrentDayOfWeek + " " + SimClock.CurrentTime().Hour.ToString("0.00") + "; " + s.FirstName
                + (s.LotCurrent == schoolLot ? " school lot " : s.LotCurrent == dest ? " friend's home " : s.LotCurrent == s.LotHome ? " home " : " elsewhere ")
                + (i == null ? "idle" : i.GetType().Name) + (trip ? "; trip " + (situation != null) + " chaperone " + (adult == null || adult.CurrentInteraction == null ? "none" : adult.CurrentInteraction.GetType().Name) : "");
            if (op.EndsWith("verdict")) r["verdict"] = !trip && dest == null ? "verdict: NOT TESTED" : fine ? "verdict: FIXED" : "verdict: BROKEN";
            return r;
        }

        static object CrlForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "look");
            if (op.StartsWith("visit") || op.StartsWith("trip")) return CrlOneShot(op);
            if (op == "setup")
            {
                if (CrlPupils().Count == 0)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (!CrlPupil(s) || s.Household == null || s.Household.IsSpecialHousehold || !s.LotHome.HasValidStreetParking()) continue;
                        Sim grown = null;
                        foreach (Sim o in s.Household.Sims) if (o.IsHuman && o.SimDescription.YoungAdultOrAbove) grown = o;
                        if (grown == null) continue;
                        PlumbBob.ForceSelectActor(grown);
                        break;
                    }
                foreach (Sim s in CrlPupils())
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (s.LotCurrent != s.LotHome) s.SetPosition(s.LotHome.EntryPoint());
                    if (s.School.PickUpCarpool == null) s.School.ScheduleCarpool(true);
                }
            }
            int ride = 0, pupils = 0, fine = 0;
            string text = SimClock.CurrentDayOfWeek + " " + SimClock.CurrentTime().Hour.ToString("0.00");
            foreach (Sim s in CrlPupils())
            {
                pupils++;
                InteractionInstance i = s.CurrentInteraction;
                bool ok = s.School.IsAtWork || i is GoToSchoolInRabbitHole || i is CarpoolManager.GetInCarpool || s.Posture is SittingInVehicle
                    || s.InteractionQueue.HasInteractionOfType(GoToSchoolInRabbitHole.Singleton);
                if (ok) fine++;
                CarpoolManager.CarpoolData p = s.School.PickUpCarpool;
                CarpoolWithDriver car = p == null || p.Car == null || p.Car.HasBeenDestroyed ? null : p.Car;
                if (car != null)
                    ride = Math.Max(ride, car.Passengers.Length > 0 ? 3 : car.InWorld && s.LotHome.StreetParking != null && (car.Position - s.LotHome.Position).Length() < 60f
                        && (car.CarRoutingComponent == null || !car.CarRoutingComponent.IsRouting) ? 2 : 1);
                text += "; " + s.FirstName + (s.LotCurrent == s.LotHome ? " home " : " away ") + (i == null ? "idle" : i.GetType().Name) + (s.School.IsAtWork ? " at school" : "")
                    + (s.School.IsAllowedToWork() ? "" : " no school now");
            }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["ride"] = ride; r["pupils"] = pupils;
            r["line"] = "carpoolreload " + op + ": ride " + ride + ", " + text;
            if (op == "verdict") r["verdict"] = pupils == 0 ? "verdict: NOT TESTED" : fine == pupils ? "verdict: FIXED" : "verdict: BROKEN";
            return r;
        }
    }
}

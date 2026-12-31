using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // carpoolreload_force (docs/2287): the school bus of the active household over a save and a load. Keeps no state: everything is looked up again.
    //   {op: "setup"}   selects a household with a pupil and a street, and puts the pupils at home with nothing to do
    //   {op: "look"}    ride: 0 no bus, 1 on its way, 2 waits at the lot, 3 pupils in it
    //   {op: "verdict"} an hour after the drop-off time: does every pupil go to school, or is there already?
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

        static object CrlForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "look");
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

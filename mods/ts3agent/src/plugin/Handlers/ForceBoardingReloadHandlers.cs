using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // boardreload_force (docs/2292): the boarding school car over a save and a load. Keeps no state.
    //   {op: "call"}    enrols a pupil of the active household (EA's dialog and the payment left out) and sends the car
    //   {op: "look"}    driving: the car is on its way; atschool: the pick-up is over and the pupil is enrolled
    //   {op: "verdict"} is the pupil at the school or being fetched, or out of it?
    public static partial class Handlers
    {
        static void RegisterForceBoardingReload() { Dispatcher.Register("boardreload_force", BrlForce); }

        static object BrlForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "look");
            if (op == "call")
                foreach (Sim s in Household.ActiveHousehold.Sims)
                {
                    if (!s.IsHuman || !(s.SimDescription.Child || s.SimDescription.Teen)) continue;
                    s.InteractionQueue.CancelAllInteractions();
                    if (s.LotCurrent != s.LotHome) s.SetPosition(s.LotHome.EntryPoint());
                }
            SimDescription pupil = null;
            foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions)
                if ((d.Child || d.Teen) && (pupil == null || d.IsEnrolledInBoardingSchool())) pupil = d;
            if (pupil == null) throw new Exception("no pupil in the household");
            if (op == "call")
            {
                BoardingSchool.BoardingSchoolData school = null;
                foreach (BoardingSchool.BoardingSchoolData x in BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.Values) { school = x; break; }
                pupil.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(pupil, school);
                BoardingSchoolPickUpSituation.Create(pupil.CreatedSim.LotHome, pupil.CreatedSim, school);
            }
            BoardingSchoolPickUpSituation ride = null;
            foreach (Situation s in Situation.sAllSituations) if (s is BoardingSchoolPickUpSituation) ride = (BoardingSchoolPickUpSituation)s;
            Sim driver = ride == null || ride.Car == null ? null : ride.Car.Driver;
            Lot home = Household.ActiveHousehold.LotHome;
            float far = driver == null ? -1f : (driver.Position - home.Position).Length();
            bool enrolled = pupil.IsEnrolledInBoardingSchool();
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["driving"] = driver != null && driver.CurrentInteraction is BoardingSchoolPickUpSituation.GoToStudentsLot && far < 5000f && driver.LotCurrent != home;
            r["atschool"] = enrolled && ride == null;
            if (op == "verdict") r["verdict"] = enrolled ? "verdict: FIXED" : ride == null ? "verdict: BROKEN" : "verdict: UNEXPECTED";
            r["line"] = "boardreload " + op + ": " + pupil.FullName + " enrolled " + enrolled + ", car " + (driver == null ? "none" : far.ToString("0") + " m from the home");
            return r;
        }
    }
}

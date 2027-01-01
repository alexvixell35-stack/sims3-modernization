using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // board_stuck_force (docs/2314, ts3fixes BoardStuck.cs):
    //   {"op":"set"}: two teens move into the active household. {"op":"fill"}, some seconds later, when they have pockets: everybody below is enrolled and at home.
    //       StuckTeen: the car's alarm is used up and no car came. StuckAdult, a grown-up of the household: the school took their pockets (EA's SetUpSchoolAlarm). WaitTeen: the car comes tomorrow.
    //   {"op":"check"}, after a save, a load and half an hour: who is still at the school, who may look for a job, and whether the adult has both things.
    public static partial class Handlers
    {
        static void RegisterForceBoardStuck()
        {
            Dispatcher.Register("board_stuck_force", BoardStuckForce);
        }

        static object BoardStuckForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (a.Str("op") == "set") BsfSet(r);
            else if (a.Str("op") == "fill") BsfFill(r);
            else BsfCheck(r);
            return r;
        }

        static void BsfSim(string first)
        {
            Household h = Household.ActiveHousehold;
            foreach (SimDescription old in new List<SimDescription>(h.SimDescriptions)) if (old.FirstName == first) { old.FirstName = "Old" + first; }
            SimDescription sd = Genetics.MakeSim(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
            sd.FirstName = first;
            sd.LastName = h.Name;
            h.Add(sd);
            sd.Instantiate(h.LotHome);
        }

        static void BsfSet(Dictionary<string, object> r)
        {
            BsfSim("StuckTeen");
            BsfSim("WaitTeen");
            r["line"] = "boardstuck: two teens moved in";
        }

        static SimDescription BsfEnrol(SimDescription sd, BoardingSchool.BoardingSchoolData school)
        {
            if (sd == null || sd.CreatedSim == null || sd.CreatedSim.Inventory == null) throw new Exception("a pupil is not in the house: " + (sd == null ? "no Sim" : sd.FirstName + (sd.CreatedSim == null ? " has no body" : " has no pockets")));
            sd.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(sd, school);
            if (sd.CareerManager.School != null) sd.CareerManager.School.LeaveJob(false, Career.LeaveJobReason.kJobBecameInvalid);
            return sd;
        }

        static void BsfFill(Dictionary<string, object> r)
        {
            BoardingSchool.BoardingSchoolData school = null;
            foreach (BoardingSchool.BoardingSchoolData d in BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.Values) { school = d; break; }
            FieldInfo alarm = typeof(BoardingSchool.BoardingSchoolInfo).GetField("mBoardingSchoolAlarm", BindingFlags.Instance | BindingFlags.NonPublic);
            SimDescription teen = null, wait = null, adult = null;
            foreach (SimDescription sd in Household.ActiveHousehold.SimDescriptions)
            {
                if (sd.FirstName == "StuckTeen") teen = sd;
                else if (sd.FirstName == "WaitTeen") wait = sd;
                else if (sd.IsHuman && sd.YoungAdultOrAbove && sd.CreatedSim != null && sd.CreatedSim.Inventory != null && (adult == null || sd.FirstName == "StuckAdult")) adult = sd;
            }
            BsfEnrol(wait, school);
            BsfEnrol(teen, school);
            AlarmManager.Global.RemoveAlarm((AlarmHandle)alarm.GetValue(teen.BoardingSchool));
            BsfEnrol(adult, school);
            adult.FirstName = "StuckAdult";
            AlarmManager.Global.RemoveAlarm((AlarmHandle)alarm.GetValue(adult.BoardingSchool));
            adult.CreatedSim.Inventory.TryToAdd(Ingredient.Create(IngredientData.NameToDataMap["Apple"]));
            adult.BoardingSchool.SetUpSchoolAlarm();
            adult.CreatedSim.Inventory.TryToAdd(Ingredient.Create(IngredientData.NameToDataMap["Tomato"]));
            r["line"] = "boardstuck: three Sims enrolled at " + school.SchoolType + ", one waits for the car; the school has the adult's apple, and the adult has a tomato";
        }

        static void BsfCheck(Dictionary<string, object> r)
        {
            string s = "boardstuck:";
            bool teen = false, adult = false, wait = false;
            Household h = Household.ActiveHousehold;
            foreach (SimDescription sd in h.SimDescriptions)
            {
                if (sd.FirstName != "StuckTeen" && sd.FirstName != "StuckAdult" && sd.FirstName != "WaitTeen") continue;
                bool at = sd.IsEnrolledInBoardingSchool(), job = sd.CreatedSim != null && Career.FindJobTest(sd.CreatedSim), school = sd.CareerManager.School != null;
                s += " " + sd.FirstName + (sd.CreatedSim == null ? " away" : " at home") + (at ? ", at boarding school" : ", not at boarding school") + (school ? ", town school" : ", no town school") + (job ? ", may look for a job" : ", no job for him");
                if (sd.FirstName == "StuckTeen") teen = !at && school;
                else if (sd.FirstName == "WaitTeen") wait = at;
                else
                {
                    int apple = BsfCount(sd.CreatedSim.Inventory, "Apple"), tomato = BsfCount(h.SharedFamilyInventory.Inventory, "Tomato");
                    adult = !at && job && apple == 1 && tomato > 0;
                    s += ", stored apple " + (apple == 1 ? "back" : "missing") + ", new tomato " + (tomato > 0 ? "in the family inventory" : BsfCount(sd.CreatedSim.Inventory, "Tomato") > 0 ? "on him" : "gone");
                }
                s += ";";
            }
            r["line"] = s;
            r["verdict"] = teen && adult && wait ? "verdict: FIXED" : !teen && !adult && wait ? "verdict: BROKEN" : "verdict: MIXED";
        }

        static int BsfCount(Sims3.Gameplay.Inventory inv, string name)
        {
            int n = 0;
            foreach (Ingredient i in inv.FindAll<Ingredient>(false)) if (i.Data == IngredientData.NameToDataMap[name]) n++;
            return n;
        }
    }
}

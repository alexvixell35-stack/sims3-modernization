using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2314 boardstuck: a Sim who is at home while the game still has him at boarding school never gets out of that state. The phone withdraws only pupils who are away, the birthday graduates
    //   only pupils who are away, and every test for school, job and travel turns him down, for life.
    // Once per load such Sims are taken out of the school with EA's own call and get a town school. A pupil who waits for the car keeps his place.
    public static partial class Fixes
    {
        static readonly FieldInfo sBskAlarm = typeof(BoardingSchool.BoardingSchoolInfo).GetField("mBoardingSchoolAlarm", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sBskItems = typeof(BoardingSchool.BoardingSchoolInfo).GetField("mInventoryItems", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyBoardStuck()
        {
            if (sBskAlarm == null || sBskItems == null) { AppliedLog().Add("boardstuck: a field was not found"); return; }
            World.OnWorldLoadFinishedEventHandler += delegate
            {
                if (ShortcutOn("boardstuck") && BskFind().Count > 0)   // half an hour later: a car that was on its way at the save comes first
                    AlarmManager.Global.AddAlarm(30f, TimeUnit.Minutes, BskRepair, "ts3fixes boardstuck", AlarmType.NeverPersisted, null);
            };
        }

        static List<SimDescription> BskFind()
        {
            List<SimDescription> stuck = new List<SimDescription>();
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription sd in h.AllSimDescriptions)
                    if (sd != null && sd.CreatedSim != null && sd.IsEnrolledInBoardingSchool() && sd.CreatedSim.GetSituationOfType<BoardingSchoolPickUpSituation>() == null
                        && (sBskItems.GetValue(sd.BoardingSchool) != null || AlarmManager.Global.GetTimeLeft((AlarmHandle)sBskAlarm.GetValue(sd.BoardingSchool), TimeUnit.Minutes) <= 0f)) stuck.Add(sd);   // the school took his pockets, or the car's alarm is used up
            return stuck;
        }

        static void BskRepair()
        {
            foreach (SimDescription sd in BskFind())
            {
                try
                {
                    Sim sim = sd.CreatedSim;
                    // EA's call destroys what he carries now before it gives back what the school kept
                    if (sBskItems.GetValue(sd.BoardingSchool) != null && sd.Household.SharedFamilyInventory != null) sim.Inventory.MoveObjectsTo(sd.Household.SharedFamilyInventory.Inventory);
                    sd.BoardingSchool.OnRemovedFromSchool();
                    if (sd.TeenOrBelow) sd.AssignSchool();
                    DiagLine("boardstuck: " + sd.FullName + " was at home and still at boarding school; taken out of it");
                }
                catch (Exception e) { DiagLine("boardstuck: " + e.GetType().Name + " " + e.Message); }   // the next Sim must still be helped
            }
        }
    }
}

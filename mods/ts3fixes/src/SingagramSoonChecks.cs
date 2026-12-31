using System;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of SingagramSoon.cs (docs/12648). Real: EA's listener and its alarm, for "was robbed" of a neighbour. Forced: the clock, and the selected Sim is a
    // level 10 singer for the length of the call (a stand-in job). Clock, job and alarm are put back in the same step; no job is made.
    public static partial class Fixes
    {
        delegate ListenerAction SgsProcess(Event e);

        // Hours until the sing-a-gram for an event at this hour; -1 = none came.
        static float SgsAt(SimDescription victim, float hour)
        {
            long clock = SimClock.TicksAdvanced;
            uint before = SgsNewest();
            float left = -1f;
            try
            {
                WklClock(hour);
                ((SgsProcess)Bind(typeof(SgsProcess), Activator.CreateInstance(sSgsListener, true), sSgsListener.GetMethod("ProcessEvent", kInstAll)))(new SimDescriptionEvent(EventTypeId.kWasRobbed, victim));
                for (uint n = SgsNewest(); n > before; n--)
                {
                    AlarmHandle h = SgsHandle(n);
                    if (!SgsIs(h)) continue;
                    left = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours);
                    AlarmManager.Global.RemoveAlarm(h);
                }
            }
            finally { SimClock.TicksAdvanced = clock; }
            return left;
        }

        static string SgsForce(Sim me)
        {
            int at = Array.IndexOf(SingerCareer.kCheerUpEvents, EventTypeId.kWasRobbed);
            float hour = at < 0 ? 0f : SingerCareer.kCheerUpSpawnTimes[at];
            SimDescription victim = null;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == me.Household || h.LotHome == null || h.LotHome.LotId == 0) continue;
                foreach (SimDescription d in h.SimDescriptions) if (d.IsHuman && !d.ChildOrBelow) { victim = d; break; }
                if (victim != null) break;
            }
            if (hour < 2f || hour > 22f || victim == null || me.CareerManager == null) return "hour " + hour + ", neighbour " + (victim != null) + "; verdict: SETUP";
            FieldInfo job = typeof(CareerManager).GetField("mJob", kInstAll);
            object was = job.GetValue(me.CareerManager);
            object singer = FormatterServices.GetUninitializedObject(typeof(SingerCareer));
            typeof(XpBasedCareer).GetField("mLevel", kInstAll).SetValue(singer, 10);
            typeof(SingerCareer).GetField("mLevelToLearn", kInstAll).SetValue(singer, new int[] { 1, 1, 2, 3 });
            float early, same, late;
            job.SetValue(me.CareerManager, singer);
            try
            {
                early = SgsAt(victim, hour - 2f);
                same = SgsAt(victim, hour + 0.5f);
                late = SgsAt(victim, hour + 1.5f);
            }
            finally { job.SetValue(me.CareerManager, was); }
            bool well = early > 1.5f && early < 2.5f && late > 22f && late < 23f;
            return "hours until the job for " + hour + ":00: event 2 h before " + early.ToString("0.0") + ", half an hour after " + same.ToString("0.0") + ", 1.5 h after " + late.ToString("0.0")
                + "; verdict: " + (early < 0f || same < 0f || late < 0f ? "SETUP" : !well ? "WRONG" : same > 25f ? "BROKEN" : same > 23f && same < 24f ? "FIXED" : "WRONG");
        }

        public static object SingagramSoonCheck(string what) { return WklCheck("singagramsoon", what, kSgs, SgsForce); }
    }
}

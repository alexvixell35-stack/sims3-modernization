using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // docs/2316 sickschoolday: a pupil with germs who turns back on the way to school gets a day off. EA books it as a day to come, and the school bell takes one booked day each morning.
    //   After the bell that is too late for today: the pupil stays home today and loses the next school day as well, without a bus and with "school is not in session".
    // Here such a day off after the bell is today's.
    public static partial class Fixes
    {
        static FieldInfo sSsdTook;

        static void ApplySickSchoolDay()
        {
            sSsdTook = typeof(Occupation).GetField("mTookDayOff", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sSsdTook == null) { AppliedLog().Add("sickschoolday: mTookDayOff was not found"); return; }
            Patch(typeof(Occupation), "TakePaidTimeOff", new Type[] { typeof(int) }, typeof(SickSchoolDayHook), "PaidHook", "PaidOrig");
        }

        static bool SsdToday(Occupation job, int days)
        {
            School s = job as School;
            if (s == null || days != 1 || !ShortcutOn("sickschoolday")) return false;
            Sim pupil = s.OwnerDescription == null ? null : s.OwnerDescription.CreatedSim;
            if (pupil == null || !pupil.BuffManager.HasElement(BuffNames.Germy)) return false;
            InteractionInstance way = pupil.CurrentInteraction;   // a graduation books a day for a pupil too, and means the next one
            if (!(way is GoToSchoolInRabbitHole) && !(way is CarpoolManager.GetInCarpool)) return false;
            float now = SimClock.HoursPassedOfDay;
            if (!s.IsWorkDay || now < s.StartTime) return false;
            if (now < s.FinishTime) sSsdTook.SetValue(s, true);   // the end of school takes it back; after the end there is nothing left to take off
            s.SetHoursUntilWork();
            EventTracker.SendEvent(EventTypeId.kOccupationTookPaidTimeOff, pupil);
            return true;
        }

        public class SickSchoolDayHook
        {
            public void PaidHook(int daysOff)
            {
                object o = this;
                if (!SsdToday((Occupation)o, daysOff)) PaidOrig(daysOff);
            }

            public void PaidOrig(int daysOff) { }   // receives EA's body
        }
    }
}

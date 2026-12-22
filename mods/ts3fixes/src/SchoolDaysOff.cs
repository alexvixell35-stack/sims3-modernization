using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Days without school, and the curfew (docs/11203). Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   snownobus      [99050-99052] a snow day without a school bus: the notice comes and nobody is sent to school
    //   clubdayoff     [99053-99055] the panel does not say "missing the after-school activity" on a holiday or a day off
    //   latejobcurfew  [99056-99058] a job with late hours frees a teen from the curfew only while at work or on the way
    public static partial class Fixes
    {
        const int kSdoBus = 99050, kSdoClub = 99053, kSdoLate = 99056;

        const BindingFlags kSdoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SdoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SdoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SdoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SdoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSdoGo = typeof(Occupation).GetField("mRegularWorkDayGoToWorkHandle", kSdoAll), sSdoOff = typeof(Occupation).GetField("mTookDayOff", kSdoAll), sSdoTrip = typeof(School).GetField("mHadFieldTripToday", kSdoAll);
        static readonly FieldInfo sSdoLate = typeof(CareerLevel).GetField("mIsSupervised", kSdoAll), sSdoLateTown = typeof(CareerLevel).GetField("mIsSupervisedDowntown", kSdoAll);
        // by Sim: the last school day he had off. Not saved; EA forgets it at the end of school, two hours before the club ends.
        static readonly Dictionary<ulong, DateAndTime> sSdoFree = new Dictionary<ulong, DateAndTime>();
        static bool sSdoWorld;

        static void ApplySchoolDaysOff()
        {
            if (ShortcutOn("snownobus") && SdoHave("snownobus", sSdoGo, "Occupation.mRegularWorkDayGoToWorkHandle"))
                Patch(typeof(School), "RegularWorkDayTwoHourBeforeStartAlarmHandler", Type.EmptyTypes, typeof(SdoSnowHook), "BeforeHook", "BeforeOrig");
            if (ShortcutOn("clubdayoff") && SdoHave("clubdayoff", sSdoOff, "Occupation.mTookDayOff") && SdoHave("clubdayoff", sSdoTrip, "School.mHadFieldTripToday"))
            {
                Patch(typeof(School), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(SdoClubHook), "EndHook", "EndOrig");
                Patch(typeof(School), "GetHoursUntilWorkString", Type.EmptyTypes, typeof(SdoClubHook), "TextHook", "TextOrig");
                if (!sSdoWorld) { sSdoWorld = true; World.OnWorldLoadFinishedEventHandler += delegate { sSdoFree.Clear(); }; }
            }
            if (ShortcutOn("latejobcurfew") && SdoHave("latejobcurfew", sSdoLate, "CareerLevel.mIsSupervised") && SdoHave("latejobcurfew", sSdoLateTown, "CareerLevel.mIsSupervisedDowntown"))
                Patch(typeof(Sim), "IsSupervised", Type.EmptyTypes, typeof(SdoLateHook), "LateHook", "LateOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the teen busy with the job? At work, on the way there, or on the way home: no longer after the shift than the trip takes
        // him (EA's own average for this job).
        internal static bool SdoBusy(bool atWork, bool going, float now, float end, float trip)
        {
            float since = now - end;
            if (since < 0f) since += 24f;
            return atWork || going || since <= trip;
        }

        // ---- snownobus ---------------------------------------------------------------------------------------------------

        // EA's early returns, asked before it runs: without them an old flag would count
        static bool SdoSchoolToday(School s)
        {
            if (s.PickUpCarpool != null || s.OwnerDescription == null || s.OwnerDescription.CreatedSim == null) return false;
            DateAndTime t = SimClock.CurrentTime();
            t.Ticks += SimClock.ConvertToTicks(2.1f, TimeUnit.Hours);
            return s.IsWorkHour(t);
        }

        static void SdoSnowDay(School s)
        {
            if (!s.IsSnowDay || !SdoTry("snownobus", kSdoBus)) return;
            AlarmManager.Global.RemoveAlarm((AlarmHandle)sSdoGo.GetValue(s));
            sSdoGo.SetValue(s, AlarmHandle.kInvalidHandle);
            Sim sim = s.OwnerDescription.CreatedSim;
            // the two lines EA runs for a child with a bus
            sim.ShowTNSAndPlayStingIfSelectable("sting_snow_day", TNSNames.SnowDaySchoolTNS, sim, sim, null, null, sim.IsFemale, sim.IsFemale);
            EventTracker.SendEvent(EventTypeId.kSnowDay, sim);
            PatchCounters()[kSdoBus + 1]++;
        }

        public class SdoSnowHook
        {
            public void BeforeHook()
            {
                School s = (School)(object)this;
                bool today = false;
                try { today = SdoSchoolToday(s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdoBus + 2]++; }
                BeforeOrig();
                if (!today) return;
                try { SdoSnowDay(s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdoBus + 2]++; }
            }
            public void BeforeOrig() { }
        }

        // ---- clubdayoff --------------------------------------------------------------------------------------------------

        static bool SdoFree(School s)
        {
            DateAndTime now = SimClock.CurrentTime(), day;
            if (HolidayManager.Instance != null && HolidayManager.Instance.IsThisDayAHoliday(now)) return true;
            return sSdoFree.TryGetValue(s.OwnerDescription.SimDescriptionId, out day) && SimClock.IsSameDay(day, now);
        }

        // Would EA say that he misses the club?
        static bool SdoSaysMissing(School s)
        {
            Sim sim = s.OwnerDescription == null ? null : s.OwnerDescription.CreatedSim;
            if (sim == null || s.IsSnowDay || (bool)sSdoTrip.GetValue(s)) return false;
            return SimClock.IsTimeBetweenTimes(s.FinishTime, s.FinishTime + AfterschoolActivity.kAfterschoolActivityLength) && SdoFree(s) && AfterschoolActivity.HasAfterschoolActivityOnDays(sim, SimClock.CurrentDayOfWeek);
        }

        public class SdoClubHook
        {
            public void EndHook()
            {
                try
                {
                    School s = (School)(object)this;
                    if (s.OwnerDescription != null && (bool)sSdoOff.GetValue(s)) sSdoFree[s.OwnerDescription.SimDescriptionId] = SimClock.CurrentTime();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdoClub + 2]++; }
                EndOrig();
            }
            public void EndOrig() { }

            // On a field trip day EA skips the club and gives the ordinary text ("hours until school"). That is the text for a day off too.
            public string TextHook()
            {
                School s = (School)(object)this;
                bool free = false;
                try { free = SdoSaysMissing(s) && SdoTry("clubdayoff", kSdoClub); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdoClub + 2]++; }
                if (!free) return TextOrig();
                PatchCounters()[kSdoClub + 1]++;
                sSdoTrip.SetValue(s, true);
                try { return TextOrig(); }
                finally { sSdoTrip.SetValue(s, false); }
            }
            public string TextOrig() { return null; }
        }

        // ---- latejobcurfew -----------------------------------------------------------------------------------------------

        // The job EA lets him off for, while he is not busy with it; or null
        static CareerLevel SdoIdleJob(Sim s)
        {
            if (s.SimDescription == null || !s.SimDescription.Teen || s.CareerManager == null) return null;
            Career j = s.CareerManager.OccupationAsCareer;
            if (j == null || j.CurLevel == null || !j.CurLevel.IsSupervised) return null;
            return SdoBusy(j.IsAtWork, j.IsSimGoingToWork(), SimClock.HoursPassedOfDay, j.FinishTime, j.AverageTimeToReachWork) ? null : j.CurLevel;
        }

        public class SdoLateHook
        {
            // EA's own test again without the job: at home, at a friend's, with a parent, on the way home all still count
            public bool LateHook()
            {
                if (!LateOrig()) return false;
                CareerLevel l = null;
                try { l = SdoIdleJob((Sim)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdoLate + 2]++; }
                if (l == null) return true;
                object a = sSdoLate.GetValue(l), b = sSdoLateTown.GetValue(l);
                bool rest;
                sSdoLate.SetValue(l, false); sSdoLateTown.SetValue(l, false);
                try { rest = LateOrig(); }
                finally { sSdoLate.SetValue(l, a); sSdoLateTown.SetValue(l, b); }
                if (rest || !Sim.TeenCurfewIsInEffect || !SdoTry("latejobcurfew", kSdoLate)) return true;
                PatchCounters()[kSdoLate + 1]++;
                return false;
            }
            public bool LateOrig() { return false; }
        }
    }
}

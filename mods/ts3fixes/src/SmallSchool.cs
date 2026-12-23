using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Small school and phone faults (docs/12192). Three switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   finalsdaysunday [112950-112952] the days until finals on the first Sunday of a two-week term: 5, not 12
    //   fieldtripempty  [112953-112955] no field trip when no child of the household comes along
    //   phonewitness    [112956-112958] a call to a secret lover is overheard only by somebody awake, old enough and near, at home
    public static partial class Fixes
    {
        const int kSmsFinals = 112950, kSmsTrip = 112953, kSmsPhone = 112956;
        const BindingFlags kSmsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SmsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SmsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SmsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SmsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSmsList = typeof(School).GetField("sFieldTripSimDescription", kSmsAll), sSmsAlarm = typeof(School).GetField("sFieldTripAlarm", kSmsAll),
            sSmsRadius = typeof(RomanceVisibilityState).GetField("kRomanceVisibilityRadius", kSmsAll);
        static readonly FieldInfo sSmsState = typeof(Relationship).GetField("RomanceVisibilityState", kSmsAll);

        static void ApplySmallSchool()
        {
            if (ShortcutOn("finalsdaysunday")) Patch(typeof(AcademicCareer), "get_DaysUntilFinals", Type.EmptyTypes, typeof(SmsFinalsHook), "DaysHook", "DaysOrig");
            if (ShortcutOn("fieldtripempty") && SmsHave("fieldtripempty", sSmsList, "School.sFieldTripSimDescription") && SmsHave("fieldtripempty", sSmsAlarm, "School.sFieldTripAlarm"))
                Patch(typeof(School), "BeginFieldTrip", Type.EmptyTypes, typeof(SmsTripHook), "BeginHook", "BeginOrig");
            if (ShortcutOn("phonewitness") && SmsHave("phonewitness", sSmsRadius, "RomanceVisibilityState.kRomanceVisibilityRadius") && SmsHave("phonewitness", sSmsState, "Relationship.RomanceVisibilityState"))
                Patch(typeof(Relationship), "UpdateRomanceVisibilityForPhoneCallIfNecessary", new Type[] { typeof(Sim), typeof(Sim) }, typeof(SmsPhoneHook), "CallHook", "CallOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA adds a week through trip day 7. Day 7 is the first Sunday, and Sunday starts the calendar week (0): the week is over.
        internal static int SmsDays(int shown, bool sunday, int tripDay) { return sunday && tripDay == 7 && shown > 7 ? shown - 7 : shown; }

        // EA's rule for an audience of a romance (same room, its own radius, no toddlers), and awake.
        internal static bool SmsHears(bool home, bool sameRoom, bool near, bool childOrAbove, bool asleep) { return home && sameRoom && near && childOrAbove && !asleep; }

        // ---- finalsdaysunday ---------------------------------------------------------------------------------------------

        public class SmsFinalsHook
        {
            public int DaysHook()
            {
                int r = DaysOrig();
                try
                {
                    int d = SmsDays(r, SimClock.CurrentDayOfWeek == DaysOfTheWeek.Sunday, GameStates.CurrentDayOfTrip);
                    if (d == r || !SmsTry("finalsdaysunday", kSmsFinals)) return r;
                    PatchCounters()[kSmsFinals + 1]++;
                    return d;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmsFinals + 2]++; }
                return r;
            }
            public int DaysOrig() { return 0; }
        }

        // ---- fieldtripempty ----------------------------------------------------------------------------------------------

        public class SmsTripHook
        {
            public static void BeginHook()
            {
                try
                {
                    List<SimDescription> l = (List<SimDescription>)sSmsList.GetValue(null);
                    if (l != null && !l.Exists(SmsComes) && SmsTry("fieldtripempty", kSmsTrip))
                    {
                        // EA's own steps for a pupil who skipped, without the trip
                        sSmsAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
                        foreach (SimDescription d in l)
                            if (d.CreatedSim != null && d.CreatedSim.School != null) d.CreatedSim.ShowTNSIfSelectable(TNSNames.FieldTripSkipped, d.CreatedSim, null, d.CreatedSim);
                        School.ResetFieldTripStatics();
                        PatchCounters()[kSmsTrip + 1]++;
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmsTrip + 2]++; }
                BeginOrig();
            }
            public static void BeginOrig() { }
        }

        static bool SmsComes(SimDescription d)
        {
            School s = d.CreatedSim == null ? null : d.CreatedSim.School;
            return s != null && (s.IsAtWork || s.IsSimGoingToWork());
        }

        // ---- phonewitness ------------------------------------------------------------------------------------------------

        // hears = false: EA's own question (anybody of the household on the lot).
        static bool SmsWitness(Sim who, bool hears)
        {
            if (who == null || who.Household == null) return false;
            foreach (Sim s in who.Household.Sims)
                if (s != who && s.LotCurrent == who.LotCurrent && (!hears || SmsHears(who.LotCurrent != null && who.LotCurrent == who.LotHome, s.RoomId == who.RoomId,
                    s.GetDistanceToObject(who) <= (float)sSmsRadius.GetValue(null), s.SimDescription.ChildOrAbove, s.IsSleeping))) return true;
            return false;
        }

        public class SmsPhoneHook
        {
            public void CallHook(Sim caller, Sim receiver)
            {
                try
                {
                    if (sSmsState.GetValue(this) != null && (SmsWitness(caller, false) || SmsWitness(receiver, false)) && !SmsWitness(caller, true) && !SmsWitness(receiver, true)
                        && SmsTry("phonewitness", kSmsPhone)) { PatchCounters()[kSmsPhone + 1]++; return; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmsPhone + 2]++; }
                CallOrig(caller, receiver);
            }
            public void CallOrig(Sim caller, Sim receiver) { }
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // birthdaynotice (docs/12661), ON by default (EA bug). No tuning change, nothing new in a save.
    // EA notes per age that a played Sim was told "birthday soon" and "birthday today", and never takes the note back. Two things start an age afresh: growing
    // younger (Young Again potion, AgeDown) and AgingState.ResetAndExtendAgingStage (ambrosia, and coming back from the dead). The next birthday then comes without a word.
    // Here the notes for the age that starts, and for older ones, are cleared at that moment. Notes for younger ages stay. The one note for "graduation soon" is cleared
    // when the age that starts is teen or younger.
    // ResetAndExtendAgingStage also leaves the alarms of the old birthday running: "soon" and "today" (06:30), and the birthday itself in the evening, whose callback does not look at the
    // age again. Without a note the messages would now tell of a birthday that is an age away, so the alarms go too, by EA's own cancel, as a life fruit does (Ingredient.LifeFruitEatEffects).
    // On a trip the Sim has another AgingState. On the way home EA merges age and years into the Sim of the home town, whose notes know nothing of a potion drunk
    // there: when the merge makes him younger, or sets his years back by more than the days of the early message, his notes are cleared as well.
    public static partial class Fixes
    {
        const int kBdn = 121460;  // stale notes left (off) / cleared (on) / errors
        static readonly FieldInfo sBdnToday = typeof(AgingState).GetField("AgeTransitionMessagesGiven", kInstAll), sBdnSoon = typeof(AgingState).GetField("AgeTransitionEarlyMessagesGiven", kInstAll),
            sBdnWho = typeof(AgingState).GetField("SimDescription", kInstAll), sBdnGraduation = typeof(AgingState).GetField("GraduationEarlyMessageGiven", kInstAll),
            sBdnBirthday = typeof(AgingState).GetField("AgeTransitionWithoutCakeAlarm", kInstAll),
            sBdnEarlyDays = typeof(AgingManager).GetField("kDaysEarlyToShowBirthdayMessage", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo[] sBdnNews = { typeof(AgingState).GetField("AgeTransitionEarlyMessageAlarm", kInstAll), typeof(AgingState).GetField("AgeTransitionMessageAlarm", kInstAll),
            typeof(AgingState).GetField("GraduationEarlyMessageAlarm", kInstAll) };

        static void ApplyBirthdayNotice()
        {
            if (sBdnToday == null || sBdnSoon == null || sBdnWho == null || sBdnGraduation == null || sBdnBirthday == null || sBdnEarlyDays == null || Array.IndexOf(sBdnNews, null) >= 0 || sCancelAging == null) { AppliedLog().Add("birthdaynotice: a field of AgingState was not found"); return; }
            Patch(typeof(AgingState), "AgeTransitionCompleted", new Type[] { typeof(StateMachineClient), typeof(bool), typeof(bool) }, typeof(BdnDownHook), "DoneHook", "DoneOrig");
            Patch(typeof(AgingState), "ResetAndExtendAgingStage", new Type[] { typeof(float) }, typeof(BdnResetHook), "ResetHook", "ResetOrig");
            Patch(typeof(SimDescription), "MergeTravelInformation", new Type[] { typeof(SimDescription) }, typeof(BdnHomeHook), "HomeHook", "HomeOrig");
        }

        // The ages are bits, the younger the lower.
        internal static uint BdnKeep(uint given, uint age) { return age == 0 ? given : given & (age - 1); }

        static uint BdnGiven(FieldInfo f, AgingState s) { return (uint)(CASAgeGenderFlags)f.GetValue(s); }

        // Did the trip start his age afresh? A good meal abroad moves the same birthday by a day or so and does not count. -1 is EA's "years not known".
        internal static bool BdnWentBack(uint ageWas, uint age, float yearsWas, float years, float early)
        {
            return age < ageWas || (age == ageWas && yearsWas != -1f && yearsWas - years > early);
        }

        static bool BdnArmed(FieldInfo alarm, AgingState s) { return (AlarmHandle)alarm.GetValue(s) != AlarmHandle.kInvalidHandle; }

        static int BdnAlarms(AgingState s)
        {
            int n = BdnArmed(sBdnBirthday, s) ? 1 : 0;
            foreach (FieldInfo f in sBdnNews) if (BdnArmed(f, s)) n++;
            return n;
        }

        static void BdnStopAlarms(AgingState s)
        {
            // EA's cancel also drops the clothes made ready for the next age. Not while he is growing up: then they are in use.
            if (BdnArmed(sBdnBirthday, s) && !s.IsAgingInProgress()) ((DrCancelAgingFn)Bind(typeof(DrCancelAgingFn), AgingManager.Singleton, sCancelAging))(s);
            foreach (FieldInfo f in sBdnNews)
            {
                if (!BdnArmed(f, s)) continue;
                AlarmManager.Global.RemoveAlarm((AlarmHandle)f.GetValue(s));
                f.SetValue(s, AlarmHandle.kInvalidHandle);
            }
        }

        static void BdnFresh(AgingState s)
        {
            try
            {
                SimDescription d = s == null ? null : (SimDescription)sBdnWho.GetValue(s);
                if (d == null) return;
                uint age = (uint)d.Age, today = BdnGiven(sBdnToday, s), soon = BdnGiven(sBdnSoon, s);
                bool graduation = age <= (uint)CASAgeGenderFlags.Teen && (bool)sBdnGraduation.GetValue(s);
                if (BdnKeep(today, age) == today && BdnKeep(soon, age) == soon && !graduation && BdnAlarms(s) == 0) return;
                if (!ShortcutOn("birthdaynotice")) { PatchCounters()[kBdn]++; return; }
                BdnStopAlarms(s);
                sBdnToday.SetValue(s, (CASAgeGenderFlags)BdnKeep(today, age));
                sBdnSoon.SetValue(s, (CASAgeGenderFlags)BdnKeep(soon, age));
                if (graduation) sBdnGraduation.SetValue(s, false);
                PatchCounters()[kBdn + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBdn + 2]++; }
        }

        static void BdnHome(SimDescription d, uint ageWas, float yearsWas)
        {
            try
            {
                if (d.AgingState == null || AgingManager.Singleton == null) return;
                if (BdnWentBack(ageWas, (uint)d.Age, yearsWas, d.AgingYearsSinceLastAgeTransition, AgingManager.Singleton.SimDaysToAgingYears((float)sBdnEarlyDays.GetValue(null)))) BdnFresh(d.AgingState);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBdn + 2]++; }
        }

        // The new age is set before EA calls this. EA's body may show a dialog, so our part comes first.
        public class BdnDownHook
        {
            public void DoneHook(StateMachineClient ageTransitionStateMachine, bool agingDown, bool updateMotiveTuning)
            {
                if (agingDown) BdnFresh((AgingState)(object)this);
                DoneOrig(ageTransitionStateMachine, agingDown, updateMotiveTuning);
            }
            public void DoneOrig(StateMachineClient ageTransitionStateMachine, bool agingDown, bool updateMotiveTuning) { } // receives AgingState.AgeTransitionCompleted
        }

        public class BdnResetHook
        {
            public void ResetHook(float percentageToIncreaseBy)
            {
                BdnFresh((AgingState)(object)this);
                ResetOrig(percentageToIncreaseBy);
            }
            public void ResetOrig(float percentageToIncreaseBy) { } // receives AgingState.ResetAndExtendAgingStage
        }

        // this: the Sim of the home town, importedDescription: the same Sim as he comes from the trip.
        public class BdnHomeHook
        {
            public void HomeHook(SimDescription importedDescription)
            {
                SimDescription d = (SimDescription)(object)this;
                uint ageWas = (uint)d.Age;
                float yearsWas = d.AgingYearsSinceLastAgeTransition;
                HomeOrig(importedDescription);
                BdnHome(d, ageWas, yearsWas);
            }
            public void HomeOrig(SimDescription importedDescription) { } // receives SimDescription.MergeTravelInformation(SimDescription)
        }
    }
}

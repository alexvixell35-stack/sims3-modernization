using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Towns without a city hall or a school (docs/12140). Two switches, both ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   nocityhallreward  [109700-109702] profession rewards are given at once when there is no city hall to give them
    //   noschoolgraduate  [109703-109705] a Sim who went to school graduates also when the town has no school on that day
    public static partial class Fixes
    {
        const int kOddReward = 109700, kOddSchool = 109703;
        const BindingFlags kOddAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). OddDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool OddTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void OddDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool OddHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void OddDoneFn(Sim actor, float x);
        delegate void OddVoidFn();
        static readonly Type sOddInfo = typeof(RewardsManager.OccupationRewardInfo);
        static readonly Type sOddHelper = sOddInfo.GetNestedType("OccupationRewardInfoHelper", kOddAll);
        static readonly MethodInfo sOddComplete = sOddInfo.GetMethod("CallbackOnCompletion", kOddAll);
        static readonly FieldInfo sOddDesc = typeof(AgingState).GetField("SimDescription", kOddAll);
        static readonly FieldInfo sOddList = typeof(School).GetField("sGraduatingSims", kOddAll);
        static readonly FieldInfo sOddHold = typeof(School).GetField("kHourToHoldGraduation", kOddAll);
        static readonly MethodInfo sOddStart = typeof(School).GetMethod("StartGraduationCallback", kOddAll);
        static readonly MethodInfo sOddBest = typeof(School).GetMethod("CalculateValedictorianAndRewards", kOddAll);

        static void ApplySmallTowns()
        {
            if (ShortcutOn("nocityhallreward"))
            {
                if (OddHave("nocityhallreward", sOddComplete, "OccupationRewardInfo.CallbackOnCompletion")
                    && OddHave("nocityhallreward", sOddHelper, "OccupationRewardInfoHelper"))
                {
                    Patch(sOddInfo, "Deliver", new Type[] { typeof(Sim) }, typeof(OddDeliverHook), "DeliverHook", "DeliverOrig");
                    Patch(sOddHelper, "StartCelebration", Type.EmptyTypes, typeof(OddCelebrateHook), "CelebrateHook", "CelebrateOrig");
                }
            }
            if (ShortcutOn("noschoolgraduate"))
            {
                if (OddHave("noschoolgraduate", sOddDesc, "AgingState.SimDescription") && OddHave("noschoolgraduate", sOddList, "School.sGraduatingSims") && OddHave("noschoolgraduate", sOddHold, "School.kHourToHoldGraduation")
                    && OddHave("noschoolgraduate", sOddStart, "School.StartGraduationCallback") && OddHave("noschoolgraduate", sOddBest, "School.CalculateValedictorianAndRewards"))
                {
                    Patch(typeof(AgingManager), "CommonDayPassedUpdates", new Type[] { typeof(AgingState), typeof(List<AgingState>), typeof(bool).MakeByRefType(), typeof(bool) }, typeof(OddDayHook), "DayHook", "DayOrig");
                    Patch(typeof(School), "ShowGraduationMessageCallback", Type.EmptyTypes, typeof(OddMessageHook), "MessageHook", "MessageOrig");
                }
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Give the reward now? Only for a Sim who still has a job (the text needs it), and only when EA's lookup finds no city hall.
        internal static bool OddGive(int cityHalls, bool hasJob) { return cityHalls == 0 && hasJob; }

        // Graduate after all? EA keeps the school a Sim aged out of until the diploma is made, so that record says both: he went
        // to school, and he has no diploma. Boarding school makes its own diploma. On a trip it waits until he is home.
        internal static bool OddDue(bool noSchool, bool record, bool boarding, bool away) { return noSchool && record && !boarding && !away; }

        // ---- nocityhallreward ---------------------------------------------------------------------------------------------

        // The end of EA's own pick-up and ceremony: the reward into the inventory and the notice of the profession. EA has a
        // branch for "no city hall" there.
        static bool OddRewardNow(object info, Sim actor)
        {
            if (info == null || actor == null || actor.HasBeenDestroyed) return false;
            if (!OddGive(RabbitHole.GetRabbitHolesOfType(RabbitHoleType.CityHall).Count, actor.Occupation != null)) return false;
            if (!OddTry("nocityhallreward", kOddReward)) return false;
            try
            {
                ((OddDoneFn)Bind(typeof(OddDoneFn), info, sOddComplete))(actor, 0f);
                PatchCounters()[kOddReward + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOddReward + 2]++; }
            return true;
        }

        public class OddDeliverHook
        {
            public void DeliverHook(Sim actor)
            {
                if (!OddRewardNow(this, actor)) DeliverOrig(actor);
            }
            public void DeliverOrig(Sim actor) { }
        }

        // The day of the ceremony: the city hall can be gone since the ceremony was planned.
        public class OddCelebrateHook
        {
            public void CelebrateHook()
            {
                object me = this;
                if (!OddRewardNow(sOddHelper.GetField("Reward").GetValue(me), sOddHelper.GetField("Sim").GetValue(me) as Sim)) CelebrateOrig();
            }
            public void CelebrateOrig() { }
        }

        // ---- noschoolgraduate ---------------------------------------------------------------------------------------------

        static bool OddAway() { return GameUtils.IsOnVacation() || GameUtils.IsUniversityWorld() || GameUtils.IsFutureWorld(); }

        static bool OddOwed(SimDescription d, bool noSchool)
        {
            return d != null && noSchool && d.IsHuman && d.YoungAdultOrAbove && (d.DeathStyle == SimDescription.DeathType.None || d.IsPlayableGhost)
                && OddDue(true, d.CareerManager != null && d.CareerManager.GraduatedSchool != null,
                    d.IsEnrolledInBoardingSchool() || BoardingSchool.DidSimGraduate(d, BoardingSchool.BoardingSchoolTypes.None, false), OddAway());
        }

        // EA's graduation of a Sim nobody plays: no ceremony; the diploma comes with SetDefaultGraduatedStateIfNeccessary, now or
        // when the Sim is next in the world.
        static void OddSilent(SimDescription d)
        {
            d.GraduationType = GraduationType.Graduate;
            if (d.CreatedSim != null) d.CreatedSim.SetDefaultGraduatedStateIfNeccessary();
        }

        public class OddDayHook
        {
            public void DayHook(AgingState state, List<AgingState> list, ref bool silent, bool noSchools)
            {
                DayOrig(state, list, ref silent, noSchools);
                try
                {
                    SimDescription d = sOddDesc.GetValue(state) as SimDescription;
                    if (!OddOwed(d, d != null && d.GraduationType == GraduationType.NoSchool)) return;
                    IDictionary going = sOddList.GetValue(null) as IDictionary;
                    if (going != null && going.Contains(d)) return;  // EA's Add would throw
                    if (!OddTry("noschoolgraduate", kOddSchool)) return;
                    if (d.CreatedSim != null && d.CreatedSim.IsSelectable && d.Household != null)
                    {
                        // The type stays NoSchool until EA's ceremony sets it, so a graduation that is interrupted comes again.
                        School.GraduateSim(d);
                        going = sOddList.GetValue(null) as IDictionary;
                        OddDone(going != null && going.Contains(d), kOddSchool);
                    }
                    else
                    {
                        OddSilent(d);
                        OddDone(School.HasGraduated(d), kOddSchool);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOddSchool + 2]++; }
            }
            public void DayOrig(AgingState state, List<AgingState> list, ref bool silent, bool noSchools) { }
        }

        // The morning of the graduation. EA asks for a school once more and drops everybody when there is none. Here only the
        // Sims without a record are dropped; the others go on as in EA's method with a school (city hall, or in place without one).
        public class OddMessageHook
        {
            public static void MessageHook()
            {
                bool done = false;
                try { done = OddMessage(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOddSchool + 2]++; }
                if (!done) MessageOrig();
            }
            public static void MessageOrig() { }
        }

        static bool OddMessage()
        {
            IDictionary going = sOddList.GetValue(null) as IDictionary;
            if (going == null || Sims3.Gameplay.Queries.CountObjects<ISchoolRabbitHole>() != 0) return false;
            List<SimDescription> all = new List<SimDescription>(), stay = new List<SimDescription>();
            foreach (object o in going.Keys) all.Add((SimDescription)o);
            Sim shown = null;
            foreach (SimDescription d in all)
            {
                if (!OddOwed(d, true)) continue;
                stay.Add(d);
                if (shown == null && d.CreatedSim != null && d.CreatedSim.IsSelectable) shown = d.CreatedSim;
            }
            if (stay.Count == 0 || !OddTry("noschoolgraduate", kOddSchool)) return false;
            foreach (SimDescription d in all)
            {
                if (stay.Contains(d)) continue;
                d.GraduationType = GraduationType.NoSchool;
                going.Remove(d);
            }
            if (shown == null)
            {
                foreach (SimDescription d in stay) OddSilent(d);
                sOddList.SetValue(null, null);
            }
            else
            {
                shown.ShowTNSIfSelectable(TNSNames.GraduationWarning, null, shown, shown);
                float hours = Convert.ToSingle(sOddHold.GetValue(null)) - SimClock.HoursPassedOfDay;
                AlarmManager.Global.AddAlarm(hours, TimeUnit.Hours, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), null, sOddStart), "Force graduation", AlarmType.AlwaysPersisted, null);
                ((OddVoidFn)Bind(typeof(OddVoidFn), null, sOddBest))();
            }
            PatchCounters()[kOddSchool + 1]++;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three bugs of the game about special days and packs (docs/12743). All on by default; would / done / errors in the first three slots of ten.
    //   promsitter      [124500-124502] a babysitter on duty is not sent to the prom and is not on the limousine's list
    //   tripsnow        [124510-124512] a field trip that falls on a snow day or a holiday waits for the next school morning
    //   guestfuturefood [124520-124522] guests in the present bring no dish of the food synthesizer
    // None of the hooked methods is hooked by promdatenull or fieldtripempty: both go through EA's order to the Sim and EA's alarm, which are looked at here.
    public static partial class Fixes
    {
        const int kPkdProm = 124500, kPkdTrip = 124510, kPkdFood = 124520;
        const BindingFlags kPkdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sPkdList = typeof(School).GetField("sFieldTripSimDescription", kPkdAll), sPkdAlarm = typeof(School).GetField("sFieldTripAlarm", kPkdAll);

        static void ApplyPackDays()
        {
            Patch(typeof(Situation), "ForceSituationSpecificInteraction", new Type[] { typeof(IGameObject), typeof(Sim), typeof(InteractionDefinition), typeof(Callback), typeof(Callback), typeof(Callback) },
                typeof(PkdOrderHook), "ForceHook", "ForceOrig");
            Patch(typeof(PromSituation), "GetSimsRequiringCarpool", new Type[] { typeof(Lot), typeof(Lot), typeof(bool) }, typeof(PkdLimoHook), "RideHook", "RideOrig");
            if (sPkdList == null || sPkdAlarm == null) AppliedLog().Add("tripsnow: not found: School.sFieldTripSimDescription / sFieldTripAlarm");
            else Patch(typeof(School), "RegularWorkDayStartAlarmHandler", Type.EmptyTypes, typeof(PkdSchoolHook), "StartHook", "StartOrig");
            Patch(typeof(Recipe), "GetListOfKnownGroupMeals", new Type[] { typeof(Sim), typeof(int) }, typeof(PkdFoodHook), "MealsHook", "MealsOrig");
        }

        static void PkdError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 3) DiagLine(sw + " error: " + e.GetType().Name + " " + e.Message);
        }

        // ---- promsitter. EA's loop (and promdatenull's) sends every teen of the town, also the babysitter who is looking after the toddler.

        // Is this Sim at work for a service? FakeMetaAutonomy only lets townspeople stroll: no work.
        static bool PkdOnDuty(Sim s)
        {
            if (s == null || s.SimDescription == null || s.IsSelectable) return false;
            if (s.Service != null) return s.Service.ServiceType != ServiceType.FakeMetaAutonomy;
            ServiceSituation job = ServiceSituation.FindServiceSituationInvolving(s);
            return job != null && !(job is FakeMetaAutonomySituation);
        }

        // true = this order to go to the prom is left out
        static bool PkdStays(Sim s, InteractionDefinition i)
        {
            try
            {
                if (i != PromSituation.GoToProm.Singleton || !PkdOnDuty(s)) return false;
                bool on = ShortcutOn("promsitter");
                PatchCounters()[on ? kPkdProm + 1 : kPkdProm]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PkdError("promsitter", kPkdProm, e); return false; }
        }

        public class PkdOrderHook
        {
            public InteractionInstance ForceHook(IGameObject x, Sim s, InteractionDefinition i, Callback started, Callback done, Callback failed)
            {
                if (PkdStays(s, i)) return null;  // both callers in PromSituation ignore the answer
                return ForceOrig(x, s, i, started, done, failed);
            }
            public InteractionInstance ForceOrig(IGameObject x, Sim s, InteractionDefinition i, Callback started, Callback done, Callback failed) { return null; }  // Situation.ForceSituationSpecificInteraction
        }

        static List<Sim> PkdRiders(List<Sim> all)
        {
            try
            {
                if (all == null || !all.Exists(PkdOnDuty)) return all;
                if (!ShortcutOn("promsitter")) { PatchCounters()[kPkdProm]++; return all; }
                List<Sim> rest = new List<Sim>();
                foreach (Sim s in all) if (!PkdOnDuty(s)) rest.Add(s);
                PatchCounters()[kPkdProm + 1]++;
                return rest;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PkdError("promsitter", kPkdProm, e); return all; }
        }

        public class PkdLimoHook
        {
            public static List<Sim> RideHook(Lot start, Lot destination, bool checkCurrentLot) { return PkdRiders(RideOrig(start, destination, checkCurrentLot)); }
            public static List<Sim> RideOrig(Lot start, Lot destination, bool checkCurrentLot) { return null; }  // PromSituation.GetSimsRequiringCarpool
        }

        // ---- tripsnow. When school starts, EA sets the alarm for the allowed trip without a look at the snow day. Half an hour later the trip finds the children neither at
        // school nor on the way, says that they missed it, and is forgotten. Without the alarm the saved list simply waits: the next school start sets the alarm again.

        // No school today for anyone on the list. false when nobody on it is a pupil in town any more, or one goes to school all the same: then EA goes on as before.
        static bool PkdNoSchool(List<SimDescription> l)
        {
            bool any = false, holiday = HolidayManager.Instance != null && HolidayManager.Instance.IsThisDayAHoliday(SimClock.CurrentTime());
            foreach (SimDescription d in l)
            {
                School s = d == null || d.CreatedSim == null ? null : d.CreatedSim.School;
                if (s == null) continue;
                if (!holiday && !s.IsSnowDay || s.IsAtWork || s.IsSimGoingToWork()) return false;
                any = true;
            }
            return any;
        }

        static bool PkdArmed() { return (AlarmHandle)sPkdAlarm.GetValue(null) != AlarmHandle.kInvalidHandle; }

        static void PkdAfterStart()
        {
            try
            {
                List<SimDescription> l = (List<SimDescription>)sPkdList.GetValue(null);
                if (l == null || l.Count == 0 || !PkdArmed() || !PkdNoSchool(l)) return;
                if (!ShortcutOn("tripsnow")) { PatchCounters()[kPkdTrip]++; return; }
                AlarmManager.Global.RemoveAlarm((AlarmHandle)sPkdAlarm.GetValue(null));
                sPkdAlarm.SetValue(null, AlarmHandle.kInvalidHandle);
                PatchCounters()[kPkdTrip + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PkdError("tripsnow", kPkdTrip, e); }
        }

        public class PkdSchoolHook
        {
            public void StartHook()
            {
                bool before = PkdArmed();
                StartOrig();
                if (!before) PkdAfterStart();
            }
            public void StartOrig() { }  // School.RegularWorkDayStartAlarmHandler
        }

        // ---- guestfuturefood. EA asks for the group size and the level only. The four dishes of the food synthesizer have level 0, so everybody "knows" them.

        static bool PkdFuture(Recipe r) { return r != null && !r.Learnable && r.RequiredWorld == WorldName.FutureWorld; }

        // EA's list without the dishes of the synthesizer; EA's own when there are none or nothing would remain.
        static List<Recipe> PkdMeals(List<Recipe> all)
        {
            if (all == null || !all.Exists(PkdFuture)) return all;
            List<Recipe> rest = new List<Recipe>();
            foreach (Recipe r in all) if (!PkdFuture(r)) rest.Add(r);
            return rest.Count == 0 ? all : rest;
        }

        static List<Recipe> PkdAfterMeals(List<Recipe> all)
        {
            try
            {
                if (GameUtils.IsFutureWorld()) return all;
                List<Recipe> rest = PkdMeals(all);
                if (rest == all) return all;
                bool on = ShortcutOn("guestfuturefood");
                PatchCounters()[on ? kPkdFood + 1 : kPkdFood]++;
                return on ? rest : all;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PkdError("guestfuturefood", kPkdFood, e); return all; }
        }

        public class PkdFoodHook
        {
            public static List<Recipe> MealsHook(Sim sim, int defaultCookingSkill) { return PkdAfterMeals(MealsOrig(sim, defaultCookingSkill)); }
            public static List<Recipe> MealsOrig(Sim sim, int defaultCookingSkill) { return null; }  // Recipe.GetListOfKnownGroupMeals
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of BirthdayNotice.cs (docs/12661). Real: the two calls of EA that start an age afresh, on a young adult made here. Forced: the notes "was told",
    // as if he had been told as a teen, young adult and adult. The messages themselves are modal windows and are not shown: EA shows one only when the note
    // for the age is missing, so the note is read.
    // "alarms": a loose teen with the four alarms of a birthday and a graduation set (far off, they call nothing) eats ambrosia. "trip": the merge of the way home, on two loose
    // Sims: an adult at home and the young adult he became abroad. "clean" some seconds later takes the Sim away. Test game only, never saved.
    public static partial class Fixes
    {
        const CASAgeGenderFlags kBdnTold = CASAgeGenderFlags.Teen | CASAgeGenderFlags.YoungAdult | CASAgeGenderFlags.Adult;
        static readonly List<Sim> sBdnSims = new List<Sim>();
        static readonly List<SimDescription> sBdnLoose = new List<SimDescription>();

        static void BdnTell(AgingState s, SimDescription d)
        {
            sBdnToday.SetValue(s, kBdnTold);
            sBdnSoon.SetValue(s, kBdnTold);
            d.AgingYearsSinceLastAgeTransition = 2f;
        }

        // The ages both notes name; "mixed" when the two differ.
        static string BdnTold(AgingState s)
        {
            uint a = BdnGiven(sBdnToday, s);
            if (a != BdnGiven(sBdnSoon, s)) return "mixed";
            return a == (uint)kBdnTold ? "all three" : a == (uint)CASAgeGenderFlags.Teen ? "teen only" : a.ToString();
        }

        static string BdnForce()
        {
            Sim me = Sim.ActiveActor;
            int hooks = EpSwapCount(typeof(BdnDownHook)) + EpSwapCount(typeof(BdnResetHook)) + EpSwapCount(typeof(BdnHomeHook));
            if (me == null || PizzaDelivery.Instance == null || hooks != 3) return "selected Sim " + (me != null) + ", service " + (PizzaDelivery.Instance != null) + ", hooks " + hooks + " of 3; verdict: SETUP";
            SimDescription d = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            Sim sim = d == null ? null : PizzaDelivery.Instance.CreateNpcSim(d, me.Position);
            if (sim == null) return "no Sim could be made; verdict: SETUP";
            sBdnSims.Add(sim);
            sim.Autonomy.IncrementAutonomyDisabled();
            AgingState s = d.AgingState;
            if (s == null || !d.YoungAdult || sim.IsSelectable) return "aging state " + (s != null) + ", age " + d.Age + ", selectable " + sim.IsSelectable + "; verdict: SETUP";

            BdnTell(s, d);
            s.ExtendAgingState(1f);
            string longer = BdnTold(s);  // the same age goes on: nothing may change
            BdnTell(s, d);
            s.AgeTransitionCompleted(null, true, true);
            string younger = BdnTold(s);
            bool afresh = d.AgingYearsSinceLastAgeTransition == 0f;
            BdnTell(s, d);
            s.ResetAndExtendAgingStage(0.5f);
            string ambrosia = BdnTold(s);
            afresh = afresh && d.AgingYearsSinceLastAgeTransition < 0f;
            return "told as teen, young adult and adult; age starts afresh " + afresh + "; noted after a day more: " + longer + ", after Young Again: " + younger + ", after ambrosia: " + ambrosia
                + "; verdict: " + (!afresh || longer != "all three" ? "WRONG" : younger == "all three" && ambrosia == "all three" ? "BROKEN" : younger == "teen only" && ambrosia == "teen only" ? "FIXED" : "WRONG");
        }

        static SimDescription BdnLoose(CASAgeGenderFlags age)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            AgingManager.Singleton.AddSimDescription(d);
            sBdnLoose.Add(d);
            return d;
        }

        static void BdnNothing() { }

        static void BdnArm(AgingState s, SimDescription d, FieldInfo[] all, AlarmHandle[] made)
        {
            for (int i = 0; i < all.Length; i++)
            {
                made[i] = AlarmManager.Global.AddAlarm(20f, TimeUnit.Hours, BdnNothing, "birthdaynotice check", AlarmType.DeleteOnReset, d);
                all[i].SetValue(s, made[i]);
            }
            sBdnGraduation.SetValue(s, true);
        }

        static string BdnAlarmStep()
        {
            SimDescription d = BdnLoose(CASAgeGenderFlags.Teen);
            AgingState s = d.AgingState;
            if (EpSwapCount(typeof(BdnResetHook)) != 1 || s == null || !d.Teen) return "hook " + EpSwapCount(typeof(BdnResetHook)) + ", aging state " + (s != null) + ", age " + d.Age + "; verdict: SETUP";
            FieldInfo[] all = { sBdnBirthday, sBdnNews[0], sBdnNews[1], sBdnNews[2] };
            AlarmHandle[] made = new AlarmHandle[all.Length];
            // Our step alone first: a core mod may cancel these alarms in EA's method itself (simler90's does), then the second part cannot show our part.
            BdnArm(s, d, all, made);
            BdnFresh(s);
            int alone = BdnAlarms(s);
            for (int i = 0; i < all.Length; i++) AlarmManager.Global.RemoveAlarm(made[i]);
            BdnArm(s, d, all, made);
            int before = BdnAlarms(s), running = 0;
            s.ResetAndExtendAgingStage(0.5f);
            int after = BdnAlarms(s);
            bool told = (bool)sBdnGraduation.GetValue(s);
            for (int i = 0; i < all.Length; i++)
            {
                if (AlarmManager.Global.GetTimeLeft(made[i], TimeUnit.Hours) > 0f) running++;
                AlarmManager.Global.RemoveAlarm(made[i]);
                all[i].SetValue(s, AlarmHandle.kInvalidHandle);
            }
            bool core = after == 0 && running == 0 && told;  // EA leaves all four, a core mod may stop them; the graduation note stays with both
            return "alarms set " + before + "; left by our step alone " + alone + "; after ambrosia: noted " + after + ", running " + running + ", graduation told " + told
                + "; verdict: " + (before != 4 ? "SETUP" : alone == 4 && ((after == 4 && running == 4 && told) || core) ? "BROKEN" : alone == 0 && after == 0 && running == 0 && !told ? "FIXED" : "WRONG");
        }

        // The notes at home after EA's merge with the Sim who comes back.
        static string BdnReturn(CASAgeGenderFlags ageBack, float yearsBack, out bool merged)
        {
            SimDescription home = BdnLoose(CASAgeGenderFlags.Adult), back = BdnLoose(ageBack);
            BdnTell(home.AgingState, home);
            back.AgingYearsSinceLastAgeTransition = yearsBack;
            home.MergeTravelInformation(back);
            merged = home.Age == ageBack && home.AgingYearsSinceLastAgeTransition == yearsBack;
            return BdnTold(home.AgingState);
        }

        static string BdnTrip()
        {
            if (EpSwapCount(typeof(BdnHomeHook)) != 1) return "hook " + EpSwapCount(typeof(BdnHomeHook)) + "; verdict: SETUP";
            bool young, meal;
            string potion = BdnReturn(CASAgeGenderFlags.YoungAdult, 0f, out young);
            string same = BdnReturn(CASAgeGenderFlags.Adult, 2f - AgingManager.Singleton.SimDaysToAgingYears(1f), out meal);
            return "merged " + (young && meal) + "; noted at home after Young Again abroad: " + potion + ", after a good meal abroad: " + same
                + "; verdict: " + (!young || !meal ? "SETUP" : same != "all three" ? "WRONG" : potion == "all three" ? "BROKEN" : potion == "teen only" ? "FIXED" : "WRONG");
        }

        static string BdnClean()
        {
            int n = 0;
            foreach (SimDescription d in sBdnLoose)
            {
                AgingManager.Singleton.RemoveSimDescription(d);
                d.DisposeTravelImportedSimDesc();  // no more than EA does with the Sim who came back: the two share parts after the merge
                n++;
            }
            sBdnLoose.Clear();
            foreach (Sim s in sBdnSims)
            {
                if (s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d != null) d.Dispose();
                n++;
            }
            sBdnSims.Clear();
            return "Sims taken away " + n;
        }

        public static object BirthdayNoticeCheck(string what) { return FelCheck("birthdaynotice", what, kBdn, delegate(string w) { return w == "clean" ? BdnClean() : w == "alarms" ? BdnAlarmStep() : w == "trip" ? BdnTrip() : BdnForce(); }); }
    }
}

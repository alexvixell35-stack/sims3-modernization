using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // Harness check of MakeoverBirthday.cs (docs/12657). Real: the birthday alarm's own method for a townsperson, and what EA does then (his "go home and age"
    // situation). Forced: the selected Sim is a stylist with one makeover in the list for the length of the call (stand-ins, no alarms), and the birthday of the townsperson is due for as long. Nobody ages: the
    // situation is ended in the same step.
    public static partial class Fixes
    {
        static bool MkbFits(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || !s.IsNPC || s.IsInActiveHousehold || !s.IsHuman || s.LotHome == null || s.LotCurrent == LotManager.ActiveLot || s.SimInRabbitHolePosture) return false;
            if (AgingManager.Singleton.GetCurrentAgingStageLength(s.SimDescription) == float.MaxValue) return false;  // never has a birthday
            if (s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.TeenOrBelow || s.SimDescription.AgingState == null || s.BuffManager.HasTransformBuff()) return false;
            foreach (Situation x in s.Autonomy.SituationComponent.Situations) if (x is AgeUpNpcSituation || !x.CanSimAgeUp(s)) return false;
            return true;
        }

        // The birthday alarm rings: does EA send him home to age? Ended at once.
        static bool MkbRings(Sim s)
        {
            LvdCall(s.SimDescription.AgingState, typeof(AgingState), "AgeTransitionWithoutCakeCallback");
            AgeUpNpcSituation a = s.GetSituationOfType<AgeUpNpcSituation>();
            if (a != null) a.Exit();
            return a != null;
        }

        static string MkbForce(Sim me)
        {
            if (AgingManager.Singleton == null) return "no aging manager; verdict: SETUP";
            Sim client = null;
            foreach (Household h in Household.sHouseholdList)
            {
                foreach (SimDescription d in h.SimDescriptions) if (MkbFits(d.CreatedSim)) { client = d.CreatedSim; break; }
                if (client != null) break;
            }
            bool busy = (bool)typeof(AgeUp).GetField("ActiveAgingInteraction", kAnyAll).GetValue(null);
            if (client == null || busy || me.LotHome == null) return "townsperson " + (client != null) + ", home " + (me.LotHome != null) + ", another birthday " + busy + "; verdict: SETUP";
            FieldInfo aging = typeof(AgingManager).GetField("mEnabled", kInstAll);
            object was = sLvdJob.GetValue(me.CareerManager), on = aging.GetValue(AgingManager.Singleton);
            object job = FormatterServices.GetUninitializedObject(typeof(Stylist.Makeover)), stylist = FormatterServices.GetUninitializedObject(typeof(Stylist));
            LvdSet(job, typeof(Stylist.Makeover), "mMakeoverTarget", client);
            ((Stylist)stylist).OwnerDescription = me.SimDescription;
            Dictionary<Lot, Job> jobs = new Dictionary<Lot, Job>();
            jobs[me.LotHome] = (Job)job;
            LvdSet(stylist, typeof(Occupation), "mJobs", jobs);
            bool during, after;
            // his birthday is due for the length of the call: the alarm rings only for a Sim at the end of his stage
            SimDescription d0 = client.SimDescription;
            float years = d0.AgingYearsSinceLastAgeTransition;
            sLvdJob.SetValue(me.CareerManager, stylist);
            aging.SetValue(AgingManager.Singleton, true);
            try
            {
                d0.AgingYearsSinceLastAgeTransition = Math.Max(years, AgingManager.Singleton.GetCurrentAgingStageLength(d0));
                during = MkbRings(client);
                jobs.Clear();
                after = MkbRings(client);
            }
            finally
            {
                d0.AgingYearsSinceLastAgeTransition = years;
                sLvdJob.SetValue(me.CareerManager, was);
                aging.SetValue(AgingManager.Singleton, on);
            }
            return "the birthday of a townsperson begins while he is the client of a makeover: " + during + ", after the job: " + after + "; verdict: " + (!after ? "WRONG" : during ? "BROKEN" : "FIXED");
        }

        public static object MakeoverBirthdayCheck(string what) { return LvdCheck("makeoverbirthday", what, kMkb, MkbForce); }
    }
}

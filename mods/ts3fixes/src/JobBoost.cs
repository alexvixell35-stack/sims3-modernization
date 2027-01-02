using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.TuningValues;

namespace Ts3Fixes
{
    // docs/2317 jobboost: the Liquid Job Booster (moodlet Jobtastic) replaces a Sim's work performance by the full rate of a level 10 job, which is the lowest full rate of a career, and drops every bonus.
    //   Whoever works well gains less with the elixir than without.
    // Here it gives the full rate of the Sim's own level, and the bonuses stay.
    public static partial class Fixes
    {
        static FieldInfo sJbsShared, sJbsDegree;

        static void ApplyJobBoost()
        {
            sJbsShared = typeof(Career).GetField("SharedData", BindingFlags.Instance | BindingFlags.NonPublic);
            sJbsDegree = typeof(Career).GetField("mBonusPerformanceFromDegreePerHour", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sJbsShared == null || sJbsDegree == null) { AppliedLog().Add("jobboost: a field was not found"); return; }
            Patch(typeof(Career), "UpdatePerformance", new Type[] { typeof(float) }, typeof(JobBoostHook), "UpdateHook", "UpdateOrig");
        }

        static void JbsAfter(Career job)
        {
            Sim s = job.OwnerDescription == null ? null : job.OwnerDescription.CreatedSim;
            // the rate below is only ever set by the elixir or by a full rate at level 10; missed work is negative, time off is 0
            if (s == null || job.LastPerfChange <= 0f || job.LastPerfChange != ((Career.CareerSharedData)sJbsShared.GetValue(job)).MaxPerfFlowPerHourMaxLevel || !s.BuffManager.HasElement(BuffNames.Jobtastic)
                || s.TraitManager.HasElement(TraitNames.EfficientChip) || !ShortcutOn("jobboost")) return;
            float rate = job.MaxPerfFlowPerHour;
            if (job.IsSpecialWorkTime || !job.ShouldBeAtWork()) rate = Math.Max(rate, job.OvertimePerfPerHour);
            rate += job.PerformanceBonusPerHour + (float)sJbsDegree.GetValue(job);
            if (s.TraitManager.HasElement(TraitNames.MultiTasker)) rate += TraitTuning.MultiTaskerWorkPerformanceAdd;
            if (s.BuffManager.HasElement(BuffNames.MeditativeFocus)) rate += Sims3.Gameplay.Skills.MartialArts.kMeditativeFocusCareerPerformanceModifier;
            if (rate > job.LastPerfChange) job.LastPerfChange = rate;   // the elixir never costs anything
        }

        public class JobBoostHook
        {
            public void UpdateHook(float hoursPassed)
            {
                UpdateOrig(hoursPassed);
                object o = this;
                JbsAfter((Career)o);
            }

            public void UpdateOrig(float hoursPassed) { }   // receives EA's body
        }
    }
}

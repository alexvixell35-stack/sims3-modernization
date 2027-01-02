using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // job_boost_force (docs/2317, ts3fixes JobBoost.cs), a household Sim gets a job in Medicine, Business and the Military in turn and counts as at work.
    //   EA's own update says what an hour brings: at the best mood and effort with and without the elixir, and at the worst with it. The old job does not come back: for a scratch save.
    public static partial class Handlers
    {
        static void RegisterForceJobBoost()
        {
            Dispatcher.Register("job_boost_force", JobBoostForce);
        }

        static object JobBoostForce(Args a)
        {
            RequireLive();
            Sim s = null;
            foreach (Sim x in Household.ActiveHousehold.Sims) if (x.IsHuman && x.SimDescription.YoungAdultOrAbove && !x.SimDescription.Elder) { s = x; break; }
            if (s == null) throw new Exception("no grown-up in the household");
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo at = typeof(Occupation).GetField("mIsAtWork", any), special = typeof(Occupation).GetField("mIsSpecialWorkTime", any);
            string line = "jobboost: " + s.FullName + " at " + SimClock.HoursPassedOfDay.ToString("0.0") + " " + SimClock.CurrentDayOfWeek;
            bool less = false, ran = false;
            foreach (OccupationNames name in new OccupationNames[] { OccupationNames.Medical, OccupationNames.Business, OccupationNames.Military })
            {
                Career known = CareerManager.GetStaticCareer(name);
                if (known == null || known.Locations.Count == 0) { line += "; " + name + " not in this town"; continue; }
                AcquireOccupationParameters p = new AcquireOccupationParameters(known.Locations[0], false, true);
                p.CharacterImportRequest = false;
                p.ForceAutomaticChange = true;   // no question about leaving the old job
                if (!s.AcquireOccupation(p)) { line += "; " + name + " refused"; continue; }
                Career job = s.Occupation as Career;
                if (job == null) { line += "; " + name + " is no ordinary job"; continue; }
                object was = at.GetValue(job), wasSpecial = special.GetValue(job);
                at.SetValue(job, true);
                special.SetValue(job, true);   // EA's own flag: any hour counts as work
                job.PerformanceBonusPerHour = 5f;   // the tone Work Hard
                float none = JbfHour(job, 3f), best, worst;
                s.BuffManager.AddElement(BuffNames.Jobtastic, Origin.None);
                try { best = JbfHour(job, 3f); worst = JbfHour(job, -3f); }
                finally { s.BuffManager.RemoveElement(BuffNames.Jobtastic); at.SetValue(job, was); special.SetValue(job, wasSpecial); job.PerformanceBonusPerHour = 0f; }
                ran = true;
                if (best < none - 0.01f) less = true;
                line += "; " + name + " level " + job.Level + " (" + job.StartTime + " to " + job.FinishTime + ", now " + (job.ShouldBeAtWork() ? "working" : "free") + "): works well " + none + ", with the elixir " + best + ", works badly with the elixir " + worst;
            }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["line"] = line;
            r["verdict"] = !ran ? "verdict: NOT RUN" : less ? "verdict: BROKEN" : "verdict: FIXED";
            return r;
        }

        static float JbfHour(Career job, float metrics)
        {
            job.LastTimeCalculated = SimClock.CurrentTime();   // takes the average below instead of asking the metrics
            job.LastMetricAverageCalculated = metrics;
            job.UpdateCareer(0.02f);   // a minute of work
            return job.LastPerfChange;
        }
    }
}

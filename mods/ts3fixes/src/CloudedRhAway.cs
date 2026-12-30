using System;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Careers;

namespace Ts3Fixes
{
    // docs/376 sec. 11.1 + docs/370 sec. 77 kCloudedRhAway (default off; needs kCloudedRabbitHoleDeferredQuery): "clouded = away" for
    // rabbit-hole readers without a household plan. Such a reader gets EA's answer for a rabbit hole that does not exist (the query
    // returns the loaded ones only); no lot pages in for it.
    //   away sites: the sec. 69.4 query sites that still paged in and serve no household plan (RhAwaySites, sec. 77.2);
    //   mod walks: an unclassified caller outside the game's code (NRaas broad GetObjects<RabbitHole> etc., sec. 11.1 item 4);
    //   job lists: Career.FindClosestCareerLocation for a Sim outside household scope (NRaas StoryProgression FindJob, EA's
    //       townie job search) and a mod's direct Career.Locations read do not page in the rows that may host the career.
    // Household scope = IsPlayerSim / IsPlayerDesc (household, selected, selectable, unknown): their reads page in as before (the plan).
    public static partial class Fixes
    {
        static bool RhAwayOn() { return RhqOn() && Instantiator.kCloudedRhAway; }

        static bool sRhLocAwaySim;   // inside FindClosestCareerLocation for a Sim outside household scope (sim thread only)
        static int sRhLocAwayLogs;

        // RhLiveLocHook: true = this Career.Locations read does not page in (the caller sees the loaded locations: not there)
        static bool RhLocAway()
        {
            if (!RhAwayOn()) return false;
            string why = sRhLocAwaySim ? "npc job search" : null;
            if (why == null)
            {
                string site = RhqCaller();
                if (!CloudedRhQueryCore.IsModSite(site)) return false;
                why = "mod " + site;
            }
            RhqNote(CloudedRhQueryCore.kAway, "job list " + why, 0);
            if (sRhLocAwayLogs++ < 10) CbDiag("cloudedborn: rhaway job list why=" + why);
            return true;
        }

        static bool RhAwayPlayer(SimDescription d)
        {
            try { return d == null || (d.CreatedSim != null ? IsPlayerSim(d.CreatedSim) : IsPlayerDesc(d)); }
            catch (Exception) { return true; }
        }

        public static class RhAwayHooks
        {
            public static CareerLocation FindHook(SimDescription s, OccupationNames careerName)
            {
                bool was = sRhLocAwaySim;
                if (!was && sRhAnyOut && RhAwayOn() && !RhAwayPlayer(s)) sRhLocAwaySim = true;
                try { return FindOrig(s, careerName); }
                finally { sRhLocAwaySim = was; }
            }
            public static CareerLocation FindOrig(SimDescription s, OccupationNames careerName) { return null; }
        }

        // sec. 77.2: EA query sites with no household plan (each verified NPC / world only; not-there is EA's own answer when that
        // rabbit hole does not exist). Every other site still pages in.
        static readonly string[] RhAwaySites = {
            "Sims3.Gameplay.Abstracts.RabbitHole.NukeZombieRabbitHoles",          // no caller in the game DLLs or the local NRaas sources
            "Sims3.Gameplay.Actors.Sim+NPCUseHoverTrain+Definition.Test",       // autonomous, not selectable only; < 2 stations = EA's false
            "Sims3.Gameplay.Actors.Sim+NPCUseHoverTrain.Run",                   // same gate; < 2 stations = EA's return false
            "Sims3.Gameplay.Situations.ImprovedProtestSituation.ScheduleTodaysprotest",   // daily alarm, protester not selectable; no City Hall = parks only
        };

        // harness op rhaway: away answers so far + every household-scope ProSports career (bound = its stadium in and bound: the plan holds)
        static string RhAwayStats()
        {
            int ps = 0, bound = 0;
            try
            {
                foreach (SimDescription d in Household.EverySimDescription())
                {
                    if (!RhAwayPlayer(d) || d.CareerManager == null || !(d.CareerManager.Occupation is ProSports)) continue;
                    ps++;
                    if (((Career)d.CareerManager.Occupation).CareerLoc != null) bound++;
                }
            }
            catch (Exception x) { return "cloudedborn: rhaway threw " + x.GetType().Name; }
            string s = "cloudedborn: rhaway on " + RhAwayOn() + " sites " + RhAwaySites.Length + " away " + sRhqClass[CloudedRhQueryCore.kAway * 2]
                + " rhout " + sRhAnyOut + " prosports " + ps + " bound " + bound;
            DiagLine(s);
            return s;
        }

        // harness op prosports-join: the active Sim joins Professional Sports at its closest stadium through EA's own path (a household
        // job search: the stadium pages in if it is out, the plan). AcquireOccupation can yield (leave-job prompt, stadium page-in), so a
        // plain reflect_call threw NotSupportedException "yield in a non-yielding context" (clouded-integ-1205c): the repro runs it with
        // reflect_call_async and reads the answer back with prosports-join-result.
        static string sRhAwayJoin = "cloudedborn: prosports join ok=False why=not run";
        static string RhAwayProSportsJoinResult() { return sRhAwayJoin; }
        static string RhAwayProSportsJoin()
        {
            sRhAwayJoin = "cloudedborn: prosports join ok=False why=running";
            return sRhAwayJoin = RhAwayProSportsJoinRun();
        }
        static string RhAwayProSportsJoinRun()
        {
            try
            {
                Sims3.Gameplay.Actors.Sim s = Sims3.Gameplay.Actors.Sim.ActiveActor;
                if (s == null) return "cloudedborn: prosports join ok=False why=no active sim";
                CareerLocation loc = Career.FindClosestCareerLocation(s, OccupationNames.ProfessionalSports);
                if (loc == null) return "cloudedborn: prosports join ok=False why=no stadium";
                AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, false);
                p.ForceAutomaticChange = true;   // harness join: no leave-old-job yes/no dialog
                CkNotePicks(sCbPickSeen);   // the job it leaves: its EA boss / coworker picks stay out of the careers compare
                bool ok = s.AcquireOccupation(p);
                Career c = s.SimDescription.CareerManager.Occupation as Career;
                return "cloudedborn: prosports join ok=" + ok + " bound=" + (c is ProSports && c.CareerLoc != null);
            }
            catch (Exception x) { return "cloudedborn: prosports join ok=False why=" + x.GetType().Name; }
        }

        // Fixes.ApplyTuned. Until 2026-12-08 called from ApplyCloudedRabbitHoleLive (Apply), where kCloudedRhAway read its C#
        // default false: no site and no hook ever went in (tools/apply-tuning-gate.ts). Its sites share no key with
        // ApplyCloudedRhQuery's, so registering them after those changes no class.
        static void ApplyCloudedRhAwayTuned()
        {
            if (!Instantiator.kCloudedRhAway) return;
            foreach (string s in RhAwaySites) CloudedRhQueryCore.Site(s, CloudedRhQueryCore.kAway);
            bool ok = Patch(typeof(Career), "FindClosestCareerLocation", new Type[] { typeof(SimDescription), typeof(OccupationNames) }, typeof(RhAwayHooks), "FindHook", "FindOrig");
            TunedLog("kCloudedRhAway", ok, RhAwaySites.Length + " query sites + Career.FindClosestCareerLocation");
        }
    }
}

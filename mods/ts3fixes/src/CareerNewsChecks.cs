using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of CareerNews.cs (docs/11801). Read-only, except raidnotice "stage".
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RaidnoticeCheck(string what) { return CnwCheck("raidnotice", what, kCnwRaid); }
        public static object StrangernotesCheck(string what) { return CnwCheck("strangernotes", what, kCnwNote); }
        public static object SwdaycareemptyCheck(string what) { return CnwCheck("swdaycareempty", what, kCnwCare); }

        delegate void CnwBasicFn(CareerLevel level);

        // One Sim without a body, one level below the topic, is promoted by EA's PromoteSim; then she gets a body by EA's Instantiate. All in one call, all taken away again.
        static string CnwStar(OccupationNames work, string branch, int level, string topic, ref int broken, ref int good)
        {
            string line = work + ": ";
            Sim near = Sim.ActiveActor;
            CareerLocation loc = Career.FindClosestCareerLocation(near, work);
            if (loc == null) return line + "no workplace in this town; ";
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = "Star"; d.LastName = "Cnwtest";
            Household home = Household.Create();
            try
            {
                home.SetName("Cnwtest");
                home.Add(d);
                AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, false);
                p.ForceAutomaticChange = true;  // no question to anybody
                p.CharacterImportRequest = false;
                Career job = d.AcquireOccupation(p) ? d.Occupation as Career : null;
                if (job == null) return line + "EA refused the job; ";
                CareerLevel before = null;
                foreach (Dictionary<int, CareerLevel> b in job.CareerLevels.Values)
                    foreach (CareerLevel l in b.Values)
                        if (l.Level == level - 1 && l.NextLevels.Count == 1 && (branch == null || l.BranchName == branch)) before = l;
                if (before == null) return line + "no level " + (level - 1) + "; ";
                // EA's SetLevelBasic, not the setter: that one is the virtual SetLevel, which wants the body for the rocker trait at level 7 already
                MethodInfo basic = typeof(Career).GetMethod("SetLevelBasic", kCnwAll);
                if (basic == null) return line + "no Career.SetLevelBasic; ";
                ((CnwBasicFn)Bind(typeof(CnwBasicFn), job, basic))(before);  // bind-ok: EA's protected non-virtual method, not hooked
                if (d.CreatedSim != null || d.TraitManager.HasElement(TraitNames.Rocker)) return line + "she has a body or the trait already; ";
                string error = "none";
                try { job.PromoteSim(); }
                catch (NullReferenceException) { error = "NullReferenceException"; }
                bool trait = branch == null || d.TraitManager.HasElement(TraitNames.Rocker), up = job.CurLevel.Level == level;
                // what a new world does to us: EA's tracker forgets the listener, then the world-loaded step runs
                bool owed = sCnwOwed.ContainsKey(d.SimDescriptionId);
                if (owed)
                {
                    if (sCnwBody == null) return line + "a topic is owed but nobody listens; ";
                    EventTracker.RemoveListener(sCnwBody);
                    CnwLoaded(null, null);
                }
                Sim s = d.Instantiate(near.Position);
                int topics = 0;
                if (s != null) foreach (ActiveTopic a in s.SocialComponent.ActiveTopics) if (a.Type == topic) topics++;
                line += "level " + before.Level + " then " + job.CurLevel.Level + ", error " + error + ", trait " + (branch == null ? "none due" : trait.ToString()) + ", topic owed over a world load " + owed + ", topic with the new body " + topics + "; ";
                if (up && error == "none" && trait && topics == 1) good++; else if (error != "none" && topics == 0) broken++;
                return line;
            }
            finally
            {
                sCnwOwed.Remove(d.SimDescriptionId);
                if (d.Occupation != null) d.Occupation.LeaveJob(false, Career.LeaveJobReason.kQuit);
                if (d.CreatedSim != null) d.CreatedSim.Destroy();
                d.Dispose();
                if (!home.HasBeenDestroyed) home.Destroy();
            }
        }

        static object CnwStage()
        {
            string line = "raidnotice stage (switch " + (ShortcutOn("raidnotice") ? "on" : "off") + "): ";
            try
            {
                int broken = 0, good = 0;
                line += CnwStar(OccupationNames.Music, "ElectricRock", Music.RockWorshipInteractionLevel, "Career Music", ref broken, ref good);
                line += CnwStar(OccupationNames.ProfessionalSports, null, ProSports.WorshipInteractionLevel, "Career Athletic", ref broken, ref good);
                line += "verdict: " + (good == 2 ? "FIXED" : broken == 2 ? "BROKEN" : broken + good < 2 ? "SETUP" : "WRONG");
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        // would / fixed / errors are three slots in a row
        static object CnwCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what == "stage" && sw == "raidnotice") return CnwStage();
            if (what != "run") return sw + " <run|result>";
            bool rows = CnwTell(true, true) && !CnwTell(true, false) && !CnwTell(false, true) && CnwTopic(true, "ElectricRock", 7, 8, 9, 8) == null && CnwTopic(true, "ElectricRock", 8, 8, 9, 8) == "Career Music" && CnwTopic(true, "Symphonic", 8, 8, 9, 8) == null && CnwTopic(false, null, 8, 8, 9, 8) == "Career Athletic"
                && CnwNeedsSim("RaidCriminals") && CnwNeedsSim("UnlockImpressiveStory") && !CnwNeedsSim("UnlockPoliceCar") && !CnwNeedsSim(null);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // What a career level gives comes back after a demotion and a new promotion (docs/12330). Three switches, all ON by default.
    // No tuning value and no career data changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   raidback       [117221-117223] International Super Spy: "Raid" at the hideout is there again after a new promotion
    //   newsstoryagent [117224-117226] Special Agent (levels 8 to 10): the chat topic of the level's own reward passes its test
    //   newsstorykeep  [117227-117229] that topic comes back when newer topics pushed it out, and after a new promotion
    //
    // EA gives rewards only above the highest level ever reached. Money and objects stay that way: only the flag and the topic are set here.
    // When: at a promotion or demotion, when a save is loaded (OnStartup), and at the start of each work day.
    public static partial class Fixes
    {
        const int kCrbkRaid = 117221, kCrbkAgent = 117224, kCrbkKeep = 117227;
        const string kCrbkTopic = "Career Journalism";
        static readonly FieldInfo sCrbkRaid = typeof(LawEnforcement).GetField("mbUnlockedRaidCriminalInteraciton", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyCareerBack()
        {
            // always patched, the switches are read per call
            Type[] levels = new Type[] { typeof(CareerLevel), typeof(CareerLevel) };
            if (sCrbkRaid == null) AppliedLog().Add("raidback: not found: LawEnforcement.mbUnlockedRaidCriminalInteraciton");
            Patch(typeof(ActiveTopicTestFunctions), "HasCareerJournalismTopic", new Type[] { typeof(SimDescription), typeof(SimDescription) }, typeof(CrbkTopicHook), "TestHook", "TestOrig");
            Patch(typeof(LawEnforcement), "OnPromoteDemote", levels, typeof(CrbkLawHook), "LevelHook", "LevelOrig");
            Patch(typeof(LawEnforcement), "OnStartup", Type.EmptyTypes, typeof(CrbkLawHook), "StartupHook", "StartupOrig");
            Patch(typeof(LawEnforcement), "StartWorking", Type.EmptyTypes, typeof(CrbkLawHook), "WorkHook", "WorkOrig");
            Patch(typeof(Journalism), "OnPromoteDemote", levels, typeof(CrbkPressHook), "LevelHook", "LevelOrig");
            Patch(typeof(Journalism), "OnStartup", Type.EmptyTypes, typeof(CrbkPressHook), "StartupHook", "StartupOrig");
            Patch(typeof(Journalism), "StartWorking", Type.EmptyTypes, typeof(CrbkPressHook), "WorkHook", "WorkOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the ability of this level's own reward missing?
        internal static bool CrbkRaidMissing(string reward, bool has) { return reward == "RaidCriminals" && !has; }

        // Whose switch gives the topic back: 0 = nobody's (no such level, or it is there), 1 = newsstoryagent, 2 = newsstorykeep.
        // An agent from before this fix never kept the topic: at load that is newsstoryagent's own repair.
        internal static int CrbkTopicBy(bool press, bool agent, bool agentOn, bool has, bool load)
        {
            if (has || !press && !agent) return 0;
            if (agent && (load || !agentOn)) return 1;
            return 2;
        }

        // ---- the levels --------------------------------------------------------------------------------------------------

        // The level whose reward is the topic, or one above it in the same branch. EA's rows have it at level 8; that 9 and 10 keep it is our choice.
        static bool CrbkAgent(Career job)
        {
            LawEnforcement law = job as LawEnforcement;
            if (law == null) return false;
            for (CareerLevel l = law.CurLevel; l != null && l.Level > 1; l = l.LastLevel)
                if (l.PromotionRewardData == "ImpressiveStorySocial") return true;
            return false;
        }

        static void CrbkRaidBack(LawEnforcement job)
        {
            if (sCrbkRaid == null || job.CurLevel == null || !CrbkRaidMissing(job.CurLevel.PromotionRewardData, job.CanRaidCriminalWarehouses)) return;
            if (!ShortcutOn("raidback")) { PatchCounters()[kCrbkRaid]++; return; }
            sCrbkRaid.SetValue(job, true);
            PatchCounters()[job.CanRaidCriminalWarehouses ? kCrbkRaid + 1 : kCrbkRaid + 2]++;
        }

        static void CrbkTopicBack(Career job, bool load)
        {
            Sim s = job.OwnerSim;
            if (s == null || s.SocialComponent == null || job.CurLevel == null) return;  // no Sim in the world, no list
            bool press = job is Journalism && job.CurLevel.PromotionRewardData == "UnlockImpressiveStory", agent = !press && CrbkAgent(job);
            if (!press && !agent) return;
            int by = CrbkTopicBy(press, agent, ShortcutOn("newsstoryagent"), ActiveTopic.HasTopic(s, kCrbkTopic), load);
            if (by == 0) return;
            int at = by == 1 ? kCrbkAgent : kCrbkKeep;
            if (!ShortcutOn(by == 1 ? "newsstoryagent" : "newsstorykeep")) { PatchCounters()[at]++; return; }
            ActiveTopic.AddToSim(s, kCrbkTopic);
            PatchCounters()[ActiveTopic.HasTopic(s, kCrbkTopic) ? at + 1 : at + 2]++;
        }

        static void CrbkGive(Career job, bool load)
        {
            LawEnforcement law = job as LawEnforcement;
            try { if (law != null) CrbkRaidBack(law); }
            catch (Exception) { PatchCounters()[kCrbkRaid + 2]++; }
            try { CrbkTopicBack(job, load); }
            catch (Exception) { PatchCounters()[kCrbkKeep + 2]++; }
        }

        // ---- hooks: none of them sleeps ----------------------------------------------------------------------------------

        public class CrbkTopicHook
        {
            // EA's test knows only the Star News Anchor's reward name.
            public static bool TestHook(SimDescription parameter, SimDescription active)
            {
                if (TestOrig(parameter, active)) return true;
                try
                {
                    Sim s = parameter.CreatedSim;
                    if (s == null || !CrbkAgent(s.OccupationAsCareer)) return false;
                    bool on = ShortcutOn("newsstoryagent");
                    PatchCounters()[on ? kCrbkAgent + 1 : kCrbkAgent]++;
                    return on;
                }
                catch (Exception) { PatchCounters()[kCrbkAgent + 2]++; return false; }
            }
            public static bool TestOrig(SimDescription parameter, SimDescription active) { return false; }
        }

        public class CrbkLawHook
        {
            public void LevelHook(CareerLevel oldLevel, CareerLevel newLevel) { LevelOrig(oldLevel, newLevel); CrbkGive((Career)(object)this, false); }
            public void LevelOrig(CareerLevel oldLevel, CareerLevel newLevel) { }
            public void StartupHook() { StartupOrig(); CrbkGive((Career)(object)this, true); }
            public void StartupOrig() { }
            public void WorkHook() { CrbkGive((Career)(object)this, false); WorkOrig(); }
            public void WorkOrig() { }
        }

        public class CrbkPressHook
        {
            public void LevelHook(CareerLevel oldLevel, CareerLevel newLevel) { LevelOrig(oldLevel, newLevel); CrbkGive((Career)(object)this, false); }
            public void LevelOrig(CareerLevel oldLevel, CareerLevel newLevel) { }
            public void StartupHook() { StartupOrig(); CrbkGive((Career)(object)this, true); }
            public void StartupOrig() { }
            public void WorkHook() { CrbkGive((Career)(object)this, false); WorkOrig(); }
            public void WorkOrig() { }
        }
    }
}

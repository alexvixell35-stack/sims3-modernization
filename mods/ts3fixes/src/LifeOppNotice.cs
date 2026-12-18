using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;

namespace Ts3Fixes
{
    // lifeoppnotice (tuning kLifeOppNotice, default off; docs/2085). EA bug [verified, decompiled]: Skill.TestForNewLifetimeOpp
    // is the only code that shows a skill challenge's AchievedDescription notice, plays the challenge sting and sends
    // kCompletedSkillAchievement (wishes such as "complete a skill challenge"). Painting, Writing, Fishing, Gardening, Logic,
    // Inventing and the others call it right after their counter updates. Six skills never call it anywhere: Street Art,
    // Science, Scuba Diving, Social Networking, dog Hunting and Rock Band. Their challenges still apply (Completed is read
    // live), but the player never gets the notice and the event never fires.
    // Fix: after EA's own counter update for those skills, call EA's TestForNewLifetimeOpp, as the working skills do:
    //   Street Art   GraffitiSurface+Start.Run, GraffitiSurface+Continue.Run (they bump mMuralsCompleted / mMuralMasterPieces)
    //   Science      ScienceSkill.AddAnalysis (Free Range Scientist; Experienced Experimentalist already gets EA's own plaque TNS)
    //   Scuba        Seashell.CollectSeaShellCommon, UnderwaterCave+Explore.Run, Snorkeling.Run (shells, caves, snorkel hours)
    //   Social Net.  SocialNetworkingSkill.AddBlogSold / AddSimsMetViaSimFinderApp / AddMatchmaker
    //   dog Hunting  DogHuntingSkill.SendFoundHuntableEventsAndTNS (mNumRGMFound)
    //   Rock Band    RockBand.UpdateGigStats (gigs played)
    // The setters EA uses for the scuba and experiment counters are one-stfld bodies the game inlines at call sites, so their
    // callers are hooked instead. Every Sim (EA bug fix; EA's method shows the notice only for a selectable Sim). A save
    // whose challenges were met before the switch shows each such notice once, at the next counter update.
    // Counters [9960] tested, [9961] notices shown, [9962] would test (switch off), [9963] errors, [9964] spare.
    public static partial class Fixes
    {
        static readonly FieldInfo sLonPainter = typeof(GraffitiSurface).GetField("mPainter", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyLifeOppNotice()
        {
            const BindingFlags nested = BindingFlags.NonPublic | BindingFlags.Public;
            Patch(typeof(ScienceSkill), "AddAnalysis", new Type[] { typeof(ScienceSkill.AnalysisType), typeof(ScientificSample.SampleSubject) }, typeof(LonSkillHook), "AnalysisHook", "AnalysisOrig");
            Patch(typeof(SocialNetworkingSkill), "AddBlogSold", new Type[] { typeof(bool) }, typeof(LonSkillHook), "BlogHook", "BlogOrig");
            Patch(typeof(SocialNetworkingSkill), "AddSimsMetViaSimFinderApp", new Type[] { typeof(uint) }, typeof(LonSkillHook), "MetHook", "MetOrig");
            Patch(typeof(SocialNetworkingSkill), "AddMatchmaker", new Type[0], typeof(LonSkillHook), "MatchHook", "MatchOrig");
            Patch(typeof(DogHuntingSkill), "SendFoundHuntableEventsAndTNS", new Type[] { typeof(IGameObject) }, typeof(LonSkillHook), "FoundHook", "FoundOrig");
            Patch(typeof(RockBand), "UpdateGigStats", new Type[] { typeof(int) }, typeof(LonSkillHook), "GigHook", "GigOrig");
            Patch(typeof(Seashell), "CollectSeaShellCommon", new Type[] { typeof(Sim), typeof(Seashell) }, typeof(LonShellHook), "CollectHook", "CollectOrig");
            Type cave = typeof(UnderwaterCave).GetNestedType("Explore", nested);
            Type snorkel = typeof(Sim).Assembly.GetType("Sims3.Gameplay.Pools.Snorkeling");
            Type start = typeof(GraffitiSurface).GetNestedType("Start", nested);
            Type cont = typeof(GraffitiSurface).GetNestedType("Continue", nested);
            if (cave == null) AppliedLog().Add("lifeoppnotice: UnderwaterCave+Explore not found");
            else Patch(cave, "Run", new Type[0], typeof(LonCaveHook), "RunHook", "RunOrig");
            if (snorkel == null) AppliedLog().Add("lifeoppnotice: Sims3.Gameplay.Pools.Snorkeling not found");
            else Patch(snorkel, "Run", new Type[0], typeof(LonSnorkelHook), "RunHook", "RunOrig");
            if (start == null) AppliedLog().Add("lifeoppnotice: GraffitiSurface+Start not found");
            else Patch(start, "Run", new Type[0], typeof(LonStartHook), "RunHook", "RunOrig");
            if (cont == null) AppliedLog().Add("lifeoppnotice: GraffitiSurface+Continue not found");
            else Patch(cont, "Run", new Type[0], typeof(LonContinueHook), "RunHook", "RunOrig");
        }

        // After EA's counter update: EA's own challenge test for this skill.
        static void LonTest(Skill skill)
        {
            try
            {
                int v = LifeOppNoticeCore.Decide(skill != null, ShortcutOn("lifeoppnotice"));
                if (v == LifeOppNoticeCore.kWould) { PatchCounters()[9962]++; return; }
                if (v != LifeOppNoticeCore.kTest) return;
                PatchCounters()[9960]++;
                if (skill.TestForNewLifetimeOpp()) PatchCounters()[9961]++;
            }
            catch (Exception) { PatchCounters()[9963]++; }
        }

        static Skill LonSkillOf(Sim sim, SkillNames name)
        {
            return sim != null && sim.SkillManager != null ? sim.SkillManager.GetElement(name) as Skill : null;
        }

        static void LonAfterRun(object ii, SkillNames name, bool graffiti)
        {
            try
            {
                InteractionInstance i = ii as InteractionInstance;
                Sim sim = null;
                if (graffiti && i != null && sLonPainter != null) sim = sLonPainter.GetValue(i.Target) as Sim;  // EA bumps the painter's counters
                if (sim == null && i != null) sim = i.InstanceActor as Sim;
                LonTest(LonSkillOf(sim, name));
            }
            catch (Exception) { PatchCounters()[9963]++; }
        }

        // Agent check (repro lifeoppnotice-check): hooks in place, switch and counters. A live notice needs a selectable Sim
        // one step short of a challenge in one of the six skills (docs/2085 §3).
        public static string LifeOppNoticeCheck(string what)
        {
            int hooks = EpSwapCount(typeof(LonSkillHook)) + EpSwapCount(typeof(LonShellHook)) + EpSwapCount(typeof(LonCaveHook))
                + EpSwapCount(typeof(LonSnorkelHook)) + EpSwapCount(typeof(LonStartHook)) + EpSwapCount(typeof(LonContinueHook));
            int[] c = PatchCounters();
            return "lifeoppnotice " + what + ": hooks=" + hooks + "/11 switch=" + (ShortcutOn("lifeoppnotice") ? 1 : 0)
                + " tested=" + c[9960] + " shown=" + c[9961] + " would=" + c[9962] + " errors=" + c[9963];
        }

        // Swapped onto skill methods: `this` is the skill whose counter EA just changed.
        public class LonSkillHook
        {
            public void AnalysisHook(ScienceSkill.AnalysisType type, ScientificSample.SampleSubject subject) { AnalysisOrig(type, subject); LonTest((Skill)(object)this); }
            public void AnalysisOrig(ScienceSkill.AnalysisType type, ScientificSample.SampleSubject subject) { } // receives ScienceSkill.AddAnalysis
            public void BlogHook(bool isFiveStar) { BlogOrig(isFiveStar); LonTest((Skill)(object)this); }
            public void BlogOrig(bool isFiveStar) { } // receives SocialNetworkingSkill.AddBlogSold
            public void MetHook(uint simsMet) { MetOrig(simsMet); LonTest((Skill)(object)this); }
            public void MetOrig(uint simsMet) { } // receives SocialNetworkingSkill.AddSimsMetViaSimFinderApp
            public void MatchHook() { MatchOrig(); LonTest((Skill)(object)this); }
            public void MatchOrig() { } // receives SocialNetworkingSkill.AddMatchmaker
            public void FoundHook(IGameObject huntable) { FoundOrig(huntable); LonTest((Skill)(object)this); }
            public void FoundOrig(IGameObject huntable) { } // receives DogHuntingSkill.SendFoundHuntableEventsAndTNS
            public void GigHook(int paidAmount) { GigOrig(paidAmount); LonTest((Skill)(object)this); }
            public void GigOrig(int paidAmount) { } // receives RockBand.UpdateGigStats
        }

        public class LonShellHook
        {
            public static bool CollectHook(Sim Actor, Seashell Target)
            {
                bool r = CollectOrig(Actor, Target);
                LonTest(LonSkillOf(Actor, SkillNames.ScubaDiving));
                return r;
            }
            public static bool CollectOrig(Sim Actor, Seashell Target) { return false; } // receives Seashell.CollectSeaShellCommon
        }

        public class LonCaveHook
        {
            public bool RunHook() { bool r = RunOrig(); LonAfterRun(this, SkillNames.ScubaDiving, false); return r; }
            public bool RunOrig() { return false; } // receives UnderwaterCave+Explore.Run
        }

        public class LonSnorkelHook
        {
            public bool RunHook() { bool r = RunOrig(); LonAfterRun(this, SkillNames.ScubaDiving, false); return r; }
            public bool RunOrig() { return false; } // receives Sims3.Gameplay.Pools.Snorkeling.Run
        }

        public class LonStartHook
        {
            public bool RunHook() { bool r = RunOrig(); LonAfterRun(this, SkillNames.StreetArt, true); return r; }
            public bool RunOrig() { return false; } // receives GraffitiSurface+Start.Run
        }

        public class LonContinueHook
        {
            public bool RunHook() { bool r = RunOrig(); LonAfterRun(this, SkillNames.StreetArt, true); return r; }
            public bool RunOrig() { return false; } // receives GraffitiSurface+Continue.Run
        }
    }
}

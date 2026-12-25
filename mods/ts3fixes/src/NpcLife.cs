using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // npcgrades, npccareerbranch: what EA left halfway for townspeople; tunings kNpcGrades, kNpcCareerBranch, both ON by
    // default (beyond EA); docs/12405. NPCs only.
    //
    // npcgrades [verified, decompiled Career.UpdatePerformance]: the performance of an NPC never moves, so every neighbour's
    // child is a C pupil for life. Now: when an NPC pupil finishes a school day, EA's own formula is added up once for that
    // day: the level's metrics with a neutral mood, homework from EA's own speeds for Workaholic, Bookworm, Perfectionist,
    // Multitasker, vampires and the Logic skill, and EA's bonuses for Ambitious, Schmoozer and Multitasker. Ours is one
    // number, the time spent on homework: as long as a pupil without any of these needs for the homework EA rates as average.
    // A day below zero changes nothing, so nobody gets a D or an F by this (EA punishes pupils for those).
    //
    // npccareerbranch [verified, decompiled Career.PromoteIfShould]: at a fork a coin decides an NPC's branch. Now: EA's
    // own skill metrics say which skills only one of the branches asks for; the branch of his best one wins. None, or a tie:
    // EA's coin.
    //
    // simler90's core replaces neither method. It replaces AddPerformance (one more factor from its tuning): the installed
    // body is called, so the factor counts for NPC pupils too.
    //
    // Counters: [119711] npcgrades would (switch off), [119712] days added, [119713] days without a change, [119714] errors;
    // [119721] npccareerbranch would, [119722] branches chosen, [119723] left to the coin, [119724] errors.
    public static partial class Fixes
    {
        const int kNgrWould = 119711, kNgrDays = 119712, kNgrNone = 119713, kNgrErrors = 119714;
        const int kNbrWould = 119721, kNbrPicked = 119722, kNbrCoin = 119723, kNbrErrors = 119724;
        const BindingFlags kNplAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sNgrStarted = typeof(Career).GetField("mTimeStartedWork", kNplAll);
        static readonly FieldInfo sNgrRate = typeof(Homework).GetField("kBaseCompletetionPerMinute", kNplAll);
        static readonly FieldInfo sNgrVampireRate = typeof(Homework).GetField("kBaseCompletetionPerMinuteVampire", kNplAll);
        static int sNgrSwaps, sNbrSwaps;

        static void ApplyNpcLife()
        {
            if (sNgrStarted == null || sNgrRate == null || sNgrVampireRate == null) AppliedLog().Add("npcgrades: members not found");
            else if (Patch(typeof(School), "FinishWorking", null, typeof(NgrHook), "FinishHook", "FinishOrig")) sNgrSwaps++;
            if (Patch(typeof(Career), "PromoteIfShould", null, typeof(NbrHook), "PromoteHook", "PromoteOrig")) sNbrSwaps++;
        }

        // ---- npcgrades ----

        // Pure: percent of the homework done in the time a pupil at EA's base speed needs for `average` percent.
        internal static int NgrPercent(float average, float baseRate, float rate)
        {
            if (!(baseRate > 0f)) return (int)average;
            return (int)Math.Round(Math.Max(0f, Math.Min(100f, average * rate / baseRate)));
        }

        // Pure: EA's performance per hour from the average of the metrics (-3 to 3).
        internal static float NgrFlow(float metrics, float max, float min) { return metrics > 0f ? metrics / 3f * max : metrics / -3f * min; }

        // The homework speed of this pupil by EA's numbers, percent per minute.
        static float NgrSpeed(SimDescription sd, float baseRate)
        {
            TraitManager t = sd.TraitManager;
            float r = sd.IsVampire ? (float)sNgrVampireRate.GetValue(null) : baseRate;
            if (t.HasElement(TraitNames.Workaholic)) r += TraitTuning.WorkaholicTraitHomeworkRateModifier;
            if (t.HasElement(TraitNames.BookWorm)) r += TraitTuning.BookwormTraitHomeworkRateMultiplier;
            if (t.HasElement(TraitNames.Perfectionist)) r += TraitTuning.PerfectionistTraitHomeworkRateMultiplier;
            LogicSkill logic = sd.SkillManager == null ? null : sd.SkillManager.GetSkill<LogicSkill>(SkillNames.Logic);
            if (logic != null) r += logic.CurHomemorkCompletionRateToAdd;
            if (t.HasElement(TraitNames.MultiTasker)) r *= TraitTuning.MultiTaskerHomeworkTimeMultiplier;
            return r;
        }

        // EA's rating of the homework of this pupil. EA's metric reads the homework object, so that holds our percent meanwhile.
        static int NgrHomework(School school, PerfMetric metric)
        {
            Homework hw = school.OwnersHomework;
            if (hw == null) return 0;  // no homework yet: EA's metric says average
            float done = hw.PercentComplete, baseRate = (float)sNgrRate.GetValue(null);
            try
            {
                hw.PercentComplete = Math.Max(done, NgrPercent(metric.Map0, baseRate, NgrSpeed(school.OwnerDescription, baseRate)));
                return metric.GetCurrentCalcMetric(school);
            }
            finally { hw.PercentComplete = done; }
        }

        // Performance per school hour of this pupil in a neutral mood.
        internal static float NgrPerHour(School school)
        {
            List<PerfMetric> metrics = school.CurLevel == null ? null : school.CurLevel.Metrics;
            float sum = 0f;
            if (metrics != null && metrics.Count > 0)
            {
                foreach (PerfMetric m in metrics)
                    if (m is School.MetricHomework) sum += NgrHomework(school, m);
                    else if (!(m is MetricMood)) sum += m.GetCurrentCalcMetric(school);
                sum /= metrics.Count;
            }
            float flow = NgrFlow(sum, school.MaxPerfFlowPerHour, school.MinPerfFlowPerHour);
            TraitManager t = school.OwnerDescription.TraitManager;
            if (t.HasElement(TraitNames.Ambitious)) flow += TraitTuning.AmbitiousTraitPerformanceBonus;
            if (t.HasElement(TraitNames.Schmoozer)) flow += TraitTuning.SchmoozerPerformanceBonusAtSchool;
            if (t.HasElement(TraitNames.MultiTasker)) flow += TraitTuning.MultiTaskerWorkPerformanceAdd;
            return flow;
        }

        static void NgrDay(School school)
        {
            int[] c = PatchCounters();
            try
            {
                SimDescription sd = school.OwnerDescription;
                Sim sim = sd == null ? null : sd.CreatedSim;
                // as in EA's own update: not on a field trip, only for a pupil who was in class
                if (sim == null || !sim.IsNPC || sd.TraitManager == null || !school.IsAtWork || school.SpecialWorkDay) return;
                DateAndTime started = (DateAndTime)sNgrStarted.GetValue(school);
                if (started.Ticks == 0) return;
                float hours = Math.Min(school.DayLength, SimClock.ElapsedTime(TimeUnit.Hours, started));
                float step = NgrPerHour(school) * hours;
                if (!(step > 0f)) { c[kNgrNone]++; return; }
                if (!ShortcutOn("npcgrades")) { c[kNgrWould]++; return; }
                school.AddPerformance(step);
                c[kNgrDays]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kNgrErrors]++; }
        }

        public class NgrHook
        {
            public void FinishHook()
            {
                object me = this;
                NgrDay((School)me);  // first, so EA's count of days with an A sees today's grade
                FinishOrig();
            }
            public void FinishOrig() { } // the original
        }

        // ---- npccareerbranch ----

        // Pure: 0 or 1 = that branch, -1 = EA's coin. The levels of the skills only that branch asks for, 0 = none.
        internal static int NbrPick(int first, int second) { return first == second ? -1 : first > second ? 0 : 1; }

        // The skills the levels of a branch ask for, from its first level up.
        static List<SkillNames> NbrSkills(CareerLevel level)
        {
            List<SkillNames> l = new List<SkillNames>();
            for (int guard = 0; level != null && guard < 20; guard++)
            {
                if (level.Metrics != null)
                    foreach (PerfMetric m in level.Metrics)
                    {
                        MetricSkillX s = m as MetricSkillX;
                        if (s != null && !l.Contains(s.SkillGuid)) l.Add(s.SkillGuid);
                    }
                level = level.NextLevels != null && level.NextLevels.Count == 1 ? level.NextLevels[0] : null;
            }
            return l;
        }

        // His best level in a skill of this branch that the other one doesn't ask for. Shared skills say nothing, and EA
        // gives NPCs the skills of the levels before the fork, which are always shared.
        static int NbrBest(SimDescription sd, List<SkillNames> branch, List<SkillNames> other)
        {
            int best = 0;
            foreach (SkillNames s in branch) if (!other.Contains(s)) best = Math.Max(best, sd.SkillManager.GetSkillLevel(s));
            return best;
        }

        // The branch for an NPC who is about to be promoted at a fork: 0, 1 or -1 = EA's coin. -2: not such a case.
        internal static int NbrChoice(Career career)
        {
            SimDescription sd = career.OwnerDescription;
            CareerLevel cur = career.CurLevel;
            if (sd == null || sd.SkillManager == null || cur == null || cur.NextLevels == null || cur.NextLevels.Count != 2) return -2;
            if (!career.ShouldPromote && career.Performance < 100f) return -2;
            if (sd.Household != null && sd.Household.IsActive || sd.CreatedSim != null && sd.CreatedSim.IsSelectable) return -2;
            List<SkillNames> first = NbrSkills(cur.NextLevels[0]), second = NbrSkills(cur.NextLevels[1]);
            return NbrPick(NbrBest(sd, first, second), NbrBest(sd, second, first));
        }

        public class NbrHook
        {
            public bool PromoteHook()
            {
                object me = this;
                Career career = (Career)me;
                int pick = -2;
                int[] c = PatchCounters();
                try { pick = NbrChoice(career); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kNbrErrors]++; }
                if (pick == -1) c[kNbrCoin]++;
                if (pick >= 0 && !ShortcutOn("npccareerbranch")) { c[kNbrWould]++; pick = -1; }
                if (pick < 0) return PromoteOrig();
                // EA's coin picks between the two entries of this list: while it runs, both are the branch that fits.
                List<CareerLevel> next = career.CurLevel.NextLevels;
                CareerLevel other = next[1 - pick];
                next[1 - pick] = next[pick];
                try { bool r = PromoteOrig(); c[kNbrPicked]++; return r; }
                finally { next[1 - pick] = other; }
            }
            public bool PromoteOrig() { return false; } // the original
        }
    }
}

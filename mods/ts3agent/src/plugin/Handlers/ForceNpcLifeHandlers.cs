using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros npcgrades-force, npccareerbranch-force, npcgrades-save (docs/12405).
    //   npcgrades_force {op: "trigger"}: ten school days end for one NPC pupil (EA's School.FinishWorking), once as he is and once
    //     with the Ambitious trait; {op: "read"} the verdict line; {op: "undo"} everything back.
    //   npccareerbranch_force: EA's choice of the branch at the fork of the Film career for one NPC, 20 times without a skill and 20 times
    //     with Writing.
    //   npcgrades_save {op: "plant" | "check" | "undo"}: the grade of an NPC pupil before and after a save and a load.
    public static partial class Handlers
    {
        static void RegisterForceNpcLife()
        {
            Dispatcher.Register("npcgrades_force", ForceNpcGrades);
            Dispatcher.Register("npccareerbranch_force", ForceNpcCareerBranch);
            Dispatcher.Register("npcgrades_save", NplSave);
        }

        static object ForceNpcGrades(Args a) { RequireLive(); return NplRun(a, "npcgrades", 119711, 119714, NplGrades); }
        static object ForceNpcCareerBranch(Args a) { RequireLive(); return NplRun(a, "npccareerbranch", 119721, 119724, NplBranch); }

        const BindingFlags kNplAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const int kNplDays = 10, kNplForks = 20;
        const string kNplTopic = "Complain About School";  // EA gives it to every pupil without an A after school
        static readonly Dictionary<string, string> sNplLines = new Dictionary<string, string>();

        delegate string NplBody(out bool control, out bool good, out bool bad);

        static object NplRun(Args a, string name, int wouldAt, int errorsAt, NplBody body)
        {
            string op = a.Str("op", "read"), line;
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["undone"] = true; return res; }  // each trigger puts everything back itself
            if (op == "read") { res["line"] = sNplLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = NplCounters();
            int w0 = c[wouldAt], f0 = c[wouldAt + 1], e0 = c[errorsAt];
            bool control, good, bad, on = NplOn(name);
            string text = body(out control, out good, out bad);
            int would = c[wouldAt] - w0, done = c[wouldAt + 1] - f0, errors = c[errorsAt] - e0;
            line = name + " force (switch " + (on ? "on" : "off") + "): " + text + "; control " + (control ? "ok" : "failed") + "; would " + would + ", fixed " + done + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && done == 0 ? "BROKEN" : good && done > 0 ? "FIXED" : "NOBUG");
            sNplLines[name] = line;
            res["line"] = line;
            return res;
        }

        static int[] NplCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119740) throw new McpException("setup: ts3fixes counters missing or too short");
            return c;
        }

        static bool NplOn(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("ShortcutOn", kNplAll);
                if (m != null) return (bool)m.Invoke(null, new object[] { name });
            }
            throw new McpException("setup: Ts3Fixes.Fixes.ShortcutOn not found (older ts3fixes package)");
        }

        static FieldInfo NplField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kNplAll);
            if (f == null) throw new McpException("setup: field " + name + " not found");
            return f;
        }

        static readonly TraitNames[] sNplGifted = { TraitNames.Ambitious, TraitNames.Schmoozer, TraitNames.MultiTasker, TraitNames.Workaholic, TraitNames.BookWorm, TraitNames.Kleptomaniac };

        // An NPC pupil in town, not in class, with none of the traits that count, no Logic skill and an average grade.
        static School NplPupil()
        {
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsActive || h.IsSpecialHousehold) continue;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    School s = d.CareerManager == null ? null : d.CareerManager.School;
                    if (s == null || s.CurLevel == null || s.IsAtWork || s.SpecialWorkDay || d.IsVampire || d.CreatedSim == null || !d.CreatedSim.IsNPC || !(d.Child || d.Teen)) continue;
                    if (d.TraitManager.HasAnyElement(sNplGifted) || d.SkillManager.GetSkillLevel(SkillNames.Logic) > 0) continue;
                    if (s.CurrentGrade() == School.Grade.C) return s;
                }
            }
            throw new McpException("setup: no ordinary NPC pupil with a C is free (school is out? play a town with children)");
        }

        // The end of ten school days: he is in class since a full school day, then EA's own FinishWorking.
        static void NplDays(School s)
        {
            FieldInfo started = NplField(typeof(Career), "mTimeStartedWork");
            for (int i = 0; i < kNplDays; i++)
            {
                started.SetValue(s, SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Hours, s.DayLength));
                s.IsAtWork = true;
                s.FinishWorking();
            }
        }

        // The same with the Ambitious trait for these days. EA's AddElement refuses a visible trait as hidden and a pupil whose traits
        // are full, so the entry goes straight into EA's list, with EA's own skill modifiers and without events. NplPupil: he has it not.
        static void NplDaysAmbitious(School s)
        {
            const TraitNames trait = TraitNames.Ambitious;
            SimDescription d = s.OwnerDescription;
            TraitManager t = d.TraitManager;
            System.Collections.IDictionary values = NplField(t.GetType(), "mValues").GetValue(t) as System.Collections.IDictionary;
            Trait data = TraitManager.GetTraitFromDictionary(trait);
            if (values == null || data == null) throw new McpException("setup: the list of traits or the trait was not found");
            values.Add((ulong)trait, data);
            t.AddTraitSkillGainModifiers(d, trait);
            try
            {
                if (!t.HasElement(trait)) throw new McpException("setup: the trait was not added");
                NplDays(s);
            }
            finally
            {
                values.Remove((ulong)trait);
                t.RemoveTraitSkillGainModifiers(d, trait);
            }
        }

        static string NplGrades(out bool control, out bool good, out bool bad)
        {
            School s = NplPupil();
            SimDescription d = s.OwnerDescription;
            FieldInfo perf = NplField(typeof(Career), "mPerformance"), days = NplField(typeof(School), "mConsecutiveDaysWithA"), started = NplField(typeof(Career), "mTimeStartedWork");
            object perf0 = perf.GetValue(s), days0 = days.GetValue(s), started0 = started.GetValue(s);
            float bonus0 = s.PerformanceBonusPerHour;
            Homework hw = s.OwnersHomework;
            float done0 = hw == null ? 0f : hw.PercentComplete;
            bool cheated0 = hw != null && hw.Cheated, honor0 = d.CreatedSim.BuffManager.HasElement(BuffNames.HonorStudent),
                club0 = s.DidHomeworkInStudyClubToday, topic0 = ActiveTopic.HasTopic(d.CreatedSim, kNplTopic);
            try
            {
                if (hw != null) hw.PercentComplete = 0f;  // his real homework must not count for the first day
                s.DidHomeworkInStudyClubToday = false;
                perf.SetValue(s, 0f);
                NplDays(s);
                float plain = s.Performance;
                School.Grade plainGrade = s.CurrentGrade();
                perf.SetValue(s, 0f);
                NplDaysAmbitious(s);
                float gifted = s.Performance;
                School.Grade grade = s.CurrentGrade();
                control = plain == 0f && plainGrade == School.Grade.C;
                good = gifted > 0f && (grade == School.Grade.A || grade == School.Grade.B);
                bad = gifted == 0f && grade == School.Grade.C;
                return "SIMULATED " + kNplDays + " school days of one NPC pupil; as he is: performance " + (int)plain + ", grade " + plainGrade + "; ambitious: performance " + (int)gifted + ", grade " + grade;
            }
            finally
            {
                perf.SetValue(s, perf0); days.SetValue(s, days0); started.SetValue(s, started0);
                s.PerformanceBonusPerHour = bonus0;
                s.IsAtWork = false;
                if (hw != null) { hw.PercentComplete = done0; hw.Cheated = cheated0; }
                else if (s.OwnersHomework != null) { Homework made = s.OwnersHomework; s.OwnersHomework = null; made.Destroy(); }
                s.DidHomeworkInStudyClubToday = club0;
                if (!topic0) ActiveTopic.RemoveTopicFromSim(d.CreatedSim, kNplTopic);
                if (!honor0) d.CreatedSim.BuffManager.RemoveElement(BuffNames.HonorStudent);
            }
        }

        static string NplBranch(out bool control, out bool good, out bool bad)
        {
            Career film = CareerManager.GetStaticCareer(OccupationNames.Film);
            if (film == null) throw new McpException("setup: no Film career");
            CareerLevel fork = null;
            foreach (Dictionary<int, CareerLevel> levels in film.CareerLevels.Values)
                foreach (CareerLevel l in levels.Values) if (l.NextLevels.Count == 2) fork = l;
            if (fork == null) throw new McpException("setup: the Film career has no fork");
            // which branch asks for Writing
            int writing = -1;
            for (int i = 0; i < 2; i++) foreach (PerfMetric m in fork.NextLevels[i].Metrics) if (m is MetricSkillX && ((MetricSkillX)m).SkillGuid == SkillNames.Writing) writing = i;
            if (writing < 0) throw new McpException("setup: no branch asks for Writing");
            Skill skill = SkillManager.GetStaticSkill(SkillNames.Writing);
            SimDescription d = NplUnskilled(fork);
            if (skill == null || d == null) throw new McpException("setup: no NPC without the skills of the two branches");
            System.Collections.IDictionary values = NplField(d.SkillManager.GetType(), "mValues").GetValue(d.SkillManager) as System.Collections.IDictionary;
            if (values == null) throw new McpException("setup: the list of skills was not found");
            skill = skill.Clone(d);
            skill.SkillLevel = 5;
            NplFork job = new NplFork();
            // EA's constructor notes every job for the work after a load; this one belongs to nobody
            List<Occupation> loaded = NplField(typeof(Occupation), "sLoadedOccupations").GetValue(null) as List<Occupation>;
            if (loaded != null) loaded.Remove(job);
            job.OwnerDescription = d;
            int none0 = 0, none1 = 0, with = 0;
            for (int i = 0; i < kNplForks; i++)
                for (int skilled = 0; skilled < 2; skilled++)
                {
                    int at;
                    // straight into EA's list and out again: no event, no wish, no message
                    if (skilled == 1) values.Add((ulong)SkillNames.Writing, skill);
                    try { at = job.Choose(fork) == fork.NextLevels[writing] ? 1 : job.Chosen == fork.NextLevels[1 - writing] ? 0 : -1; }
                    finally { if (skilled == 1) values.Remove((ulong)SkillNames.Writing); }
                    if (at < 0) throw new McpException("setup: the promotion did not reach a branch");
                    if (skilled == 1) with += at; else if (at == 1) none1++; else none0++;
                }
            control = none0 > 0 && none1 > 0 && fork.NextLevels[0] != fork.NextLevels[1];
            good = with == kNplForks;
            bad = with < kNplForks;
            return "SIMULATED promotions of one NPC at the fork of the Film career; Writing 5: " + with + " of " + kNplForks + " to the writing branch; no skill: " + none1 + " and " + none0;
        }

        // A job nobody holds. EA's Career.PromoteIfShould runs as it is and chooses the branch; what comes after the choice (bonus, reward
        // object, clothes, work day alarms, events) needs a real job with a work place and is left out.
        class NplFork : Film
        {
            public CareerLevel Chosen;
            public CareerLevel Choose(CareerLevel fork)
            {
                SetLevelBasic(fork);
                Chosen = null;
                PromoteSim();
                return Chosen;
            }
            protected override int GivePromotionBonus() { return 0; }
            public override void GivePromotionRewardObjectsIfShould(CareerLevel newLevel) { }
            protected override void SetLevel(CareerLevel level) { Chosen = level; }
            protected override void OnPromoteDemote(CareerLevel oldLevel, CareerLevel newLevel) { }
            public override void SetTones(InteractionInstance inter) { }
        }

        // A grown-up NPC in town who has none of the skills the two branches ask for.
        static SimDescription NplUnskilled(CareerLevel fork)
        {
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsActive || h.IsSpecialHousehold) continue;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    if (d.CreatedSim == null || !d.IsHuman || !d.YoungAdultOrAbove || !d.CreatedSim.IsNPC || d.CreatedSim.IsSelectable || d.SkillManager == null) continue;
                    bool any = d.SkillManager.HasElement(SkillNames.Writing);
                    for (int i = 0; i < 2 && !any; i++)
                        for (CareerLevel l = fork.NextLevels[i]; l != null && !any; l = l.NextLevels.Count == 1 ? l.NextLevels[0] : null)
                            foreach (PerfMetric m in l.Metrics) if (m is MetricSkillX && d.SkillManager.GetSkillLevel(((MetricSkillX)m).SkillGuid) > 0) any = true;
                    if (!any) return d;
                }
            }
            return null;
        }

        // ---- npcgrades_save ----

        static ulong sNplId;
        static float sNplPerf;
        static object sNplPerf0, sNplDays0;
        static SimDescription sNplBefore;  // only compared, never used

        static object NplSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check"), text;
            Dictionary<string, object> res = Util.Obj();
            FieldInfo perf = NplField(typeof(Career), "mPerformance"), days = NplField(typeof(School), "mConsecutiveDaysWithA");
            bool ok;
            if (op == "plant")
            {
                if (sNplId != 0) throw new McpException("setup: already planted, op undo first");
                if (!NplOn("npcgrades")) throw new McpException("setup: npcgrades is off");
                School s = NplPupil();
                SimDescription d = s.OwnerDescription;
                int[] c = NplCounters();
                int fixed0 = c[119712], errors0 = c[119714];
                sNplPerf0 = perf.GetValue(s); sNplDays0 = days.GetValue(s); sNplId = d.SimDescriptionId; sNplBefore = d;
                NplDaysAmbitious(s);
                sNplPerf = s.Performance;
                ok = sNplPerf >= 30f && c[119712] > fixed0 && c[119714] == errors0;
                text = "performance " + (int)sNplPerf + ", grade " + s.CurrentGrade();
            }
            else
            {
                SimDescription d = sNplId == 0 ? null : SimDescription.Find(sNplId);
                School s = d == null || d.CareerManager == null ? null : d.CareerManager.School;
                if (op == "undo")
                {
                    if (s != null) { perf.SetValue(s, sNplPerf0); days.SetValue(s, sNplDays0); }
                    sNplId = 0; sNplBefore = null; sNplPerf0 = sNplDays0 = null;
                    res["undone"] = true;
                    return res;
                }
                if (sNplId == 0) throw new McpException("setup: nothing planted in this session");
                if (d == null || s == null) throw new McpException("setup: the pupil is not in this save");
                if (d == sNplBefore) throw new McpException("setup: the save was not loaded");
                ok = s.Performance == sNplPerf && s.CurLevel != null && s.OwnerDescription == d;
                text = "performance " + (int)s.Performance + " (before " + (int)sNplPerf + "), grade " + s.CurrentGrade();
            }
            res["line"] = "npcgrades save (" + op + "): " + text + "; verdict: " + (ok ? "OK" : "WRONG");
            return res;
        }
    }
}

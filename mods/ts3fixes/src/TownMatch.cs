using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // townmatch, townjobs (tunings kTownMatch, kTownJobs, ON by default, better choices for NPCs; docs/12385).
    //
    // townmatch [verified, decompiled ChangeRelationship ctor / StoryAction.SelectRandomSimDescription]: EA's story
    // progression draws the second Sim of a befriend, antagonize or romance action from all Sims its rules accept, blindly.
    // EA's attraction score has a part that says who suits whom (shared traits up, conflicting traits down, same star sign
    // up) and is only used next to a played Sim. Fix: the installed pickers and the installed rules run as they are; the Sims
    // they accept are noted on the way, EA's pick and up to three more of them get EA's score (EA's random part + traits +
    // star sign), and the highest is taken; for antagonize the match counts against. Relationship.CalculateAttractionScore
    // itself is never called: it stores the score, shows effects and answers nothing for two NPCs.
    //
    // townjobs [verified, decompiled GetJob.ChooseRandomCareer]: EA weighs a career by its workers and the old level, never
    // by the Sim. Fix: while ChooseRandomCareer draws, each candidate's weight (CandidateJob.Weight, read by the draw only)
    // is multiplied by how well the career suits the Sim. The candidate list and its tests stay those of the installed body.
    //
    // simler90's core mod replaces the ctor, the rules and ChooseRandomCareer; all of them run here as installed, so both
    // switches work with it and without it. NRaas StoryProgression runs a story progression of its own: both stand down.
    //
    // Counters: [119091] townmatch would (switch off), [119092] picks by score, [119093] of them another Sim than EA's pick,
    // [119094] scores worked out, [119095] errors (EA's pick kept), [119096] left to NRaas; [119101] townjobs would (switch
    // off), [119102] weighted draws, [119103] fits worked out, [119104] errors (EA's weight kept), [119105] left to NRaas.
    public static partial class Fixes
    {
        const int kTwmWould = 119091, kTwmPicks = 119092, kTwmOther = 119093, kTwmScores = 119094, kTwmErrors = 119095, kTwmNraas = 119096;
        const int kTjbWould = 119101, kTjbDraws = 119102, kTjbFits = 119103, kTjbErrors = 119104, kTjbNraas = 119105;
        const int kTwmCandidates = 4;       // ours: EA's pick and three more
        const int kTjbTraitLevels = 3;      // ours: a trait EA names for the field counts like three skill levels
        const int kTjbDegreeLevel = 10;     // ours: a finished degree counts like a skill on level 10
        const float kTjbBadTrait = 0.5f;    // ours: a trait EA names as a hindrance halves the weight
        const BindingFlags kTwmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sTwmCtx = typeof(ChangeRelationship).GetNestedType("SimSearchContext", kTwmAll);
        static readonly FieldInfo sTwmSim = sTwmCtx == null ? null : sTwmCtx.GetField("mChosenSim", kTwmAll);
        static readonly FieldInfo sTwmKind = sTwmCtx == null ? null : sTwmCtx.GetField("mActionType", kTwmAll);
        static readonly FieldInfo sTwmTrait = typeof(Relationship).GetField("kTraitModifier", kTwmAll);
        static readonly FieldInfo sTwmSign = typeof(Relationship).GetField("kMatchingSignsBonus", kTwmAll);
        static readonly FieldInfo sTwmBase = typeof(Relationship).GetField("kBaseRandomAttraction", kTwmAll);
        static int sTwmSwaps;

        static readonly Type sTjbType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.GetJob");
        static readonly Type sTjbCand = sTjbType == null ? null : sTjbType.GetNestedType("CandidateJob", kTwmAll);
        static readonly FieldInfo sTjbChoice = sTjbCand == null ? null : sTjbCand.GetField("CareerChoice", kTwmAll);
        static readonly FieldInfo sTjbWBase = typeof(AcademicDegreeManager).GetField("kWeightBase", kTwmAll);
        static readonly FieldInfo sTjbWSkill = typeof(AcademicDegreeManager).GetField("kWeightSkill", kTwmAll);
        static readonly FieldInfo sTjbWLevel = typeof(AcademicDegreeManager).GetField("kWeightSkillPerLevel", kTwmAll);
        static int sTjbSwaps;
        static SimDescription sTjbSim;                       // set only while ChooseRandomCareer runs
        static Dictionary<ulong, float> sTjbFitOf;           // the fits of the running draw

        static void ApplyTownMatch()
        {
            string miss = SpNames("ChangeRelationship+SimSearchContext", sTwmCtx, "mChosenSim", sTwmSim, "mActionType", sTwmKind,
                "Relationship.kTraitModifier", sTwmTrait, "Relationship.kMatchingSignsBonus", sTwmSign, "Relationship.kBaseRandomAttraction", sTwmBase);
            Type pred = typeof(StoryAction).GetNestedType("SimDescriptionPredicate", kTwmAll);
            if (miss.Length > 0 || pred == null) AppliedLog().Add("townmatch: not found: " + miss + (pred == null ? " SimDescriptionPredicate" : ""));
            else
            {
                Type par = typeof(StoryProgressionService.StoryActionCreationParams);
                if (Patch(typeof(StoryAction), "SelectRandomSimDescription", new Type[] { pred, par }, typeof(TwmHook), "AnyHook", "AnyOrig")) sTwmSwaps++;
                if (Patch(typeof(StoryAction), "SelectRandomSimDescriptionWithRelationship", null, typeof(TwmHook), "KnownHook", "KnownOrig")) sTwmSwaps++;
            }
            miss = SpNames("GetJob", sTjbType, "CandidateJob", sTjbCand, "CandidateJob.CareerChoice", sTjbChoice, "AcademicDegreeManager.kWeightBase", sTjbWBase,
                "kWeightSkill", sTjbWSkill, "kWeightSkillPerLevel", sTjbWLevel);
            if (miss.Length > 0) { AppliedLog().Add("townjobs: not found: " + miss); return; }
            if (Patch(sTjbCand, "get_Weight", null, typeof(TjbWeightHook), "WeightHook", "WeightOrig")) sTjbSwaps++;
            if (Patch(sTjbType, "ChooseRandomCareer", null, typeof(TjbHook), "ChooseHook", "ChooseOrig")) sTjbSwaps++;
        }

        // NRaas StoryProgression is loaded: it has its own story progression.
        // Asked for every pick; script mods only load with the game, so the assemblies are walked once.
        internal static bool TwmNraasOn()
        {
            if (sTwmNraas == 0)
            {
                sTwmNraas = 1;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "NRaasStoryProgression") sTwmNraas = 2;
            }
            return sTwmNraas == 2;
        }
        static int sTwmNraas;  // 0 not asked, 1 no, 2 yes

        internal static bool TwmSimler()
        {
            foreach (AssemblyName an in typeof(StoryAction).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        // Pure: the pair part of EA's attraction score.
        internal static float TwmPoints(int same, int conflicts, bool sameSign, float trait, float sign) { return (same - conflicts) * trait + (sameSign ? sign : 0f); }

        // Pure: a candidate's score; a pair that is to fall out counts its match against it.
        internal static float TwmScore(float random, float match, bool fallOut) { return fallOut ? random - match : random + match; }

        // The trait and star sign parts of EA's attraction score for two people. Reads only: no Relationship is looked up or
        // made. Plumbots have 0, as in EA's score.
        internal static float TwmMatch(SimDescription a, SimDescription b)
        {
            if (a == null || b == null || a.IsEP11Bot || b.IsEP11Bot || a.TraitManager == null || b.TraitManager == null) return 0f;
            int same = 0, conflicts = 0;
            foreach (Trait x in a.TraitManager.List)
                foreach (Trait y in b.TraitManager.List)
                {
                    if (x.TraitGuid == y.TraitGuid) same++;
                    else if (TraitManager.DoTraitsConflict(x.Guid, y.Guid)) conflicts++;
                }
            return TwmPoints(same, conflicts, a.Zodiac == b.Zodiac, (float)sTwmTrait.GetValue(null), (float)sTwmSign.GetValue(null));
        }

        // The search of a relationship action between people? Then the Sim it is for, else null (every other pick is EA's).
        internal static SimDescription TwmFor(object target)
        {
            if (target == null || target.GetType() != sTwmCtx) return null;
            SimDescription sd = sTwmSim.GetValue(target) as SimDescription;
            return sd == null || !sd.IsHuman || sd.IsEP11Bot ? null : sd;
        }

        // EA's pick and up to three more of the Sims the installed rules accepted; the best score wins.
        internal static SimDescription TwmPick(SimDescription sim, object target, SimDescription eaPick, List<SimDescription> accepted)
        {
            if (eaPick == null || !eaPick.IsHuman) return eaPick;  // a pet: EA's score is for people
            accepted.Remove(eaPick);
            for (int i = accepted.Count - 1; i >= 0; i--) if (!accepted[i].IsHuman) accepted.RemoveAt(i);
            if (accepted.Count == 0) return eaPick;
            int[] c = PatchCounters();
            bool fallOut = Convert.ToInt32(sTwmKind.GetValue(target)) == 1;  // ActionType: Increase, Decrease, Romance
            float[] range = (float[])sTwmBase.GetValue(null);
            SimDescription best = eaPick;
            float top = TwmScore(RandomUtil.GetFloat(range[0], range[1]), TwmMatch(sim, eaPick), fallOut);
            c[kTwmScores]++;
            for (int n = 1; n < kTwmCandidates && accepted.Count > 0; n++)
            {
                int i = RandomUtil.GetInt(accepted.Count - 1);
                SimDescription sd = accepted[i];
                accepted.RemoveAt(i);
                float s = TwmScore(RandomUtil.GetFloat(range[0], range[1]), TwmMatch(sim, sd), fallOut);
                c[kTwmScores]++;
                if (s > top) { top = s; best = sd; }
            }
            c[kTwmPicks]++;
            if (best != eaPick) c[kTwmOther]++;
            return best;
        }

        // Derives from StoryAction for its protected delegate type; `this` is the real action at run time.
        public class TwmHook : StoryAction
        {
            public TwmHook() : base(null) { }
            protected override bool IsMajorAction { get { return false; } }
            public override void UpdateDemographics(IEnumerable<Demographics.Demographic> demographics) { }
            public override void Execute() { }

            // EA's predicate, noting whom it accepts. Made here so no closure of ours is in a hook's frame: the untapped calls must
            // stay saveable. The tapped ones run SimSearchContext.IsValid (no wait) in StoryProgressionTask, a plain Task.
            [MethodImpl(MethodImplOptions.NoInlining)]
            static SimDescriptionPredicate TwmTap(SimDescriptionPredicate predicate, List<SimDescription> accepted)
            {
                return delegate (SimDescription s) { if (!predicate(s)) return false; accepted.Add(s); return true; };
            }

            protected SimDescription AnyHook(SimDescriptionPredicate predicate, StoryProgressionService.StoryActionCreationParams actionParams)
            {
                SimDescription sim = TwmGate(predicate == null ? null : predicate.Target, actionParams.ForcedBucketNumber);
                if (sim == null) return AnyOrig(predicate, actionParams);
                List<SimDescription> accepted = new List<SimDescription>();
                SimDescription pick = AnyOrig(TwmTap(predicate, accepted), actionParams);
                return TwmSafePick(sim, predicate.Target, pick, accepted);
            }
            protected SimDescription AnyOrig(SimDescriptionPredicate predicate, StoryProgressionService.StoryActionCreationParams actionParams) { return null; } // the original

            protected SimDescription KnownHook(SimDescription simA, SimDescriptionPredicate predicate, StoryProgressionService.StoryActionCreationParams actionParams)
            {
                SimDescription sim = TwmGate(predicate == null ? null : predicate.Target, actionParams.ForcedBucketNumber);
                if (sim == null) return KnownOrig(simA, predicate, actionParams);
                List<SimDescription> accepted = new List<SimDescription>();
                SimDescription pick = KnownOrig(simA, TwmTap(predicate, accepted), actionParams);
                return TwmSafePick(sim, predicate.Target, pick, accepted);
            }
            protected SimDescription KnownOrig(SimDescription simA, SimDescriptionPredicate predicate, StoryProgressionService.StoryActionCreationParams actionParams) { return null; } // the original
        }

        // The Sim to match, or null when the pick stays EA's. A forced bucket is tested after the rules, so such a pick is left alone.
        static SimDescription TwmGate(object target, int bucket)
        {
            try
            {
                if (bucket != -1) return null;
                SimDescription sim = TwmFor(target);
                if (sim == null) return null;
                if (!ShortcutOn("townmatch")) { PatchCounters()[kTwmWould]++; return null; }
                if (TwmNraasOn()) { PatchCounters()[kTwmNraas]++; return null; }
                return sim;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTwmErrors]++; return null; }
        }

        static SimDescription TwmSafePick(SimDescription sim, object target, SimDescription eaPick, List<SimDescription> accepted)
        {
            try { return TwmPick(sim, target, eaPick, accepted); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTwmErrors]++; return eaPick; }
        }

        // ---- townjobs ----

        // Is spcareerskill (docs/4006) in this build and swapped in (only when on at load)? It already draws by skill, so
        // skills are left to it.
        static bool TjbSkillsElsewhere() { return sTjbCzF != null && (bool)sTjbCzF.GetValue(null); }
        // Looked up once: this class has thousands of fields and a search costs milliseconds; a draw asks for every career.
        static readonly FieldInfo sTjbCzF = typeof(Fixes).GetField("sCzSwapped", kTwmAll);

        // The Sim's best level in a skill the career's levels measure (MetricSkillX), -1 = none.
        internal static int TjbSkill(SimDescription sim, Career career)
        {
            int best = -1;
            if (sim.SkillManager == null || career.CareerLevels == null) return best;
            foreach (Dictionary<int, Sims3.Gameplay.Careers.CareerLevel> branch in career.CareerLevels.Values)
                foreach (Sims3.Gameplay.Careers.CareerLevel lvl in branch.Values)
                {
                    if (lvl == null || lvl.Metrics == null) continue;
                    foreach (PerfMetric m in lvl.Metrics)
                    {
                        MetricSkillX sx = m as MetricSkillX;
                        if (sx != null) best = Math.Max(best, sim.SkillManager.GetSkillLevel(sx.SkillGuid));
                    }
                }
            return best;
        }

        // The Sim's traits in EA's degree table (AcademicDegrees) for the fields that lead to this career. A trait that every
        // field lists (Ambitious, Loser) says nothing about which one, so it is left out.
        internal static void TjbTraits(SimDescription sim, OccupationNames career, out int good, out int bad)
        {
            good = bad = 0;
            if (sim.TraitManager == null) return;
            List<AcademicDegreeStaticData> all = new List<AcademicDegreeStaticData>();
            foreach (AcademicDegreeNames n in Enum.GetValues(typeof(AcademicDegreeNames)))
            {
                AcademicDegreeStaticData d = AcademicDegreeManager.GetStaticElement(n);
                if (d != null && d.AssociatedOccupations != null && d.AssociatedOccupations.Count > 0) all.Add(d);
            }
            foreach (AcademicDegreeStaticData d in all)
            {
                if (!d.AssociatedOccupations.Contains(career)) continue;
                if (d.BeneficialTraits != null)
                    foreach (TraitNames t in d.BeneficialTraits)
                        if (sim.TraitManager.HasElement(t) && !all.TrueForAll(delegate (AcademicDegreeStaticData o) { return o.BeneficialTraits != null && o.BeneficialTraits.Contains(t); })) good++;
                if (d.DetrimentalTraits != null)
                    foreach (TraitNames t in d.DetrimentalTraits)
                        if (sim.TraitManager.HasElement(t) && !all.TrueForAll(delegate (AcademicDegreeStaticData o) { return o.DetrimentalTraits != null && o.DetrimentalTraits.Contains(t); })) bad++;
            }
        }

        // Pure: the factor on EA's weight. wBase, wSkill and wLevel are EA's numbers for choosing a degree by skill. Never 0.
        internal static float TjbFactor(int skill, bool degree, int good, int bad, float wBase, float wSkill, float wLevel)
        {
            int level = degree ? Math.Max(skill, kTjbDegreeLevel) : skill;
            float f = wBase + (level < 0 ? 0f : wSkill + level * wLevel) + good * kTjbTraitLevels * wLevel;
            for (int i = 0; i < bad; i++) f *= kTjbBadTrait;
            return f > 0f ? f : 1f;
        }

        internal static float TjbFit(SimDescription sim, Career career)
        {
            int good, bad;
            TjbTraits(sim, career.Guid, out good, out bad);
            AcademicDegreeManager dm = sim.CareerManager == null ? null : sim.CareerManager.DegreeManager;
            return TjbFactor(TjbSkillsElsewhere() ? -1 : TjbSkill(sim, career), dm != null && dm.HasCompletedDegreeForOccupation(career.Guid), good, bad,
                (float)sTjbWBase.GetValue(null), (float)sTjbWSkill.GetValue(null), (float)sTjbWLevel.GetValue(null));
        }

        public class TjbHook
        {
            public static object ChooseHook(SimDescription sim)
            {
                int[] c = PatchCounters();
                if (sim == null || sTjbSwaps < 2) return ChooseOrig(sim);
                if (!ShortcutOn("townjobs")) { c[kTjbWould]++; return ChooseOrig(sim); }
                if (TwmNraasOn()) { c[kTjbNraas]++; return ChooseOrig(sim); }
                try
                {
                    sTjbFitOf = new Dictionary<ulong, float>();
                    sTjbSim = sim;
                    c[kTjbDraws]++;
                    return ChooseOrig(sim);
                }
                finally { sTjbSim = null; sTjbFitOf = null; }
            }
            public static object ChooseOrig(SimDescription sim) { return null; } // the original
        }

        public class TjbWeightHook
        {
            public float WeightHook()
            {
                float w = WeightOrig();
                SimDescription sim = sTjbSim;
                if (sim == null) return w;
                try
                {
                    Career career = sTjbChoice.GetValue(this) as Career;
                    if (career == null) return w;
                    float fit;
                    if (!sTjbFitOf.TryGetValue((ulong)career.Guid, out fit))
                    {
                        sTjbFitOf[(ulong)career.Guid] = 1f;  // an error counts once and leaves EA's weight for the whole draw
                        fit = TjbFit(sim, career);
                        sTjbFitOf[(ulong)career.Guid] = fit;
                        PatchCounters()[kTjbFits]++;
                    }
                    return w * fit;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTjbErrors]++; return w; }
            }
            public float WeightOrig() { return 0f; } // the original
        }
    }
}

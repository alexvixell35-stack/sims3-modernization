using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spcareerskill (tuning kSpCareerSkill, ON by default, logic fix; docs/4006).
    //
    // [verified, decompiled GetJob.ChooseRandomCareer / CareerLevel.Metrics / MetricSkillX] When story progression gives an
    // NPC a job, EA draws one career with weights from the town (1 / workers already in the career, the downtown part-time
    // multiplier, 1 / the Sim's old level when re-joining). The Sim never counts: a level-10 Logic Sim is as likely to
    // become a chef as a scientist, though every career level lists the skills its performance needs (MetricSkillX rows in
    // CareerLevel.Metrics) and EA keeps the Sim's levels in its SkillManager.
    // Fix: a swap of ChooseRandomCareer that draws twice with EA's own method and weights and keeps the draw whose career
    // fits the Sim better: fit = the Sim's best level, over the skills that career's levels measure, as a share of that
    // skill's maximum level (both EA values). Ties keep the first draw, so a Sim with no relevant skill gets EA's draw
    // unchanged, and EA's town weights still drive both draws. No new numbers; no EA tuning value changes.
    // Third-party: simler90's core mod replaces ChooseRandomCareer; when its assembly is the loaded one, nothing is swapped.
    //
    // Counters: [37660] would (the second draw fits better, runtime switch off: EA's first draw kept), [37661] second draw
    // kept, [37662] errors (EA's first draw). Check: SpCareerSkillChecks.cs.
    public static partial class Fixes
    {
        const int kCzWould = 37660, kCzFixed = 37661, kCzErrors = 37662;
        static readonly Type sCzType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.GetJob");
        static readonly Type sCzCand = sCzType == null ? null : sCzType.GetNestedType("CandidateJob", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sCzChoice = sCzCand == null ? null : sCzCand.GetField("CareerChoice", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly Dictionary<ulong, List<SkillNames>> sCzSkills = new Dictionary<ulong, List<SkillNames>>();
        static bool sCzSwapped;

        static bool CzSimler()
        {
            foreach (AssemblyName an in typeof(StoryAction).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        static void ApplySpCareerSkill()
        {
            if (!ShortcutOn("spcareerskill")) return;
            if (sCzType == null || sCzChoice == null) { AppliedLog().Add("spcareerskill: not found: GetJob / CandidateJob.CareerChoice"); return; }
            if (CzSimler()) { AppliedLog().Add("spcareerskill: simler90's core mod replaces GetJob.ChooseRandomCareer; left as the mod has it"); return; }
            Patch(sCzType, "ChooseRandomCareer", null, typeof(CzHook), "ChooseHook", "ChooseOrig");
            sCzSwapped = true;
        }

        // The skills a career's levels measure (MetricSkillX rows over every branch and level), cached per career.
        internal static List<SkillNames> CzCareerSkills(Career career)
        {
            List<SkillNames> list;
            if (sCzSkills.TryGetValue((ulong)career.Guid, out list)) return list;
            list = new List<SkillNames>();
            if (career.CareerLevels != null)
                foreach (Dictionary<int, Sims3.Gameplay.Careers.CareerLevel> branch in career.CareerLevels.Values)
                    foreach (Sims3.Gameplay.Careers.CareerLevel lvl in branch.Values)
                    {
                        if (lvl == null || lvl.Metrics == null) continue;
                        foreach (PerfMetric m in lvl.Metrics)
                        {
                            MetricSkillX sx = m as MetricSkillX;
                            if (sx != null && !list.Contains(sx.SkillGuid)) list.Add(sx.SkillGuid);
                        }
                    }
            sCzSkills[(ulong)career.Guid] = list;
            return list;
        }

        // Pure: a level as a share of the skill's maximum (0 when either is unknown).
        internal static float CzShare(int level, int max) { return level <= 0 || max <= 0 ? 0f : (float)level / max; }

        // The Sim's fit for a career: best share over the skills the career measures.
        internal static float CzFit(SimDescription sim, Career career)
        {
            if (sim == null || career == null || sim.SkillManager == null) return 0f;
            float best = 0f;
            foreach (SkillNames s in CzCareerSkills(career))
            {
                float f = CzShare(sim.SkillManager.GetSkillLevel(s), SkillManager.GetMaximumSupportedSkillLevel(s));
                if (f > best) best = f;
            }
            return best;
        }

        internal static Career CzCareerOf(object candidate) { return candidate == null ? null : sCzChoice.GetValue(candidate) as Career; }

        public class CzHook
        {
            public static object ChooseHook(SimDescription sim)
            {
                object first = ChooseOrig(sim);
                if (first == null) return null;
                try
                {
                    object second = ChooseOrig(sim);
                    if (second == null || CzFit(sim, CzCareerOf(second)) <= CzFit(sim, CzCareerOf(first))) return first;
                    int[] c = PatchCounters();
                    if (!ShortcutOn("spcareerskill")) { c[kCzWould]++; return first; } // switch flipped off after load: EA's draw
                    c[kCzFixed]++;
                    return second;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCzErrors]++; }
                return first;
            }
            public static object ChooseOrig(SimDescription sim) { return null; } // the original
        }
    }
}

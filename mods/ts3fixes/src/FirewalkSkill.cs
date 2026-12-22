using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // firewalkskill (tuning kFirewalkSkill, default ON as an EA-intent fix; docs/2118). EA bug fix, all Sims.
    //
    // [verified, decompiled FirewalkPit+Firewalk] PickOutcome adds three weight rows for the four outcomes (Totally Fail,
    // Fail, Succeed, Totally Succeed): coal temperature, traits and GetSkillWeights. GetSkillWeights calls
    // MathHelpers.LinearInterpolate(kOutcomeWeightsModAtMinSkillLevel[i], kOutcomeWeightsModAtMaxSkillLevel[i], 0,
    // skill.MaxSkillLevel, skill.SkillLevel); the signature is (minRange, maxRange, minValue, maxValue, input). The two
    // weight rows sit in the range slots and the skill span in the value slots, so the result is 0 for nearly every level
    // and outcome: the Firewalking skill never moves the outcome. The tuning comment says the weight is interpolated
    // between the min-skill row (4, 3, 2, 1) and the max-skill row (1, 2, 3, 4).
    // Fix: the hook runs EA's GetSkillWeights (it also adds the skill, as EA does), then returns the rows interpolated
    // over the skill level, 0..MaxSkillLevel. No tuning value changes. The hook installs only when the switch is on at
    // load; the runtime switch decides per call.
    //
    // Counters: [28500] case seen with the switch off (EA's weights kept), [28501] fixed, [28502] errors. Rule:
    // FirewalkSkillCore.cs (tools/selftest/firewalkskill).
    public static partial class Fixes
    {
        const int kFwsWould = 28500, kFwsFixed = 28501, kFwsErrors = 28502;
        static readonly Type sFwsType = typeof(FirewalkPit).GetNestedType("Firewalk", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyFirewalkSkill()
        {
            if (!Instantiator.kFirewalkSkill) return;
            if (sFwsType == null) { AppliedLog().Add("firewalkskill: not found: FirewalkPit+Firewalk"); return; }
            Patch(sFwsType, "GetSkillWeights", Type.EmptyTypes, typeof(FwsHook), "WeightsHook", "WeightsOrig");
        }

        public class FwsHook
        {
            public float[] WeightsHook()
            {
                float[] ea = WeightsOrig();
                int[] c = PatchCounters();
                try
                {
                    InteractionInstance ii = (object)this as InteractionInstance;
                    Sim a = ii == null ? null : ii.InstanceActor;
                    Skill skill = a == null || a.SkillManager == null ? null : a.SkillManager.GetElement(SkillNames.Firewalking);
                    if (skill == null) return ea;
                    float[] fx = FirewalkSkillCore.Weights(FirewalkPit.kOutcomeWeightsModAtMinSkillLevel, FirewalkPit.kOutcomeWeightsModAtMaxSkillLevel, skill.MaxSkillLevel, skill.SkillLevel);
                    if (fx == null || FirewalkSkillCore.Same(ea, fx)) return ea;
                    if (!ShortcutOn("firewalkskill")) { c[kFwsWould]++; return ea; }
                    c[kFwsFixed]++;
                    return fx;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFwsErrors]++; }
                return ea;
            }
            public float[] WeightsOrig() { return null; }  // receives FirewalkPit+Firewalk.GetSkillWeights
        }
    }
}

using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // discskillthrow (tuning kDiscSkillThrow, default ON as an EA-intent fix; docs/2746). EA bug fix, all Sims.
    //
    // [verified, decompiled FlyingDisc+PlayCatchWithFlyingDiscInteraction.PlayCatchLoop] Each throw of the University flying
    // disc rolls a "skilled throw": num = Max(1, the thrower's Athletic level), then
    // RandomUtil.RandomChance01(num / staticSkill.MaxSkillLevel) and SetParameter("IsSkilledThrow", result). Both operands
    // are ints, so the chance is 0 for levels 1-9 and 1 at level 10: nobody below the top level ever plays the skilled
    // throw animation, and a level 10 Sim always does. PlayCatchLoop is the only writer of that jazz parameter.
    // Fix: InteractionInstance.SetParameter(string, bool) is swapped. For "IsSkilledThrow" on a flying disc interaction
    // the hook rolls again with the level's share of the top level as a float (EA's own RandomChance01) and passes that
    // on; every other parameter goes straight to EA's body (one string compare). The disc's CurThrower is still this
    // throw's thrower when EA sets the parameter (EA swaps thrower and catcher after the catch animation).
    // The hook installs only when the switch is on at load; the runtime switch decides per call.
    //
    // Counters: [28504] throws below the top level with the switch off (EA's roll kept), [28505] throws rolled with the
    // float chance, [28506] errors. Rule: DiscSkillThrowCore.cs (tools/selftest/discskillthrow).
    public static partial class Fixes
    {
        const int kDskWould = 28504, kDskFixed = 28505, kDskErrors = 28506;

        static void ApplyDiscSkillThrow()
        {
            if (!Instantiator.kDiscSkillThrow) return;
            Patch(typeof(InteractionInstance), "SetParameter", new Type[] { typeof(string), typeof(bool) }, typeof(DstHook), "ParamHook", "ParamOrig");
        }

        public class DstHook
        {
            public void ParamHook(string paramName, bool paramValue)
            {
                if (paramName == "IsSkilledThrow") paramValue = DstRoll((object)this as InteractionInstance, paramValue);
                ParamOrig(paramName, paramValue);
            }
            public void ParamOrig(string paramName, bool paramValue) { }  // receives InteractionInstance.SetParameter(string, bool)
        }

        // EA's roll, or the roll with the float chance.
        static bool DstRoll(InteractionInstance ii, bool ea)
        {
            int[] c = PatchCounters();
            try
            {
                FlyingDisc disc = ii == null || ii.InteractionObjectPair == null ? null : ii.Target as FlyingDisc;
                Sim thrower = disc == null ? null : disc.CurThrower;
                if (thrower == null || thrower.SkillManager == null) return ea;
                Skill st = SkillManager.GetStaticSkill(SkillNames.Athletic);
                if (st == null) return ea;
                int level = thrower.SkillManager.GetSkillLevel(SkillNames.Athletic), max = st.MaxSkillLevel;
                if (!DiscSkillThrowCore.Differs(level, max)) return ea;
                if (!ShortcutOn("discskillthrow")) { c[kDskWould]++; return ea; }
                c[kDskFixed]++;
                return RandomUtil.RandomChance01(DiscSkillThrowCore.Chance(level, max));
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDskErrors]++; }
            return ea;
        }
    }
}

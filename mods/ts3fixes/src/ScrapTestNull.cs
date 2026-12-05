using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // scraptestnull (tuning kScrapTestNull, off by default; docs/990 §5b). EA bug fix in Computer.ScrapCurrentWriting and
    // Computer.ScrapCurrentComic, found by robust-walker NULLPROP (docs/990 §3, hand check).
    //
    // [verified, decompiled Sims3.Gameplay.Objects.Electronics.Computer+ScrapCurrentWriting/ScrapCurrentComic+Definition] Test
    // reads GetSkill<Writing>(SkillNames.Writing) and, when the computer is usable, returns skill.CurrentWriting (CurrentComic)
    // != null without a null check, while AddInteractions next to it checks skill != null. For every Sim without the Writing
    // skill each Test on a usable computer throws a NullReferenceException; the caller catches it and the entry stays hidden.
    // Fix: a Sim without the skill answers false before EA's Test (the entry is hidden exactly as before, without the throw).
    // Sims with the skill run EA's Test unchanged.
    //
    // Counters: [5846] tests answered false for a Sim without Writing, [5847] errors. Check: ScrapTestNullCheck.
    public static partial class Fixes
    {
        static void ApplyScrapTestNull()
        {
            Type[] args = new Type[] { typeof(Sim), typeof(Computer), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            Patch(typeof(Computer.ScrapCurrentWriting).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic), "Test", args, typeof(StnWritingHook), "TestHook", "TestOrig");
            Patch(typeof(Computer.ScrapCurrentComic).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic), "Test", args, typeof(StnComicHook), "TestHook", "TestOrig");
        }

        // Pure: the fix answers false (skips EA's Test) only when the switch is on and the Sim has no Writing skill.
        internal static bool StnSkip(bool on, bool hasSkill)
        {
            return on && !hasSkill;
        }

        static bool StnNoSkill(Sim a)
        {
            try
            {
                if (!StnSkip(ShortcutOn("scraptestnull"), a != null && a.SkillManager != null && a.SkillManager.GetSkill<Writing>(SkillNames.Writing) != null)) return false;
                PatchCounters()[5846]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5847]++; return false; }
        }

        public class StnWritingHook
        {
            public bool TestHook(Sim a, Computer target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (StnNoSkill(a)) return false;
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, Computer target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives EA's Test
        }

        public class StnComicHook
        {
            public bool TestHook(Sim a, Computer target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (StnNoSkill(a)) return false;
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, Computer target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives EA's Test
        }

        // ScrapTestNullCheck run: the pure rule with controls. result: counters and switch.
        public static object ScrapTestNullCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "run")
            {
                bool ok = StnSkip(true, false) && !StnSkip(true, true) && !StnSkip(false, false) && !StnSkip(false, true);
                return "ScrapTestNullCheck run: rules " + (ok ? "ok" : "WRONG");
            }
            return "ScrapTestNullCheck result: answered false " + c[5846] + ", errors " + c[5847] + ", switch scraptestnull " + (ShortcutOn("scraptestnull") ? "on" : "off");
        }
    }
}

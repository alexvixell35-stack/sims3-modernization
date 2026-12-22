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
    // Counters: [5846] tests answered false for a Sim without Writing (fixed), [5847] errors, [26122] would: a test of a Sim
    // without Writing ran EA's Test with the switch off (it throws there when the computer is usable). Check: ScrapTestNullCheck.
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
                bool on = ShortcutOn("scraptestnull"), has = a != null && a.SkillManager != null && a.SkillManager.GetSkill<Writing>(SkillNames.Writing) != null;
                if (!on && !has) PatchCounters()[26122]++;  // would: EA's Test reads the missing skill
                if (!StnSkip(on, has)) return false;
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

        // ScrapTestNullCheck run: the pure rule with controls. result: the would/fixed/errors log line. force (repro
        // scraptestnull-force): EA's Scrap Writing Test for a Sim without Writing on a computer usable by that Sim; BROKEN when
        // it threw, FIXED when the hook answered false. check: counters and switch.
        public static object ScrapTestNullCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result") return RobustResult("scraptestnull", 26122, 5846, 5847);
            if (what == "force") return StnForce(c);
            if (what == "run")
            {
                bool ok = StnSkip(true, false) && !StnSkip(true, true) && !StnSkip(false, false) && !StnSkip(false, true);
                return "ScrapTestNullCheck run: rules " + (ok ? "ok" : "WRONG");
            }
            return "ScrapTestNullCheck check: answered false " + c[5846] + ", errors " + c[5847] + ", switch scraptestnull " + (ShortcutOn("scraptestnull") ? "on" : "off");
        }

        delegate bool StnTestFn(Sim a, Computer target, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        static string StnForce(int[] c)
        {
            Sim sim = null; Computer pc = null;
            foreach (Computer k in Sims3.Gameplay.Queries.GetObjects<Computer>())
            {
                if (k == null || k.HasBeenDestroyed || k.InWorld == false) continue;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.TeenOrAbove && s.SkillManager != null
                        && s.SkillManager.GetSkill<Writing>(SkillNames.Writing) == null && k.IsComputerUsable(s, true, false, false)) { sim = s; break; }
                if (sim != null) { pc = k; break; }
            }
            if (sim == null) throw new InvalidOperationException("scraptestnull force: setup failed: no in-world computer usable by a Sim without Writing");
            MethodInfo test = typeof(Computer.ScrapCurrentWriting).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic).GetMethod("Test", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
                new Type[] { typeof(Sim), typeof(Computer), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            int w0 = c[26122], f0 = c[5846];
            string outcome; bool threw = false;
            GreyedOutTooltipCallback tip = null;
            StnTestFn ask = (StnTestFn)Bind(typeof(StnTestFn), Computer.ScrapCurrentWriting.Singleton, test);  // hooked: MethodInfo.Invoke would throw
            try { outcome = "returned " + ask(sim, pc, false, ref tip); }
            catch (ResetException) { throw; }
            catch (Exception e) { threw = true; outcome = "threw " + e.GetType().Name; }
            return "scraptestnull force (switch " + (ShortcutOn("scraptestnull") ? "on" : "off") + "): " + sim.FullName + " (no Writing) on " + pc.GetType().Name + ": Test " + outcome
                + ", would +" + (c[26122] - w0) + ", fixed +" + (c[5846] - f0) + ", errors " + c[5847] + "; verdict: " + (threw ? "BROKEN" : c[5846] > f0 ? "FIXED" : "NOBUG");
        }
    }
}

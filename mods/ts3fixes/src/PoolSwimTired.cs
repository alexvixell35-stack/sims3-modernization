using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // poolswimtired (tuning kPoolSwimTired, ON by default: user rule 2026-12-22 for water / swim / dive fixes;
    // docs/2167). EA intent restored. Sibling of oceanswimtired (docs/2690, the ocean swim guard, own branch and switch).
    //
    // [verified, decompiled + ITUN] GetInPool.Definition.Test refuses an autonomous Sim that has Fatigued, Exhausted or
    // ExhaustedPet: a tired swimmer goes Fatigued in the water and then drowns (SwimmingInPool.StartSwimmingUpdates).
    // The other ways into the same water have no such test: DivingBoard.Dive and WaterSlide.Slide test only Hydrophobic
    // (their ITUN has no ExcludingBuff) and both end in SwimmingInPool + SwimAround; PoolLadder.GetInPool's ITUN excludes
    // Fatigued but not Exhausted; Snorkeling.Definition.Test returns true.
    // Fix: after EA's pass, an AUTONOMOUS test of those four is refused for a Sim with one of EA's three buffs. A player
    // order is never touched. All Sims, as EA's GetInPool test: it only removes an autonomous choice.
    // Dive, Slide and the ladder ride simbotwatergate's hooks on the same Test methods (SimbotWater.cs: one swap per
    // method); Snorkeling's Test is swapped here.
    //
    // Counters: [98070] Dive refused, [98071] Slide refused, [98072] Snorkeling refused, [98073] ladder GetInPool refused,
    // [98074] would refuse with the switch off, [98075] errors. Check: PoolSwimTiredChecks.cs.
    public static partial class Fixes
    {
        const int kFgpDive = 98070, kFgpSlide = 98071, kFgpSnorkel = 98072, kFgpLadder = 98073, kFgpWould = 98074, kFgpErrors = 98075;
        const string kFgpNoDrown = "mermaidnodrown";  // a switch of another branch (docs/7003); off while that branch is not in
        static readonly Type sFgpSnorkelDef = FgpSnorkelDef();

        static Type FgpSnorkelDef()
        {
            Type t = typeof(GetInPool).Assembly.GetType("Sims3.Gameplay.Pools.Snorkeling");
            return t == null ? null : t.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        }

        static void ApplyPoolSwimTired()
        {
            if (sFgpSnorkelDef == null) { AppliedLog().Add("poolswimtired: not found: Snorkeling+Definition"); return; }
            Patch(sFgpSnorkelDef, "Test", new Type[] { typeof(Sim), typeof(ISwimLocation), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(FgpSnorkelHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): refuse EA's pass? Only an autonomous pass of a Sim with one of EA's three buffs.
        internal static bool FgpRule(bool eaPass, bool autonomous, bool tired, bool on)
        {
            return on && eaPass && autonomous && tired;
        }

        // Pure (also used by the check): is this Sim outside the rule? Only a grown mermaid who cannot drown: EA's swimming never tires
        // her, and while mermaidnodrown (docs/7003, own branch) is on she does not drown either.
        internal static bool FgpMermaid(bool grownMermaid, bool noDrown) { return grownMermaid && noDrown; }

        static bool FgpTired(Sim a)
        {
            if (FgpMermaid(a.SimDescription != null && a.SimDescription.IsMatureMermaid, ShortcutOn(kFgpNoDrown))) return false;
            return a.BuffManager != null && a.BuffManager.HasAnyElement(BuffNames.Fatigued, BuffNames.Exhausted, BuffNames.ExhaustedPet);
        }

        // Called after EA's test passed. true = refuse. slot = the counter of the calling test.
        internal static bool FgpRefuse(Sim a, bool autonomous, int slot)
        {
            if (!autonomous || a == null) return false;
            int[] c = PatchCounters();
            try
            {
                if (!FgpTired(a)) return false;
                if (!FgpRule(true, true, true, ShortcutOn("poolswimtired"))) { c[kFgpWould]++; return false; }
                c[slot]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFgpErrors]++; }
            return false;
        }

        public class FgpSnorkelHook
        {
            public bool TestHook(Sim a, ISwimLocation target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !FgpRefuse(a, isAutonomous, kFgpSnorkel);
            }
            public bool TestOrig(Sim a, ISwimLocation target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Snorkeling.Definition.Test's original header
        }
    }
}

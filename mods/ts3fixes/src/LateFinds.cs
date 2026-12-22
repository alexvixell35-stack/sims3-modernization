using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three finds in the dumpster, the sports agent career and the hospital (docs/9705). All ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   diveluck     [84140-84142] traits and skills change what a Sim finds in the dumpster and in the college of arts
    //   agentearned  [84143-84145] the wish "earn money as a sports agent" counts each day's pay once
    //   advicewhy    [84146-84148] medical advice is shown greyed out when money is short
    public static partial class Fixes
    {
        const int kLfdDive = 84140, kLfdAgent = 84143, kLfdWhy = 84146;
        const BindingFlags kLfdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). LfdDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool LfdTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void LfdDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool LfdHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void LfdGiveFn(Dumpster.Quality q);
        static readonly Type sLfdBin = typeof(Dumpster).GetNestedType("DumpsterDive", kLfdAll), sLfdMake = typeof(CollegeOfArts).GetNestedType("FindMakeShiftFurniture", kLfdAll), sLfdAdvice = typeof(Hospital).GetNestedType("GetMedicalAdvice", kLfdAll);
        static readonly FieldInfo sLfdMed = LfdBin("mChanceForMediumOrBetter"), sLfdHigh = LfdBin("mChanceForHighQuality"), sLfdNext = LfdBin("mNextTryToGetItem"),
            sLfdStep = typeof(Dumpster).GetField("kTimeBetweenFindingThings", kLfdAll), sLfdMakeMed = sLfdMake == null ? null : sLfdMake.GetField("mChanceForMediumOrBetter", kLfdAll), sLfdMakeHigh = sLfdMake == null ? null : sLfdMake.GetField("mChanceForHighQuality", kLfdAll),
            sLfdCost = sLfdAdvice == null ? null : sLfdAdvice.GetField("kCostOfMedicalAdvice", kLfdAll), sLfdTotal = typeof(Career).GetField("mTotalCashEarned", kLfdAll);
        static readonly MethodInfo sLfdGive = sLfdBin == null ? null : sLfdBin.GetMethod("GiveObject", kLfdAll);

        static FieldInfo LfdBin(string f) { return sLfdBin == null ? null : sLfdBin.GetField(f, kLfdAll); }

        static void ApplyLateFinds()
        {
            if (ShortcutOn("diveluck") && LfdHave("diveluck", sLfdMed, "DumpsterDive.mChanceForMediumOrBetter") && LfdHave("diveluck", sLfdHigh, "DumpsterDive.mChanceForHighQuality") && LfdHave("diveluck", sLfdNext, "DumpsterDive.mNextTryToGetItem")
                && LfdHave("diveluck", sLfdStep, "Dumpster.kTimeBetweenFindingThings") && LfdHave("diveluck", sLfdGive, "DumpsterDive.GiveObject"))
            {
                Patch(typeof(Dumpster).GetNestedType("DumpsterDive", kLfdAll), "DiveLoop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(LfdDiveHook), "DiveHook", "DiveOrig");
                if (LfdHave("diveluck", sLfdMakeMed, "FindMakeShiftFurniture.mChanceForMediumOrBetter") && LfdHave("diveluck", sLfdMakeHigh, "FindMakeShiftFurniture.mChanceForHighQuality"))
                    Patch(typeof(Dumpster.DumpsterDiveData), "GetRandomObject", new Type[] { typeof(Dumpster.Quality) }, typeof(LfdMakeHook), "PickHook", "PickOrig");
            }
            if (ShortcutOn("agentearned") && LfdHave("agentearned", sLfdTotal, "Career.mTotalCashEarned"))
                Patch(typeof(SportsAgentCareer), "FinishWorking", Type.EmptyTypes, typeof(LfdAgentHook), "FinishHook", "FinishOrig");
            if (ShortcutOn("advicewhy") && LfdHave("advicewhy", sLfdAdvice, "Hospital+GetMedicalAdvice") && LfdHave("advicewhy", sLfdCost, "GetMedicalAdvice.kCostOfMedicalAdvice"))
                Patch(typeof(Hospital).GetNestedType("GetMedicalAdvice", kLfdAll).GetNestedType("Definition", kLfdAll), "Test", new Type[] { typeof(Sim), typeof(Hospital), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(LfdWhyHook), "TestHook", "TestOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's two rolls (0 to 100) against the chances: 0 low, 1 medium, 2 high.
        internal static int LfdQuality(float medium, float high, float roll1, float roll2) { return roll1 >= medium ? 0 : roll2 >= high ? 1 : 2; }

        internal static bool LfdOwnChance(float medium, float high) { return medium != Dumpster.kChanceToFindBetterThenLowQuality || high != Dumpster.kChanceForHighQualityItem; }

        static Dumpster.Quality LfdRoll(float medium, float high)
        {
            int q = LfdQuality(medium, high, RandomUtil.GetFloat(100f), RandomUtil.GetFloat(100f));
            return q == 0 ? Dumpster.Quality.Low : q == 1 ? Dumpster.Quality.Medium : Dumpster.Quality.High;
        }

        // ---- diveluck ------------------------------------------------------------------------------------------------------

        public class LfdDiveHook
        {
            // EA adds the tuned bonus of each trait and skill to two fields, and then rolls against the plain tuning values.
            public void DiveHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                float med = (float)sLfdMed.GetValue(this), high = (float)sLfdHigh.GetValue(this), next = (float)sLfdNext.GetValue(this);
                if (next > data.mLifeTime || !LfdOwnChance(med, high) || !LfdTry("diveluck", kLfdDive)) { DiveOrig(smc, data); return; }
                sLfdNext.SetValue(this, next + (float)sLfdStep.GetValue(null));
                ((LfdGiveFn)Bind(typeof(LfdGiveFn), this, sLfdGive))(LfdRoll(med, high));
                LfdDone(true, kLfdDive);
            }
            public void DiveOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        public class LfdMakeHook
        {
            // The college of arts copies the dumpster's code, with the same slip. The roll is done again for that Sim.
            public static Dumpster.DumpsterDiveData PickHook(Dumpster.Quality quality)
            {
                try
                {
                    Sim s = GameObject.GetObject(Simulator.CurrentTask) as Sim;
                    InteractionInstance i = s == null ? null : s.CurrentInteraction;
                    if (i != null && i.GetType() == sLfdMake)
                    {
                        float med = (float)sLfdMakeMed.GetValue(i), high = (float)sLfdMakeHigh.GetValue(i);
                        if (LfdOwnChance(med, high) && LfdTry("diveluck", kLfdDive)) { quality = LfdRoll(med, high); LfdDone(true, kLfdDive); }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLfdDive + 2]++; }
                return PickOrig(quality);
            }
            public static Dumpster.DumpsterDiveData PickOrig(Dumpster.Quality quality) { return null; }
        }

        // ---- agentearned ---------------------------------------------------------------------------------------------------

        public class LfdAgentHook
        {
            public void FinishHook()
            {
                Career c = (Career)(object)this;
                int before = (int)sLfdTotal.GetValue(c);
                if (before == 0 || !LfdTry("agentearned", kLfdAgent)) { FinishOrig(); return; }
                // EA sends the total of the whole career each day, and the wish adds up what it gets: the day alone goes out
                sLfdTotal.SetValue(c, 0);
                try { FinishOrig(); }
                finally { if (c.OwnerDescription != null && c.OwnerDescription.Occupation == c) sLfdTotal.SetValue(c, before + (int)sLfdTotal.GetValue(c)); }
                LfdDone(c.TotalCashEarned >= before || c.OwnerDescription.Occupation != c, kLfdAgent);
            }
            public void FinishOrig() { }
        }

        // ---- advicewhy -----------------------------------------------------------------------------------------------------

        public class LfdWhyHook
        {
            public bool TestHook(Sim a, Hospital target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool r = TestOrig(a, target, isAutonomous, ref tip);
                try
                {
                    if (r || isAutonomous || tip != null || a == null || !a.BuffManager.HasElement(BuffNames.Pregnant) || a.FamilyFunds > Convert.ToInt32(sLfdCost.GetValue(null)) || !LfdTry("advicewhy", kLfdWhy)) return r;
                    tip = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString(a.IsFemale, "Gameplay/Interactions/InteractionInstance:CantAfford"));
                    LfdDone(tip != null, kLfdWhy);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLfdWhy + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, Hospital target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Weather that is asked in the wrong place (docs/11204). Two switches, both ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   poolwarm     [99070-99072] in winter Sims swim by own choice in a pool that is inside
    //   umbrellasky  [99073-99075] the umbrella test looks at the sky before it searches the inventory
    public static partial class Fixes
    {
        const int kPwaPool = 99070, kPwaSky = 99073;

        const BindingFlags kPwaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PwaDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PwaTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PwaDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PwaHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sPwaChange = typeof(CommodityChange).GetField("mConstantChange", kPwaAll);
        // EA's entries "Winter Appropriateness" in the tuning of the four actions, and the value each was loaded with (-200 shipped)
        static readonly List<CommodityChange> sPwaEntry = new List<CommodityChange>();
        static readonly List<float> sPwaValue = new List<float>();

        static void ApplyPoolWarm()
        {
            if (ShortcutOn("poolwarm") && PwaHave("poolwarm", sPwaChange, "CommodityChange.mConstantChange"))
            {
                Type swim = typeof(GetInPool).GetNestedType("Definition", kPwaAll);
                if (PwaHave("poolwarm", swim, "Pool action")) Patch(swim, "Test", PwaArgs(typeof(Pool)), typeof(PwaSwimHook), "TestHook", "TestOrig");
                Type dive = PwaInner(typeof(DivingBoard), "Dive");
                if (PwaHave("poolwarm", dive, "DivingBoard action")) Patch(dive, "Test", PwaArgs(typeof(DivingBoard)), typeof(PwaDiveHook), "TestHook", "TestOrig");
                Type slide = PwaInner(typeof(WaterSlide), "Slide");
                if (PwaHave("poolwarm", slide, "WaterSlide action")) Patch(slide, "Test", PwaArgs(typeof(WaterSlide)), typeof(PwaSlideHook), "TestHook", "TestOrig");
                Type fall = PwaInner(typeof(PoolWaterfallBase), "PlayInPoolWaterfall");
                if (PwaHave("poolwarm", fall, "PoolWaterfallBase action")) Patch(fall, "Test", PwaArgs(typeof(PoolWaterfallBase)), typeof(PwaFallHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("umbrellasky"))
                Patch(typeof(Umbrella), "ShouldStartUsingUmbrella", new Type[] { typeof(Sim), typeof(Sim.WalkStyle) }, typeof(PwaSkyHook), "StartHook", "StartOrig");
        }

        static Type PwaInner(Type t, string action)
        {
            Type a = t.GetNestedType(action, kPwaAll);
            return a == null ? null : a.GetNestedType("Definition", kPwaAll);
        }

        static Type[] PwaArgs(Type target) { return new Type[] { typeof(Sim), target, typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }; }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Can this sky make anybody put up an umbrella? EA: rain and hail, and the sun by day.
        internal static bool PwaSky(Weather w, bool night) { return w == Weather.Rain || w == Weather.Hail || (w == Weather.Sunny && !night); }

        // ---- poolwarm ----------------------------------------------------------------------------------------------------

        static float PwaValue(CommodityChange c)
        {
            for (int i = 0; i < sPwaEntry.Count; i++) if (object.ReferenceEquals(sPwaEntry[i], c)) return sPwaValue[i];
            sPwaEntry.Add(c);
            sPwaValue.Add(c.ConstantChange);
            return c.ConstantChange;
        }

        // EA scores an action right after its test passed. So the test is the place to say whether winter counts for this pool: outside
        // EA's value, inside nothing. The entry is shared by all pools, so it is set each time; only this scoring reads it.
        static void PwaWinter(InteractionDefinition d, GameObject pool)
        {
            InteractionTuning t = AutonomyTuning.GetTuning(d.GetType().FullName, pool.GetType());
            if (t == null || t.mTradeoff == null || t.mTradeoff.mOutputs == null) return;
            CommodityChange c = null;
            foreach (CommodityChange x in t.mTradeoff.mOutputs) if (x.Commodity == CommodityKind.WinterAppropriateness) c = x;
            if (c == null) return;
            float ea = PwaValue(c);
            bool warm = !pool.IsOutside && ea != 0f;
            if (warm && SeasonsManager.Enabled && SeasonsManager.CurrentSeason == Season.Winter) warm = PwaTry("poolwarm", kPwaPool);
            else if (warm) return;  // in the other seasons nobody has this need, the entry counts for nothing
            float want = warm ? 0f : ea;
            if (c.ConstantChange != want) sPwaChange.SetValue(c, want);
            if (warm) PatchCounters()[kPwaPool + 1]++;
        }

        static bool PwaTest(bool passed, bool own, InteractionDefinition d, GameObject pool)
        {
            if (!passed || !own || pool == null) return passed;
            try { PwaWinter(d, pool); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPwaPool + 2]++; }
            return true;
        }

        public class PwaSwimHook
        {
            public bool TestHook(Sim a, Pool target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return PwaTest(TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback), isAutonomous, (InteractionDefinition)(object)this, target); }
            public bool TestOrig(Sim a, Pool target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class PwaDiveHook
        {
            public bool TestHook(Sim a, DivingBoard target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return PwaTest(TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback), isAutonomous, (InteractionDefinition)(object)this, target); }
            public bool TestOrig(Sim a, DivingBoard target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class PwaSlideHook
        {
            public bool TestHook(Sim a, WaterSlide target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return PwaTest(TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback), isAutonomous, (InteractionDefinition)(object)this, target); }
            public bool TestOrig(Sim a, WaterSlide target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class PwaFallHook
        {
            public bool TestHook(Sim a, PoolWaterfallBase target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return PwaTest(TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback), isAutonomous, (InteractionDefinition)(object)this, target); }
            public bool TestOrig(Sim a, PoolWaterfallBase target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- umbrellasky -------------------------------------------------------------------------------------------------

        // EA's answer is no whatever he carries. Not for vampires (their own rules, vampumbrella), nor when an umbrella is promised.
        static bool PwaNoUmbrella(Sim s)
        {
            return s != null && s.SimDescription != null && !s.UseUmbrellaNextChancePossible && !s.SimDescription.IsVampire && (!SeasonsManager.Enabled || !PwaSky(SeasonsManager.CurrentWeather, SimClock.IsNightTime()));
        }

        public class PwaSkyHook
        {
            public static bool StartHook(Sim sim, Sim.WalkStyle walkStyle)
            {
                if (!PwaNoUmbrella(sim)) return StartOrig(sim, walkStyle);
                if (!PwaTry("umbrellasky", kPwaSky)) return StartOrig(sim, walkStyle);
                PatchCounters()[kPwaSky + 1]++;
                return false;
            }
            public static bool StartOrig(Sim sim, Sim.WalkStyle walkStyle) { return false; }
        }
    }
}

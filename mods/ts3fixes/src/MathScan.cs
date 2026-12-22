using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Chance-scale fixes (docs/2028). EA hands a 0-1 chance to a 0-100 roll (or the reverse), or the wrong weight list
    // to a pick. Each fix is a base switch (default on, never a household, selected or unknown-scope Sim) and an `...hh`
    // switch (default on: each is an EA bug and the fix keeps EA's own path) that widens it to those Sims. simler90's
    // core has the same code [verified, decompiled]. Values are the shipped tuning XML (GameplayData.package). Rules:
    // MathScanCore.cs, tools/selftest/mathscan. No counters, nothing saved; the numbers are statics read by MathScanCheck.
    //
    // 1. consignfeedbackscale: ConsignmentRegister, PotionShopConsignmentRegister and BotShopRegister.OnDailyAlarm roll
    //    the positive-feedback reputation bonus of a sale with RandomUtil.InterpolatedChance (a 0-100 roll) between
    //    kQualityMinimum/MaximumChanceOfPositiveFeedback (shipped 0.2 and 0.6 in all three) or, for Born Salesman,
    //    TraitTuning.BornSalesmanQualityMinimum/MaximumChanceOfPositiveFeedback (0.3 and 0.7): 0.2% to 0.7%. Around
    //    EA's method the four values are percent; they are put back after it. Only active-household Sims roll.
    // 2. hecklefailscale: PerformanceCareer.ChanceOfHeckleFail is 0-1 (kChangeOfHeckleFail, shipped 0.1); FrontStageKit,
    //    GiantRingOfFire and BalancingBall add it as 10 points. SingerCareer.SingAGram.Run (2 rolls), BoxOfDanger.DoTrick
    //    .Run (2) and BoxOfMystery.PerformTrick (1) add it to a 0-100 chance: 0.1 points. The getter returns it x100
    //    while the performer's running interaction is one of those three.
    // 3. ufogemweights: CarUFO.TravelTo.GiveReward picks the gem with the 5 metal weights, so only the first 5 of the 10
    //    gems come, at the metal odds. Before EA's method a gem is drawn with kTravelToSpaceGemRewardWeights and the gem
    //    list EA indexes holds that gem in every slot; the list is put back after it.
    // 4. horsethoughtballoon: Sim.FeedHarvestable.StartFeedHarvestable rolls RandomChance01 (0-1) with
    //    kThoughtBalloonChance (shipped 75, a percent): always true. Around EA's method it is the fraction 0.75.
    public static partial class Fixes
    {
        static readonly Type[] sMthRegTypes = { typeof(ConsignmentRegister), typeof(PotionShopConsignmentRegister), typeof(BotShopRegister) };
        static readonly FieldInfo[] sMthRegMin = new FieldInfo[3], sMthRegMax = new FieldInfo[3];
        static readonly FieldInfo sMthHeckleK = typeof(PerformanceCareer).GetField("kChangeOfHeckleFail", kStaticAll);
        static readonly FieldInfo sMthUfoGuids = typeof(CarUFO).GetField("kTravelToSpaceGemRewardGuids", kStaticAll);
        static readonly FieldInfo sMthUfoWeights = typeof(CarUFO).GetField("kTravelToSpaceGemRewardWeights", kStaticAll);
        static readonly FieldInfo sMthBalloon = typeof(Sim.FeedHarvestable).GetField("kThoughtBalloonChance", kStaticAll);
        static readonly float[] sMthSaved = new float[4];
        static bool sMthConsActive, sMthUfoActive, sMthBalloonActive;
        static int sMthConsign, sMthHeckle, sMthUfo, sMthBalloonN, sMthErrors;
        static string sMthMissing = "";

        static void ApplyMathScan()
        {
            string missing = "";
            for (int i = 0; i < 3; i++)
            {
                sMthRegMin[i] = sMthRegTypes[i].GetField("kQualityMinimumChanceOfPositiveFeedback", kStaticAll);
                sMthRegMax[i] = sMthRegTypes[i].GetField("kQualityMaximumChanceOfPositiveFeedback", kStaticAll);
                if (sMthRegMin[i] == null || sMthRegMax[i] == null) missing += " " + sMthRegTypes[i].Name + ".kQuality*ChanceOfPositiveFeedback";
            }
            Type travel = typeof(CarUFO).GetNestedType("TravelTo", BindingFlags.NonPublic);
            if (travel == null) missing += " CarUFO.TravelTo";
            if (sMthUfoGuids == null || sMthUfoWeights == null) missing += " CarUFO.kTravelToSpaceGemReward*";
            if (sMthBalloon == null) missing += " Sim.FeedHarvestable.kThoughtBalloonChance";
            sMthMissing = missing;
            if (missing.Length != 0) AppliedLog().Add("mathscan: not found:" + missing);
            Patch(typeof(ConsignmentRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(MthConsignHook), "ConsignHook", "ConsignOrig");
            Patch(typeof(PotionShopConsignmentRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(MthConsignHook), "PotionHook", "PotionOrig");
            Patch(typeof(BotShopRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(MthConsignHook), "BotHook", "BotOrig");
            Patch(typeof(PerformanceCareer), "get_ChanceOfHeckleFail", Type.EmptyTypes, typeof(MthHeckleHook), "HeckleHook", "HeckleOrig");
            if (travel != null && sMthUfoGuids != null && sMthUfoWeights != null) Patch(travel, "GiveReward", Type.EmptyTypes, typeof(MthUfoHook), "RewardHook", "RewardOrig");
            if (sMthBalloon != null) Patch(typeof(Sim.FeedHarvestable), "StartFeedHarvestable", new Type[] { typeof(Sim), typeof(Sim), typeof(GameObject), typeof(StateMachineClient) }, typeof(MthBalloonHook), "StartHook", "StartOrig");
        }

        // ---- 1. consignfeedbackscale -------------------------------------------------------------------------------
        // The four chances of register i as percent while EA's daily alarm runs. EA rolls only for active-household Sims,
        // so both switches are needed. False: nothing changed. One alarm at a time (TraitTuning's pair is shared).
        static bool MthConsignBegin(int i)
        {
            if (sMthConsActive || !MathScanCore.Applies(ShortcutOn("consignfeedbackscale"), ShortcutOn("consignfeedbackscalehh"), true)) return false;
            FieldInfo fMin = sMthRegMin[i], fMax = sMthRegMax[i];
            if (fMin == null || fMax == null) return false;
            float min = (float)fMin.GetValue(null), max = (float)fMax.GetValue(null);
            float bMin = TraitTuning.BornSalesmanQualityMinimumChanceOfPositiveFeedback, bMax = TraitTuning.BornSalesmanQualityMaximumChanceOfPositiveFeedback;
            sMthSaved[0] = min; sMthSaved[1] = max; sMthSaved[2] = bMin; sMthSaved[3] = bMax;
            sMthConsActive = true;
            try
            {
                fMin.SetValue(null, MathScanCore.Percent(min));
                fMax.SetValue(null, MathScanCore.Percent(max));
                TraitTuning.BornSalesmanQualityMinimumChanceOfPositiveFeedback = MathScanCore.Percent(bMin);
                TraitTuning.BornSalesmanQualityMaximumChanceOfPositiveFeedback = MathScanCore.Percent(bMax);
            }
            catch (Exception) { MthConsignEnd(i); throw; }
            sMthConsign++;
            return true;
        }

        static void MthConsignEnd(int i)
        {
            sMthConsActive = false;
            TraitTuning.BornSalesmanQualityMinimumChanceOfPositiveFeedback = sMthSaved[2];
            TraitTuning.BornSalesmanQualityMaximumChanceOfPositiveFeedback = sMthSaved[3];
            try { sMthRegMin[i].SetValue(null, sMthSaved[0]); sMthRegMax[i].SetValue(null, sMthSaved[1]); }
            catch (Exception) { sMthErrors++; }
        }

        static bool MthConsignTry(int i)
        {
            bool on = false;
            try { on = MthConsignBegin(i); } catch (Exception) { sMthErrors++; on = false; }
            return on;
        }

        public class MthConsignHook
        {
            public static void ConsignHook()
            {
                bool on = MthConsignTry(0);
                if (!on) { ConsignOrig(); return; }
                try { ConsignOrig(); } finally { MthConsignEnd(0); }
            }
            public static void ConsignOrig() { } // receives ConsignmentRegister.OnDailyAlarm's original header

            public static void PotionHook()
            {
                bool on = MthConsignTry(1);
                if (!on) { PotionOrig(); return; }
                try { PotionOrig(); } finally { MthConsignEnd(1); }
            }
            public static void PotionOrig() { } // receives PotionShopConsignmentRegister.OnDailyAlarm's original header

            public static void BotHook()
            {
                bool on = MthConsignTry(2);
                if (!on) { BotOrig(); return; }
                try { BotOrig(); } finally { MthConsignEnd(2); }
            }
            public static void BotOrig() { } // receives BotShopRegister.OnDailyAlarm's original header
        }

        // ---- 2. hecklefailscale ------------------------------------------------------------------------------------
        // The getter is read at eight sites; the five 0-100 ones run inside these three interactions of the performer.
        static float MthHeckle(PerformanceCareer career, float ea)
        {
            if (!(ea > 0f) || career == null || !ShortcutOn("hecklefailscale")) return ea;
            SimDescription d = career.OwnerDescription;
            Sim s = d == null ? null : d.CreatedSim;
            if (s == null) return ea;
            InteractionInstance cur = s.CurrentInteraction;
            if (!(cur is SingerCareer.SingAGram) && !(cur is BoxOfDanger.DoTrick) && !(cur is BoxOfMystery.PerformTrick)) return ea;
            float want = MathScanCore.Percent(ea);
            if (want == ea || !MathScanCore.Applies(true, ShortcutOn("hecklefailscalehh"), IsPlayerSim(s))) return ea;
            sMthHeckle++;
            return want;
        }

        public class MthHeckleHook
        {
            public float HeckleHook()
            {
                float ea = HeckleOrig();
                try { return MthHeckle((PerformanceCareer)(object)this, ea); } catch (Exception) { sMthErrors++; return ea; }
            }
            public float HeckleOrig() { return 0f; } // receives PerformanceCareer.get_ChanceOfHeckleFail's original header
        }

        // ---- 3. ufogemweights --------------------------------------------------------------------------------------
        // The gem list as EA had it when the swap went in, null when nothing changed.
        static RockGemMetal[] MthUfoBegin(InteractionInstance ii)
        {
            if (sMthUfoActive || ii == null || !ShortcutOn("ufogemweights")) return null;
            RockGemMetal[] guids = sMthUfoGuids.GetValue(null) as RockGemMetal[];
            float[] weights = sMthUfoWeights.GetValue(null) as float[];
            if (guids == null || !MathScanCore.GemPickUsable(guids.Length, weights)) return null;
            if (!MathScanCore.Applies(true, ShortcutOn("ufogemweightshh"), IsPlayerSim(ii.InstanceActor))) return null;
            int pick = RandomUtil.GetWeightedIndex(weights);
            if (pick < 0 || pick >= guids.Length) return null;
            RockGemMetal[] one = new RockGemMetal[guids.Length];
            for (int k = 0; k < one.Length; k++) one[k] = guids[pick];
            sMthUfoGuids.SetValue(null, one);
            sMthUfoActive = true;
            sMthUfo++;
            return guids;
        }

        public class MthUfoHook
        {
            public void RewardHook()
            {
                RockGemMetal[] keep = null;
                try { keep = MthUfoBegin((InteractionInstance)(object)this); } catch (Exception) { sMthErrors++; keep = null; }
                if (keep == null) { RewardOrig(); return; }
                try { RewardOrig(); }
                finally { sMthUfoActive = false; sMthUfoGuids.SetValue(null, keep); }
            }
            public void RewardOrig() { } // receives CarUFO.TravelTo.GiveReward's original header
        }

        // ---- 4. horsethoughtballoon --------------------------------------------------------------------------------
        static bool MthBalloonBegin(Sim actor, Sim target, out float keep)
        {
            keep = 0f;
            if (sMthBalloonActive || !ShortcutOn("horsethoughtballoon")) return false;
            float v = (float)sMthBalloon.GetValue(null);
            float want = MathScanCore.Fraction(v);
            if (want == v) return false;
            if (!MathScanCore.Applies(true, ShortcutOn("horsethoughtballoonhh"), IsPlayerSim(actor) || IsPlayerSim(target))) return false;
            sMthBalloon.SetValue(null, want);
            keep = v;
            sMthBalloonActive = true;
            sMthBalloonN++;
            return true;
        }

        public class MthBalloonHook
        {
            public static void StartHook(Sim actor, Sim target, GameObject harvestable, StateMachineClient smc)
            {
                float keep = 0f;
                bool on = false;
                try { on = MthBalloonBegin(actor, target, out keep); } catch (Exception) { sMthErrors++; on = false; }
                if (!on) { StartOrig(actor, target, harvestable, smc); return; }
                try { StartOrig(actor, target, harvestable, smc); }
                finally { sMthBalloonActive = false; sMthBalloon.SetValue(null, keep); }
            }
            public static void StartOrig(Sim actor, Sim target, GameObject harvestable, StateMachineClient smc) { } // receives Sim.FeedHarvestable.StartFeedHarvestable's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string MthSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        static string MthVal(FieldInfo f)
        {
            object v = null;
            try { v = f == null ? null : f.GetValue(null); } catch (Exception) { v = null; }
            return v == null ? "?" : v.ToString();
        }

        static string MthLen(FieldInfo f)
        {
            Array a = null;
            try { a = f == null ? null : f.GetValue(null) as Array; } catch (Exception) { a = null; }
            return a == null ? "?" : a.Length.ToString();
        }

        // 'status': hooks in place (6 on a full install), per fix how often it acted this session (daily alarms run with
        // percent chances, heckle reads scaled, UFO rewards with the gem pick, horse balloons rolled as a fraction), then
        // the values the game loaded: consign min/max per register (Consignment, PotionShop, BotShop), Born Salesman
        // min/max, kChangeOfHeckleFail, UFO gem list / gem weights lengths, kThoughtBalloonChance.
        public static string MathScanCheck(string op)
        {
            if (op != "status") return "mathscan <status>";
            int hooks = EpSwapCount(typeof(MthConsignHook)) + EpSwapCount(typeof(MthHeckleHook)) + EpSwapCount(typeof(MthUfoHook)) + EpSwapCount(typeof(MthBalloonHook));
            string consign = "";
            for (int i = 0; i < 3; i++) consign += (i == 0 ? "" : ",") + MthVal(sMthRegMin[i]) + "/" + MthVal(sMthRegMax[i]);
            return "mathscan: status hooks=" + hooks + "/6 consignfeedbackscale=" + sMthConsign + " hecklefailscale=" + sMthHeckle
                + " ufogemweights=" + sMthUfo + " horsethoughtballoon=" + sMthBalloonN + " errors=" + sMthErrors
                + " not-found=" + (sMthMissing.Length == 0 ? "none" : sMthMissing.Trim())
                + " consign=" + consign + " bornsalesman=" + TraitTuning.BornSalesmanQualityMinimumChanceOfPositiveFeedback + "/" + TraitTuning.BornSalesmanQualityMaximumChanceOfPositiveFeedback
                + " heckle=" + MthVal(sMthHeckleK) + " ufo-gems=" + MthLen(sMthUfoGuids) + "/" + MthLen(sMthUfoWeights) + " balloon=" + MthVal(sMthBalloon)
                + " switches=" + MthSw("consignfeedbackscale") + MthSw("hecklefailscale") + MthSw("ufogemweights") + MthSw("horsethoughtballoon");
        }
    }
}

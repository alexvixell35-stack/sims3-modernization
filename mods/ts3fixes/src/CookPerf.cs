using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // canmakefacts + cleanupwasher (tunings kCanMakeFacts / kCleanUpWasher, default ON: performance with the same answers
    // inside one sim tick; docs/5702).
    //
    // canmakefacts [verified, decompiled Food.CanMake (10 args) and the 13-arg overload]: every call of the 10-arg CanMake
    // computes the closest fridge, the food processor test and four lot scans (LotHasUsableCounter / Stove / Microwave /
    // Grill, a filtered List each) and hands them to the 13-arg overload, which reads them only under
    // checkForStovesCountersEtc. It runs from the SpecificTest of every per-recipe pie entry (Fridge_Have, Stove_Have,
    // Microwave_Have, Grill_Have, FoodProcessor, TeppanyakiGrill, WoodFireOven, FutureFoodSynthesizer): a fridge pie with
    // ~40 recipes does ~240 lot scans and ~200 list allocations per click; the synthesizer and the store ovens pass
    // checkForStovesCountersEtc false and still pay all of them.
    // Fix: a swap of the 10-arg CanMake. With checkForStovesCountersEtc false it calls the 13-arg overload with no scans
    // (it never reads them then: same answer). Otherwise the facts are computed once per (lot, Sim) per sim tick and reused
    // for the other recipes of the same pie (EA's own Fridge_Have.AddInteractions does the same once per menu). The only
    // difference from EA: an object added, broken or freed in the same tick shows from the next tick.
    //
    // cleanupwasher [verified, decompiled ServingContainer.ServingContainer_CleanUp.Definition.Test]: the Clean Up test runs
    // for every dirty or spoiled dish, for every Sim, in every autonomy pass, and after EA's CanCleanUpOrRecycleTest builds
    // three filtered lists (Dishwasher, Sink, FutureFoodSynthesizer) just to see if one is usable.
    // Fix: a swap of that Test. "The lot has a usable washer" is computed once per lot per sim tick with an any-match walk
    // (no List) and reused for every dish; with a washer the hook returns EA's other two tests (CanCleanUpOrRecycleTest,
    // IsServiceableBySim) in EA's order; without one it runs EA's own body (which sets EA's greyed-out tooltip). Same
    // answers inside one tick.
    //
    // Counters: canmakefacts [47830] would (EA's scans, runtime switch off), [47831] answered with no scans (no tech check),
    // [47832] answered from the tick memo, [47833] memo fills, [47834] errors; cleanupwasher [47840] would, [47841] answered
    // from the tick memo, [47842] memo fills, [47843] errors. Check: CookPerfCheck (below).
    public static partial class Fixes
    {
        const int kCmkWould = 47830, kCmkNoScan = 47831, kCmkMemo = 47832, kCmkFill = 47833, kCmkErrors = 47834;
        const int kCuwWould = 47840, kCuwMemo = 47841, kCuwFill = 47842, kCuwErrors = 47843;

        static Type sCuwDef;

        static void ApplyCookPerf()
        {
            if (ShortcutOn("canmakefacts"))  // swaps Food.CanMake (10 args) only when on at load
                Patch(typeof(Food), "CanMake", new Type[] { typeof(Recipe), typeof(bool), typeof(bool), typeof(Recipe.MealTime), typeof(Recipe.MealRepetition),
                    typeof(Lot), typeof(Sim), typeof(Recipe.MealQuantity), typeof(int), typeof(GameObject) }, typeof(CmkHook), "CanMakeHook", "CanMakeOrig");
            if (ShortcutOn("cleanupwasher"))  // swaps ServingContainer_CleanUp.Definition.Test only when on at load
            {
                sCuwDef = typeof(ServingContainer.ServingContainer_CleanUp).GetNestedType("Definition", kInstAll);
                if (sCuwDef == null) { AppliedLog().Add("cleanupwasher: ServingContainer_CleanUp.Definition not found"); return; }
                Patch(sCuwDef, "Test", new Type[] { typeof(Sim), typeof(ServingContainer), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                    typeof(CuwHook), "TestHook", "TestOrig");
            }
        }

        // ---- shared tick memo ----
        static long sCpTick = long.MinValue;
        static readonly Dictionary<Lot, int> sCmkLot = new Dictionary<Lot, int>();      // bits: 1 counter, 2 stove, 4 microwave, 8 grill
        static readonly Dictionary<Sim, int> sCmkFp = new Dictionary<Sim, int>();       // 1 = no food processor near the closest fridge, 2 = one
        static readonly Dictionary<Lot, bool> sCuwLot = new Dictionary<Lot, bool>();

        static void CpTickCheck()
        {
            long t = SimClock.CurrentTicks;
            if (t == sCpTick) return;
            sCpTick = t;
            sCmkLot.Clear(); sCmkFp.Clear(); sCuwLot.Clear();
        }

        // Pure (also used by the check): EA's lotHasCounter argument from the facts.
        internal static bool CmkCounterArg(bool clickedFoodProcessor, bool fpNearFridge, bool allowFoodProcessor, bool lotHasCounter)
        {
            return ((clickedFoodProcessor || fpNearFridge) && allowFoodProcessor) || lotHasCounter;
        }

        static int CmkLotFacts(Lot lot)
        {
            int f;
            if (lot != null && sCmkLot.TryGetValue(lot, out f)) { PatchCounters()[kCmkMemo]++; return f; }
            f = (Food.LotHasUsableCounter(lot) ? 1 : 0) | (Food.LotHasUsableStove(lot) ? 2 : 0) | (Food.LotHasUsableMicrowave(lot) ? 4 : 0) | (Food.LotHasUsableGrill(lot) ? 8 : 0);
            if (lot != null) sCmkLot[lot] = f;
            PatchCounters()[kCmkFill]++;
            return f;
        }

        static bool CmkFpNearFridge(Sim sim)
        {
            int v;
            if (sim != null && sCmkFp.TryGetValue(sim, out v)) return v == 2;
            Fridge fridge = GlobalFunctions.GetClosestObject<Fridge>(sim, false, true, null, null);  // EA's call
            bool fp = FoodProcessor.LotHasUsableFoodProcessor(fridge);
            if (sim != null) sCmkFp[sim] = fp ? 2 : 1;
            return fp;
        }

        public static class CmkHook
        {
            public static Recipe.CanMakeFoodTestResult CanMakeHook(Recipe recipe, bool checkIngredients, bool checkForStovesCountersEtc, Recipe.MealTime mealTime,
                Recipe.MealRepetition repetition, Lot lotToMakeOn, Sim sim, Recipe.MealQuantity quantity, int cost, GameObject objectClickedOn)
            {
                bool fast = false;
                try
                {
                    if (!ShortcutOn("canmakefacts")) PatchCounters()[kCmkWould]++;
                    else if (recipe != null) fast = true;
                }
                catch (Exception) { PatchCounters()[kCmkErrors]++; }
                if (!fast) return CanMakeOrig(recipe, checkIngredients, checkForStovesCountersEtc, mealTime, repetition, lotToMakeOn, sim, quantity, cost, objectClickedOn);
                if (!checkForStovesCountersEtc)
                {
                    PatchCounters()[kCmkNoScan]++;  // the 13-arg overload reads the lot facts only under checkForStovesCountersEtc
                    return Food.CanMake(recipe, checkIngredients, false, mealTime, repetition, lotToMakeOn, sim, quantity, false, false, false, false, cost);
                }
                CpTickCheck();
                int f = CmkLotFacts(lotToMakeOn);
                bool clickedFp = objectClickedOn is FoodProcessor;
                bool fpFridge = !clickedFp && (f & 1) == 0 && recipe.AllowFoodProcessor && CmkFpNearFridge(sim);  // only read when it can matter
                bool counter = CmkCounterArg(clickedFp, fpFridge, recipe.AllowFoodProcessor, (f & 1) != 0);
                return Food.CanMake(recipe, checkIngredients, true, mealTime, repetition, lotToMakeOn, sim, quantity, counter, (f & 2) != 0, (f & 4) != 0, (f & 8) != 0, cost);
            }
            public static Recipe.CanMakeFoodTestResult CanMakeOrig(Recipe recipe, bool checkIngredients, bool checkForStovesCountersEtc, Recipe.MealTime mealTime,
                Recipe.MealRepetition repetition, Lot lotToMakeOn, Sim sim, Recipe.MealQuantity quantity, int cost, GameObject objectClickedOn)
            { return Recipe.CanMakeFoodTestResult.Fail_Other; } // receives Food.CanMake (10 args)'s original body
        }

        // ---- cleanupwasher ----
        static bool CuwDishwasherOk(Dishwasher o) { return o != null && !o.Repairable.Broken && !o.Charred; }  // EA's CheckDishwasher
        static bool CuwSinkOk(Sink o) { return o != null && !o.Repairable.Broken && !o.Charred; }  // EA's CheckSink
        static bool CuwSynthOk(FutureFoodSynthesizer o) { return o != null && !o.Charred; }  // EA's CheckFutureFoodSynthesizer

        // Any usable dishwasher, sink or synthesizer on the lot (EA's three predicates), no List.
        static bool CuwLotHasWasher(Lot lot)
        {
            bool b;
            if (sCuwLot.TryGetValue(lot, out b)) { PatchCounters()[kCuwMemo]++; return b; }
            b = false;
            foreach (Dishwasher o in lot.GetObjects<Dishwasher>()) if (CuwDishwasherOk(o)) { b = true; break; }
            if (!b) foreach (Sink o in lot.GetObjects<Sink>()) if (CuwSinkOk(o)) { b = true; break; }
            if (!b) foreach (FutureFoodSynthesizer o in lot.GetObjects<FutureFoodSynthesizer>()) if (CuwSynthOk(o)) { b = true; break; }
            sCuwLot[lot] = b;
            PatchCounters()[kCuwFill]++;
            return b;
        }

        public class CuwHook
        {
            public bool TestHook(Sim a, ServingContainer target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                int fast = 0;  // 0 = EA's body, 1 = washer known present
                try
                {
                    if (!ShortcutOn("cleanupwasher")) PatchCounters()[kCuwWould]++;
                    else if (a != null && target != null)
                    {
                        if (!ServingContainer.CanCleanUpOrRecycleTest(a, target, isAutonomous)) return false;  // EA's first test
                        Lot lot = target.LotCurrent;
                        if (a.Inventory != null && a.Inventory.Contains(target)) lot = a.LotCurrent;
                        CpTickCheck();
                        if (lot == null || CuwLotHasWasher(lot)) fast = 1;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCuwErrors]++; fast = 0; }
                if (fast == 1) return target.IsServiceableBySim(a);  // EA's last test
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, ServingContainer target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives the original Test
        }

        // CookPerfCheck run: the rule rows. result: two lines "canmakefacts result (switch on|off): would 47830=, noscan
        //   47831=, memo 47832=, fills 47833=, errors 47834=" and "cleanupwasher result (switch on|off): would 47840=, memo 47841=,
        //   fills 47842=, errors 47843=" (also to ts3native.log for the queues' logRequire).
        public static object CookPerfCheck(string what)
        {
            int[] c = PatchCounters();
            string l1 = "canmakefacts result (switch " + (ShortcutOn("canmakefacts") ? "on" : "off") + "): would 47830=" + c[kCmkWould] + ", noscan 47831=" + c[kCmkNoScan]
                + ", memo 47832=" + c[kCmkMemo] + ", fills 47833=" + c[kCmkFill] + ", errors 47834=" + c[kCmkErrors];
            string l2 = "cleanupwasher result (switch " + (ShortcutOn("cleanupwasher") ? "on" : "off") + "): would 47840=" + c[kCuwWould] + ", memo 47841=" + c[kCuwMemo]
                + ", fills 47842=" + c[kCuwFill] + ", errors 47843=" + c[kCuwErrors];
            if (what == "result") { DiagLine(l1); DiagLine(l2); return l1 + "\n" + l2; }
            if (what != "run") return "cookperf <run|result>";
            bool rows = CmkCounterArg(false, false, true, true) && CmkCounterArg(true, false, true, false) && CmkCounterArg(false, true, true, false)
                && !CmkCounterArg(true, true, false, false) && !CmkCounterArg(false, false, true, false);
            return "cookperf check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + l1 + "; " + l2;
        }
    }
}

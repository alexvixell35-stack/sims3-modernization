using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lotscanorder (tuning kLotScanOrder, ON by default, perf with EA's result; docs/3405).
    //
    // [verified, decompiled ServingContainer.PutAwayLeftovers.Definition.Test, CanContainerBePutAway, Cake /
    // WeddingCake.ObjectSpecificPutAwayLeftoverTest, GameObject.IsServiceableBySim] The test of Put Away Leftovers, run by
    // autonomy and the pie menu for every plate and platter on the lot, is a chain of pure checks that all must pass:
    // not on a picnic blanket or bake-sale table; a fridge on the plate's lot (LotCurrent.GetObjects<Fridge>(), a query
    // of the lot's objects that allocates an array); a cake must be started or spoiled; IsServiceableBySim; and
    // CanContainerBePutAway (not in use, cooking done, food left, not spoiled, served for cakes). The lot query comes
    // second, so it runs for every empty plate and finished platter, the common case after a meal.
    // Fix: a swap of Definition.Test (installed only when the switch is on at load). It runs the cheap checks first
    // (parent, cake, IsServiceableBySim, CanContainerBePutAway; none of them writes anything or sets the tooltip, EA sets
    // no tooltip in this test). When one fails, the answer is false, as EA's would be. When all pass, EA's body runs as is
    // (the cheap checks again, then the fridge query). Same result in every case; only the lot query is skipped.
    // Not changed (lead "whole-lot scans before cheap tests"): ServingContainer_CleanUp and Hamper.DoLaundry put
    // IsServiceableBySim last, but it fails only for a service Sim on duty and the scan stops at the first non-empty
    // query (a dishwasher or sink on nearly every lot); PetFood, ToyBoxToy, StuffedAnimal and WashingMachine already test
    // first or have nothing cheaper after the scan (docs/3405 §5).
    //
    // Counters: [34050] would (lot queries a cheap check would have skipped, runtime switch off), [34051] fixed (lot
    // queries skipped), [34052] errors (EA's body then runs). 34053-34059 spare. Check: LotScanOrderChecks.cs.
    public static partial class Fixes
    {
        const int kLsoWould = 34050, kLsoFixed = 34051, kLsoErrors = 34052;
        static readonly int kSwLotScanOrder = SwSlot("lotscanorder");

        static void ApplyLotScanOrder()
        {
            if (!ShortcutOn("lotscanorder")) return;
            Type def = typeof(ServingContainer.PutAwayLeftovers).GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public);
            if (def == null) { AppliedLog().Add("lotscanorder: PutAwayLeftovers.Definition not found, not patched"); return; }
            Patch(def, "Test", new Type[] { typeof(Sim), typeof(ServingContainer), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                typeof(LsoHook), "TestHook", "TestOrig");
        }

        // The cheap part of EA's test, in EA's terms. False = EA's test answers false. Public: the repro reads it.
        public static bool LsoCheapPass(Sim a, ServingContainer target)
        {
            if (target.Parent is PicnicBlanket || target.Parent is BakeSaleTable) return false;
            Cake cake = target as Cake;
            if (cake != null && !cake.CakeStarted && !cake.IsSpoiled) return false;
            if (!target.IsServiceableBySim(a)) return false;
            return ServingContainer.PutAwayLeftovers.CanContainerBePutAway(target);
        }

        public class LsoHook
        {
            public bool TestHook(Sim a, ServingContainer target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                try
                {
                    if (a != null && target != null && target.LotCurrent != null && !LsoCheapPass(a, target))
                    {
                        if (SwOn(kSwLotScanOrder)) { PatchCounters()[kLsoFixed]++; return false; }
                        PatchCounters()[kLsoWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLsoErrors]++; }
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, ServingContainer target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives PutAwayLeftovers.Definition.Test's body
        }
    }
}

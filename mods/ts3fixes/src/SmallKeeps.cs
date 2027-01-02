using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2328:
    //   birthdaynotice: NRaas Overwatch cancels the age alarms of everybody who is too young to age, every four hours. That takes away EA's notices for the days before a birthday
    //     and, with agingalarmcancel, for the days before a graduation. Both are armed just after midnight for the morning.
    //   lifefruitseed: unicorn fertilizer can turn a plant into a Life Fruit plant. EA destroys the seed right after it planted it, and a plant without its seed is deleted at the next load.
    public static partial class Fixes
    {
        static bool sSkTried, sSkCheck;
        static FieldInfo sSkMagic;
        static readonly FieldInfo sSkEarly = typeof(AgingState).GetField("AgeTransitionEarlyMessageAlarm", kInstAll);
        static readonly FieldInfo sSkGrad = typeof(AgingState).GetField("GraduationEarlyMessageAlarm", kInstAll);

        static void ApplySmallKeeps()
        {
            World.OnWorldLoadFinishedEventHandler += SkLoaded;
            if (sSkGrad != null && sSkEarly != null) Patch(typeof(AgingManager), "CancelAgingAlarmsForSim", new Type[] { typeof(AgingState) }, typeof(SkCancelHook), "CancelHook", "CancelOrig");
            Patch(typeof(Plant), "IsDataValid", Type.EmptyTypes, typeof(SkPlantHook), "ValidHook", "ValidOrig");
            Type feed = typeof(Plant).GetNestedType("DoFertilize", BindingFlags.NonPublic);
            sSkMagic = feed == null ? null : feed.GetField("mTurnIntoMagicFruit", kInstAll);
            if (sSkMagic == null) { AppliedLog().Add("lifefruitseed: Plant.DoFertilize.mTurnIntoMagicFruit not found, not patched"); return; }
            Patch(typeof(Plant).GetNestedType("DoFertilize", BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(SkFeedHook), "RunHook", "RunOrig");
        }

        static void SkLoaded(object sender, EventArgs e)
        {
            if (sSkTried) return;
            sSkTried = true;
            Assembly mod = GameAssembly("NRaasOverwatch");
            Type aging = mod == null ? null : mod.GetType("NRaas.OverwatchSpace.Loadup.CleanupAging");
            if (aging != null) Patch(aging, "OnCheckAging", Type.EmptyTypes, typeof(SkCheckHook), "CheckHook", "CheckOrig");
        }

        public class SkCheckHook
        {
            protected static void CheckHook()
            {
                sSkCheck = ShortcutOn("birthdaynotice");
                try { CheckOrig(); }
                finally { sSkCheck = false; }
            }

            protected static void CheckOrig() { } // receives Overwatch's CleanupAging.OnCheckAging
        }

        public class SkCancelHook
        {
            internal void CancelHook(AgingState agingState)
            {
                if (!sSkCheck || agingState == null) { CancelOrig(agingState); return; }
                object birthday = sSkEarly.GetValue(agingState), graduation = sSkGrad.GetValue(agingState);
                sSkEarly.SetValue(agingState, AlarmHandle.kInvalidHandle);
                sSkGrad.SetValue(agingState, AlarmHandle.kInvalidHandle);
                try { CancelOrig(agingState); }
                finally { sSkEarly.SetValue(agingState, birthday); sSkGrad.SetValue(agingState, graduation); }
            }

            internal void CancelOrig(AgingState agingState) { } // receives AgingManager.CancelAgingAlarmsForSim
        }

        // A Life Fruit plant whose seed is gone gets a new one, kept out of the world as Plant.OnCreation does.
        static void SkSeed(Plant plant)
        {
            if (plant.PlantDef == null || plant.Seed != null && !plant.Seed.HasBeenDestroyed) return;
            IngredientData data;
            if (!IngredientData.NameToDataMap.TryGetValue("Lifefruit", out data)) return;
            Ingredient seed = Ingredient.Create(data);
            if (seed == null) return;
            PlantDefinition def = PlantHelper.GetPlantDefinition(seed);
            if (def == null || def.PlantName != plant.PlantDef.PlantName) { seed.Destroy(); return; }
            seed.SetPosition(plant.Position);
            seed.RemoveFromWorld();
            plant.Seed = seed;
        }

        public class SkPlantHook
        {
            // EA's check at the end of a load; a plant that fails it is deleted. This helps the plants made before the fix.
            public bool ValidHook()
            {
                if (ShortcutOn("lifefruitseed")) SkSeed((Plant)(object)this);
                return ValidOrig();
            }

            public bool ValidOrig() { return true; } // receives Plant.IsDataValid
        }

        public class SkFeedHook
        {
            protected bool RunHook()
            {
                bool done = RunOrig();
                Plant old = ((InteractionInstance)(object)this).Target as Plant;
                if (old != null && old.LotCurrent != null && (bool)sSkMagic.GetValue(this) && ShortcutOn("lifefruitseed"))
                    foreach (Plant p in old.LotCurrent.GetObjects<Plant>()) if (p != old && (p.Position - old.Position).LengthSqr() < 0.25f) SkSeed(p);
                return done;
            }

            protected bool RunOrig() { return false; } // receives Plant.DoFertilize.Run
        }
    }
}

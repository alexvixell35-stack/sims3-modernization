using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI;
using CollectionHelperSearchType = Sims3.Gameplay.Abstracts.SpawnerBase.CollectionHelperSearchType;

namespace Ts3Fixes
{
    // Gardening (docs/8001). Eleven switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    // Counters: would / fixed / errors.
    //   roommatetend   [68020-68022] "Ask roommate to tend plants" sends them to the first plant of the lot, needed or not.
    //   dormantchain   [68023-68025] tending, watering and fertilizing pick a dormant plant next, which the order then refuses.
    //   neighborwater  [68026-68028] EA's daily "neighbour waters the garden" never finds a plant: NPC soil is always wet.
    //   harvestquality [68029-68031] the Efficient chip and the Science skill raise the quality of a class a harvest never is.
    //   waterkeepmost  [68032-68034] rain, the Garden Station and a unicorn lower the water of a Master Farmer's plant.
    //   waterfloor     [68035-68037] a neglected plant's water falls without end, so watering takes longer than tuned.
    //   seedpickeven   [68038-68040] a random seed after a run of mushrooms comes up more; a mushroom roll can give a Death Flower.
    //   seedhelperall  [68041-68043] the collection helper does not show a spawner with a Money Tree or Death Flower seed.
    //   plantseedkeep  [68044-68046] a planting order that fails destroys the seed, or frees the seed of an earlier order.
    //   compostquality [68047-68049] the Garden Station's compost ignores the quality of what is put in.
    //   roommatemeal   [68050-68052] "Ask roommate to make a meal" takes the first fridge, broken or in use.
    public static partial class Fixes
    {
        const int kGrdMate = 68020, kGrdDorm = 68023, kGrdNear = 68026, kGrdQual = 68029, kGrdKeep = 68032, kGrdFloor = 68035, kGrdEven = 68038, kGrdHelp = 68041,
            kGrdSeed = 68044, kGrdComp = 68047, kGrdMeal = 68050;
        const BindingFlags kGrdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kGrdFull = 100f, kGrdEmpty = -100f;  // Plant.GetWaterDuration's scale: (100 - level) / 200
        static readonly Type sGrdAsk = typeof(RoommateManager.AskRoommateTo).GetNestedType("Definition", kGrdAll), sGrdWaterDef = typeof(Plant.WaterPlant).GetNestedType("Definition", kGrdAll),
            sGrdFertDef = typeof(Plant.OptimumFertilizePlant).GetNestedType("Definition", kGrdAll),
            sGrdBless = typeof(OccultUnicorn).GetNestedType("UnicornBlessPlant", kGrdAll);
        static readonly FieldInfo sGrdChore = sGrdAsk == null ? null : sGrdAsk.GetField("mChoreType", kGrdAll), sGrdDormant = typeof(Plant).GetField("mDormant", kGrdAll),
            sGrdSet = typeof(ObjectSpawner).GetField("mObjectSet", kGrdAll), sGrdTarget = typeof(PlantObject).GetField("mCurrentTarget", kGrdAll);
        static readonly MethodInfo sGrdAffected = typeof(GardenStation).GetMethod("GetAffectedPlants", kGrdAll);
        static readonly FieldInfo sGrdRoom = typeof(GardenStation).GetField("kMaxObjectsInInventory", kGrdAll);

        static bool GrdAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static bool GrdHas(string sw, params MemberInfo[] m)
        {
            if (Array.IndexOf(m, null) < 0) return true;
            AppliedLog().Add(sw + ": a member of EA's class was not found, not patched");
            return false;
        }

        // ---- pure rules (rows in GardenFixesChecks.cs) ----
        // the water level after something watered the plant: never less than before
        internal static float GrdKept(float before, float after) { return after == kGrdFull && before > kGrdFull ? before : after; }
        // which entry of the random table is meant: EA's roll over both lists, but a mushroom roll never leaves the ingredients
        internal static bool GrdFromObjects(int roll, int ingredients, bool mushroom) { return !mushroom && roll >= ingredients; }

        static void ApplyGardenFixes()
        {
            Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
            if (ShortcutOn("roommatetend") && GrdHas("roommatetend", sGrdAsk, sGrdChore, sGrdDormant))
            {
                Patch(typeof(SocialCallback), "OnAskRoommateToAccepted", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(GrdMateHook), "MateHook", "MateOrig");
                Patch(sGrdAsk, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), tip }, typeof(GrdAskHook), "AskHook", "AskOrig");
            }
            if (ShortcutOn("roommatemeal") && GrdHas("roommatemeal", sGrdAsk, sGrdChore))
                Patch(typeof(SocialCallback), "OnAskRoommateToAccepted", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(GrdMealHook), "MealHook", "MealOrig");
            if (ShortcutOn("dormantchain") && GrdHas("dormantchain", sGrdWaterDef, sGrdFertDef, sGrdDormant))
            {
                Patch(typeof(Plant), "WaterTestCommon", new Type[] { typeof(Plant), typeof(Sim) }, typeof(GrdDormHook), "WaterHook", "WaterOrig");
                Patch(typeof(Plant), "TendTest", new Type[] { typeof(Plant), typeof(Sim) }, typeof(GrdDormHook), "TendHook", "TendOrig");
                Patch(typeof(Plant), "OptimumFertilizeTest", new Type[] { typeof(Plant), typeof(Sim) }, typeof(GrdDormHook), "BotHook", "BotOrig");
                Patch(typeof(Plant.FertilizePlant), "CanActorFertilize", new Type[] { typeof(Plant), typeof(Sim) }, typeof(GrdDormHook), "FertHook", "FertOrig");
                Patch(sGrdWaterDef, "Test", new Type[] { typeof(Sim), typeof(Plant), typeof(bool), tip }, typeof(GrdWaterDefHook), "DefHook", "DefOrig");
                Patch(sGrdFertDef, "Test", new Type[] { typeof(Sim), typeof(Plant), typeof(bool), tip }, typeof(GrdFertDefHook), "DefHook", "DefOrig");
                Patch(typeof(Plant.FertilizePlant), "FertilizeTest", new Type[] { typeof(Sim), typeof(Plant), typeof(bool), tip }, typeof(GrdFertTestHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("neighborwater") && GrdHas("neighborwater", sGrdDormant))
            {
                Patch(typeof(Lot), "MakeSimGardenOutside", new Type[] { typeof(Sim) }, typeof(GrdNearHook), "NearHook", "NearOrig");
                Patch(typeof(Plant), "WaterTestCommon", new Type[] { typeof(Plant), typeof(Sim) }, typeof(GrdWetHook), "WetHook", "WetOrig");
                Patch(typeof(Plant.WaterPlant), "Run", Type.EmptyTypes, typeof(GrdWaterRunHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("harvestquality"))
            {
                Patch(typeof(HarvestPlant), "PostHarvestHarvestable", new Type[] { typeof(Sim), typeof(GameObject) }, typeof(GrdQualHook), "PostHook", "PostOrig");
                Patch(typeof(HarvestPlant), "ManipulateHarvestable", new Type[] { typeof(Sim), typeof(GameObject) }, typeof(GrdQualHook), "SkillHook", "SkillOrig");
            }
            if (ShortcutOn("waterkeepmost"))
            {
                Patch(typeof(Plant), "EvaluatePlantGrowth", Type.EmptyTypes, typeof(GrdRainHook), "RainHook", "RainOrig");
                if (GrdHas("waterkeepmost", sGrdAffected))
                {
                    Patch(typeof(GardenStation), "DoSprinklers", Type.EmptyTypes, typeof(GrdStationHook), "SprinkleHook", "SprinkleOrig");
                    Patch(typeof(GardenStation), "DoSprinklers", new Type[] { typeof(Sim) }, typeof(GrdStationHook), "OrderHook", "OrderOrig");
                }
                if (GrdHas("waterkeepmost", sGrdBless)) Patch(sGrdBless, "RunBehavior", Type.EmptyTypes, typeof(GrdBlessHook), "BlessHook", "BlessOrig");
            }
            if (ShortcutOn("waterfloor")) Patch(typeof(Plant), "EvaluatePlantGrowth", Type.EmptyTypes, typeof(GrdFloorHook), "FloorHook", "FloorOrig");
            if (ShortcutOn("seedpickeven"))
                Patch(typeof(PlantHelper), "CreateRandomPlantables", new Type[] { typeof(List<IngredientData>), typeof(List<PlantableNonIngredientData>), typeof(Quality), typeof(bool), typeof(bool), typeof(PlayerDisclosure), typeof(int) },
                    typeof(GrdEvenHook), "EvenHook", "EvenOrig");
            if (ShortcutOn("seedhelperall") && GrdHas("seedhelperall", sGrdSet)) Patch(typeof(SeedSpawnerRarity), "get_SpawnerType", Type.EmptyTypes, typeof(GrdHelpHook), "TypeHook", "TypeOrig");
            if (ShortcutOn("plantseedkeep") && GrdHas("plantseedkeep", sGrdTarget))
            {
                Patch(typeof(PlantObject), "UnreservePlantablePlantingFailed", new Type[] { typeof(IGameObject), typeof(Sim), typeof(PlantInteractionType) }, typeof(GrdSeedHook), "FreeHook", "FreeOrig");
                Patch(typeof(PlantObject), "ReservePlantable", Type.EmptyTypes, typeof(GrdReserveHook), "ReserveHook", "ReserveOrig");
            }
            if (ShortcutOn("compostquality") && GrdHas("compostquality", sGrdRoom))
                Patch(typeof(GardenStation), "GetFertilizerInfo", new Type[] { typeof(float).MakeByRefType(), typeof(int).MakeByRefType() }, typeof(GrdCompHook), "InfoHook", "InfoOrig");
        }

        static bool GrdDormant(Plant p) { return (bool)sGrdDormant.GetValue(p); }

        // ---- roommatetend ----
        static bool GrdTendable(Plant p, Sim mate)
        {
            if (p == null || !p.InWorld || GrdDormant(p)) return false;
            // EA's order to water teaches the skill first (WaterPlant.Run); the tend order asks for it and the roommate just stands there
            return Plant.TendTest(p, mate) || mate.SkillManager.GetElement(SkillNames.Gardening) == null && Plant.WaterTestDisregardGardeningSkill(p, mate);
        }
        static string GrdChoreOf(object definition) { return sGrdAsk.IsInstanceOfType(definition) ? sGrdChore.GetValue(definition).ToString() : ""; }
        public class GrdMateHook
        {
            public static void MateHook(Sim actor, Sim mate, string name, ActiveTopic topic, InteractionInstance i)
            {
                if (GrdChoreOf(i.InteractionDefinition) == "TendToPlants" && mate.LotHome != null)
                {
                    Plant[] all = mate.LotHome.GetObjects<Plant>();
                    bool teach = mate.SkillManager.GetElement(SkillNames.Gardening) == null;
                    if (all.Length > 0 && (teach || GrdDormant(all[0]) || !Plant.TendTest(all[0], mate)))
                    {
                        List<Plant> needy = new List<Plant>();
                        foreach (Plant p in all) if (GrdTendable(p, mate)) needy.Add(p);
                        Plant best = needy.Count == 0 ? null : GlobalFunctions.GetClosestObject(needy, mate);
                        if (best != null && GrdAct("roommatetend", kGrdMate))
                        {
                            if (teach) mate.SkillManager.AddElement(SkillNames.Gardening);
                            InteractionInstance tend = Plant.TendGarden<Plant>.Singleton.CreateInstance(best, mate, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
                            if (tend != null) mate.InteractionQueue.PushAsContinuation(tend, true);
                            return;
                        }
                    }
                }
                MateOrig(actor, mate, name, topic, i);
            }
            public static void MateOrig(Sim actor, Sim mate, string name, ActiveTopic topic, InteractionInstance i) { }
        }
        public class GrdAskHook
        {
            public bool AskHook(Sim a, Sim mate, bool auto, ref GreyedOutTooltipCallback tip)
            {
                bool ok = AskOrig(a, mate, auto, ref tip);
                if (!ok || GrdChoreOf(this) != "TendToPlants") return ok;
                foreach (Plant p in mate.LotHome.GetObjects<Plant>()) if (GrdTendable(p, mate)) return true;
                return !GrdAct("roommatetend", kGrdMate);  // EA asked whether the asker could do it
            }
            public bool AskOrig(Sim a, Sim mate, bool auto, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- roommatemeal ----
        static bool GrdKitchenOk(IFoodPrepObject f)
        {
            GameObject g = f as GameObject;
            return g != null && !g.InUse && !g.Charred && (g.Repairable == null || !g.Repairable.Broken);
        }
        public class GrdMealHook
        {
            public static void MealHook(Sim actor, Sim mate, string name, ActiveTopic topic, InteractionInstance i)
            {
                if (GrdChoreOf(i.InteractionDefinition) == "MakeMeal" && mate.LotHome != null)
                {
                    IFoodPrepObject[] all = mate.LotHome.GetObjects<IFoodPrepObject>();
                    if (all.Length > 1 && !GrdKitchenOk(all[0]))
                        foreach (IFoodPrepObject f in all)
                        {
                            if (!GrdKitchenOk(f)) continue;
                            if (!GrdAct("roommatemeal", kGrdMeal)) break;
                            InteractionInstance cook = f.CreatePrepareFoodInteraction(mate, null, false, Recipe.MealQuantity.Group, Recipe.MealDestination.SurfaceAndCallToMeal);
                            if (cook == null) continue;
                            mate.InteractionQueue.PushAsContinuation(cook, true);
                            return;
                        }
                }
                MealOrig(actor, mate, name, topic, i);
            }
            public static void MealOrig(Sim actor, Sim mate, string name, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- dormantchain ----
        // The menu tests call these same methods and then grey the entry out with "dormant": inside them EA's answer stays.
        static int sGrdMenu;
        static bool GrdAsleep(bool ea, Plant p) { return ea && !(sGrdMenu == 0 && GrdDormant(p) && GrdAct("dormantchain", kGrdDorm)); }
        public class GrdDormHook
        {
            public static bool WaterHook(Plant p, Sim s) { return GrdAsleep(WaterOrig(p, s), p); }
            public static bool WaterOrig(Plant p, Sim s) { return false; }
            public static bool TendHook(Plant p, Sim s) { return GrdAsleep(TendOrig(p, s), p); }
            public static bool TendOrig(Plant p, Sim s) { return false; }
            public static bool BotHook(Plant p, Sim s) { return GrdAsleep(BotOrig(p, s), p); }
            public static bool BotOrig(Plant p, Sim s) { return false; }
            public static bool FertHook(Plant p, Sim s) { return GrdAsleep(FertOrig(p, s), p); }
            public static bool FertOrig(Plant p, Sim s) { return false; }
        }
        public class GrdWaterDefHook
        {
            public bool DefHook(Sim a, Plant p, bool auto, ref GreyedOutTooltipCallback tip) { sGrdMenu++; try { return DefOrig(a, p, auto, ref tip); } finally { sGrdMenu--; } }
            public bool DefOrig(Sim a, Plant p, bool auto, ref GreyedOutTooltipCallback tip) { return false; }
        }
        public class GrdFertDefHook
        {
            public bool DefHook(Sim a, Plant p, bool auto, ref GreyedOutTooltipCallback tip) { sGrdMenu++; try { return DefOrig(a, p, auto, ref tip); } finally { sGrdMenu--; } }
            public bool DefOrig(Sim a, Plant p, bool auto, ref GreyedOutTooltipCallback tip) { return false; }
        }
        public class GrdFertTestHook
        {
            public static bool TestHook(Sim a, Plant p, bool auto, ref GreyedOutTooltipCallback tip) { sGrdMenu++; try { return TestOrig(a, p, auto, ref tip); } finally { sGrdMenu--; } }
            public static bool TestOrig(Sim a, Plant p, bool auto, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- neighborwater ----
        static readonly Dictionary<Sim, Plant> sGrdAmbient = new Dictionary<Sim, Plant>();  // who waters which wet plant right now
        static bool GrdAmbientOk(Plant p, Sim s)
        {
            return p.InWorld && p.Alive && !GrdDormant(p) && p.GetSoil() != null && PlantHelper.IsLotAutoPlantGrow(p.LotCurrent) && p.LotCurrent.CanSimTreatAsHome(s);
        }
        public class GrdNearHook
        {
            public void NearHook(Sim s)
            {
                int had = s.InteractionQueue.Count;
                NearOrig(s);
                Lot lot = (Lot)(object)this;
                if (s.InteractionQueue.Count > had || lot.LotType == LotType.Tutorial || HouseholdExempt(s)) return;
                List<Plant> all = new List<Plant>();
                foreach (Plant p in lot.GetObjects<Plant>()) if (GrdAmbientOk(p, s)) all.Add(p);
                Plant best = all.Count == 0 ? null : GlobalFunctions.GetClosestObject(all, s);
                // only where somebody can see it: no walk is started on a lot out of view
                if (best == null || UfGoalUnseen(best.Position) || !GrdAct("neighborwater", kGrdNear)) return;
                if (sGrdAmbient.Count > 32) sGrdAmbient.Clear();
                sGrdAmbient[s] = best;
                s.InteractionQueue.Add(Plant.WaterPlant.Singleton.CreateInstance(best, s, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, false));
            }
            public void NearOrig(Sim s) { }
        }
        public class GrdWetHook
        {
            public static bool WetHook(Plant p, Sim s)
            {
                if (WetOrig(p, s)) return true;
                Plant mine;
                return sGrdAmbient.Count > 0 && s != null && sGrdAmbient.TryGetValue(s, out mine) && mine == p && GrdAmbientOk(p, s);
            }
            public static bool WetOrig(Plant p, Sim s) { return false; }
        }
        public class GrdWaterRunHook
        {
            public bool RunHook()
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor;
                try { return RunOrig(); }
                finally { if (s != null) sGrdAmbient.Remove(s); }
            }
            public bool RunOrig() { return false; }
        }

        // ---- harvestquality ----
        // one step up, as HorticultureExperiment does it: on the plant part when there is one, that is what GetQuality reads
        static bool GrdRaise(GameObject picked)
        {
            PlantableComponent part = picked.Plantable;
            if (part == null) return false;
            Quality q = Plant.GetQuality(part.QualityLevel);
            if (q < Quality.Horrifying || q >= Quality.Perfect || !GrdAct("harvestquality", kGrdQual)) return false;
            part.QualityLevel = Plant.GetQualityLevelMedian(q + 1);
            return true;
        }
        public class GrdQualHook
        {
            public void PostHook(Sim s, GameObject picked)
            {
                if (picked != null && s.TraitManager.HasElement(TraitNames.EfficientChip)) GrdRaise(picked);
                PostOrig(s, picked);
            }
            public void PostOrig(Sim s, GameObject picked) { }
            public void SkillHook(Sim s, GameObject picked)
            {
                SkillOrig(s, picked);
                if (picked == null || picked is HarvestPlant || picked.Plantable == null || !GameUtils.IsInstalled(ProductVersion.EP9)) return;
                ScienceSkill skill = s.SkillManager.GetSkill<ScienceSkill>(SkillNames.Science);
                if (skill != null && RandomUtil.RandomChance01(ScienceSkill.kQualityBoostRateGardening[skill.SkillLevel])) GrdRaise(picked);
            }
            public void SkillOrig(Sim s, GameObject picked) { }
        }

        // ---- waterkeepmost / waterfloor ----
        static void GrdKeep(Plant p, float before)
        {
            if (p == null || p.HasBeenDestroyed) return;
            float now = p.WaterLevel, kept = GrdKept(before, now);
            if (kept != now && GrdAct("waterkeepmost", kGrdKeep)) p.WaterLevel = kept;
        }
        public class GrdRainHook
        {
            public void RainHook() { Plant p = (Plant)(object)this; float before = p.WaterLevel; RainOrig(); if (before > kGrdFull) GrdKeep(p, before); }
            public void RainOrig() { }
        }
        static List<KeyValuePair<Plant, float>> GrdHigh(GardenStation g)
        {
            List<KeyValuePair<Plant, float>> high = new List<KeyValuePair<Plant, float>>();
            foreach (Plant p in (List<Plant>)sGrdAffected.Invoke(g, null)) if (p.WaterLevel > kGrdFull) high.Add(new KeyValuePair<Plant, float>(p, p.WaterLevel));
            return high;
        }
        static void GrdKeepAll(List<KeyValuePair<Plant, float>> high) { foreach (KeyValuePair<Plant, float> k in high) GrdKeep(k.Key, k.Value); }
        public class GrdStationHook
        {
            public void SprinkleHook() { List<KeyValuePair<Plant, float>> high = GrdHigh((GardenStation)(object)this); SprinkleOrig(); GrdKeepAll(high); }
            public void SprinkleOrig() { }
            public void OrderHook(Sim s) { List<KeyValuePair<Plant, float>> high = GrdHigh((GardenStation)(object)this); OrderOrig(s); GrdKeepAll(high); }
            public void OrderOrig(Sim s) { }
        }
        public class GrdBlessHook
        {
            public void BlessHook()
            {
                Plant p = ((InteractionInstance)(object)this).Target as Plant;
                float before = p == null ? 0f : p.WaterLevel;
                BlessOrig();
                if (before > kGrdFull) GrdKeep(p, before);
            }
            public void BlessOrig() { }
        }
        public class GrdFloorHook
        {
            public void FloorHook()
            {
                FloorOrig();
                Plant p = (Plant)(object)this;
                if (!p.HasBeenDestroyed && p.WaterLevel < kGrdEmpty && GrdAct("waterfloor", kGrdFloor)) p.WaterLevel = kGrdEmpty;
            }
            public void FloorOrig() { }
        }

        // ---- seedpickeven ----
        static bool GrdSpawnsNow(IngredientData d, bool mushroom)
        {
            if (d.IsMushrooms != mushroom) return false;
            if (!mushroom) return true;
            return (!d.SpawnAtNightOnly || SimClock.IsNightTime()) && !(d.SpawnInLunarCycle == "full" && World.GetLunarPhase() != 0);
        }
        public class GrdEvenHook
        {
            public static List<IGameObject> EvenHook(List<IngredientData> plants, List<PlantableNonIngredientData> objects, Quality q, bool seed, bool mushroom, PlayerDisclosure known, int count)
            {
                List<IngredientData> fit = new List<IngredientData>();
                foreach (IngredientData d in plants) if (GrdSpawnsNow(d, mushroom)) fit.Add(d);
                // nothing to skip: EA's pick is even
                if (count <= 0 || fit.Count == plants.Count && !(mushroom && objects.Count > 0) || !GrdAct("seedpickeven", kGrdEven)) return EvenOrig(plants, objects, q, seed, mushroom, known, count);
                List<IGameObject> made = new List<IGameObject>();
                for (int i = 0; i < count; i++)
                {
                    // the share of the two lists stays EA's
                    int roll = RandomUtil.GetInt(0, plants.Count + objects.Count - 1);
                    IGameObject o = null;
                    if (GrdFromObjects(roll, plants.Count, mushroom)) o = PlantableNonIngredient.Create(objects[roll - plants.Count], q, seed, known);
                    else if (fit.Count > 0) { IngredientData d = RandomUtil.GetRandomObjectFromList(fit); o = Ingredient.Create(d, q, seed, d.IsMushrooms, known); }
                    if (o != null && !(o is FailureObject)) made.Add(o);
                }
                return made;
            }
            public static List<IGameObject> EvenOrig(List<IngredientData> plants, List<PlantableNonIngredientData> objects, Quality q, bool seed, bool mushroom, PlayerDisclosure known, int count) { return null; }
        }

        // ---- seedhelperall ----
        public class GrdHelpHook
        {
            public CollectionHelperSearchType TypeHook()
            {
                CollectionHelperSearchType t = TypeOrig();
                if ((t & CollectionHelperSearchType.kSeeds) != 0) return t;
                System.Collections.IDictionary set = (System.Collections.IDictionary)sGrdSet.GetValue(this);
                if (set == null) return t;
                foreach (object o in set.Keys) if (o is PlantableNonIngredient) return GrdAct("seedhelperall", kGrdHelp) ? t | CollectionHelperSearchType.kSeeds : t;
                return t;
            }
            public CollectionHelperSearchType TypeOrig() { return CollectionHelperSearchType.kNone; }
        }

        // ---- plantseedkeep ----
        static InventoryItem GrdItemOf(Inventory inv, IGameObject o)
        {
            foreach (InventoryStack st in inv.InventoryItems.Values) if (st.List != null) foreach (InventoryItem i in st.List) if (i.Object == o) return i;
            return null;
        }
        public class GrdSeedHook
        {
            public static void FreeHook(IGameObject seed, Sim s, PlantInteractionType kind)
            {
                bool carried = kind == PlantInteractionType.FromInventory || kind == PlantInteractionType.FromInventoryPlantMany;
                // EA destroys a seed its inventory search misses: one of a mixed stack that was identified in place, or one that is outside
                if (carried && s.Inventory != null && seed != null && !seed.HasBeenDestroyed && s.Inventory.GetStackNumber(seed) == 0)
                {
                    InventoryItem i = GrdItemOf(s.Inventory, seed);
                    if (GrdAct("plantseedkeep", kGrdSeed))
                    {
                        seed.RemoveFromUseList(s);
                        if (i != null) { i.InUse = false; return; }
                        if (s.Inventory.TryToAdd(seed)) return;
                    }
                }
                FreeOrig(seed, s, kind);
            }
            public static void FreeOrig(IGameObject seed, Sim s, PlantInteractionType kind) { }
        }
        public class GrdReserveHook
        {
            public bool ReserveHook()
            {
                IGameObject seed = (IGameObject)sGrdTarget.GetValue(this);
                bool taken = seed != null && seed.InUse;
                bool ok = ReserveOrig();
                // the seed belongs to an earlier order: this one must not give it free when it ends
                if (!ok && taken && GrdAct("plantseedkeep", kGrdSeed)) sGrdTarget.SetValue(this, null);
                return ok;
            }
            public bool ReserveOrig() { return false; }
        }

        // ---- compostquality ----
        public class GrdCompHook
        {
            public void InfoHook(out float strength, out int days)
            {
                InfoOrig(out strength, out days);
                List<GameObject> all = ((GameObject)(object)this).Inventory.FindAll<GameObject>(false);
                float value = 0f, more = 0f;
                int n = 0;
                foreach (GameObject g in all)
                {
                    if (g.FertilizerComp == null) continue;
                    float mult; int extra;
                    Plant.GetFertilizerQualityMultiplierAndAdditionalDays(g, out mult, out extra);
                    value += g.FertilizerComp.FertilizerValue * mult;
                    more += g.FertilizerComp.FertilizerDays + extra;
                    n++;
                }
                if (n == 0 || strength == 0f && days == 0) return;
                int room = (int)sGrdRoom.GetValue(null);
                value /= room;
                int d = (int)(more / room + 0.5f);
                if (d < 1) d = 1;  // as when a Sim fertilizes by hand
                if (value == strength && d == days || !GrdAct("compostquality", kGrdComp)) return;
                strength = value;
                days = d;
            }
            public void InfoOrig(out float strength, out int days) { strength = 0f; days = 0; }
        }
    }
}

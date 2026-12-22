using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI.CAS;
using FoodQuality = Sims3.Gameplay.Objects.Quality;

namespace Ts3Agent
{
    // Food fix force steps (repros <sw>-force, docs/2044): eight synchronous cases for ts3fixes FoodFix.cs, each on NPC Sims
    // (not selectable, not in the active household, with a household). Step "<sw>_force", args {op: ...}:
    //   "setup"   picks the Sims and builds the case with EA's own methods; everything it adds (traits, a Cooking skill,
    //             known recipes, a career, buffs, objects) is undone by "undo" and by the next setup.
    //   "trigger" runs EA's method once (the hook's own path; the counters are taken right before and after it).
    //   "read"    line "<sw> force (switch off|on): <facts>; would N, fixed N, errors N; verdict: BROKEN|FIXED|NOBUG" and
    //             the trigger's counter deltas. BROKEN = the would counter went up, nothing fixed and EA's outcome showed;
    //             FIXED = the fixed counter went up, no would and the fixed outcome showed.
    //   "undo"    takes back what setup added.
    // Cases (trigger): menumavenbuff (CompletedMakingARecipe by a Menu Maven NPC), foodenhancekeep (UpdateQuality on that
    // meal, as an enhancement does), naturalcooklearn (LearnFromEating x20, level 2 recipe), vegretchtest (BeforeEatingCallback
    // of a vegetarian on a veggie meal a non-vegetarian made), foodstandveg (ConcessionsStand.GetAvailibleFoodGuids for a
    // vegetarian), culinarydiscount (Restaurant.GetCostForSim of a level 10 chef, not at the chef's workplace),
    // nectarmealstack (Meal added on Good Nectar), favfoodrange (RandomizePreferences x300, preferences restored).
    // restaurantcompanionmeal and butlerfridge have no step (a vampire companion inside EatInRestaurantWith and a butler
    // cooking on the employer's lot need a running rabbit-hole visit / service visit; foodfix-check arms them).
    public static partial class Handlers
    {
        static readonly string[] sFfCases = { "foodenhancekeep", "menumavenbuff", "naturalcooklearn", "vegretchtest", "foodstandveg", "culinarydiscount",
            "nectarmealstack", "favfoodrange" };
        static readonly int[] sFfWould = { 23201, 23203, 23205, 23207, 23211, 23213, 23215, 23219 };  // FoodFix.cs; fixed = would + 1
        const int kFfErr = 23200;
        delegate void FfUndoStep();

        static string sFfCase, sFfFacts;
        static Sim sFfSim, sFfOther;
        static readonly List<FfUndoStep> sFfUndo = new List<FfUndoStep>();
        static int[] sFfBase, sFfAfter;
        static bool sFfBug, sFfFixed;  // observed: EA's outcome / the fixed outcome
        static Recipe sFfRecipe;
        static CookingProcess sFfProc;
        static ServingContainerSingle sFfPlate;
        static ConcessionsStand sFfStand;
        static Restaurant sFfRest;
        static int sFfQ1, sFfS1;

        static void RegisterForceFood()
        {
            Dispatcher.Register("foodenhancekeep_force", delegate(Args a) { return ForceFood("foodenhancekeep", a); });
            Dispatcher.Register("menumavenbuff_force", delegate(Args a) { return ForceFood("menumavenbuff", a); });
            Dispatcher.Register("naturalcooklearn_force", delegate(Args a) { return ForceFood("naturalcooklearn", a); });
            Dispatcher.Register("vegretchtest_force", delegate(Args a) { return ForceFood("vegretchtest", a); });
            Dispatcher.Register("foodstandveg_force", delegate(Args a) { return ForceFood("foodstandveg", a); });
            Dispatcher.Register("culinarydiscount_force", delegate(Args a) { return ForceFood("culinarydiscount", a); });
            Dispatcher.Register("nectarmealstack_force", delegate(Args a) { return ForceFood("nectarmealstack", a); });
            Dispatcher.Register("favfoodrange_force", delegate(Args a) { return ForceFood("favfoodrange", a); });
        }

        static int[] FfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 23222) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without FoodFix 23200-23222)");
            return c;
        }

        static object ForceFood(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { int n = FfUndoAll(); Dictionary<string, object> u = Util.Obj(); u["undone"] = n; return u; }
            if (op == "setup")
            {
                FfUndoAll();
                sFfCase = sw; sFfFacts = null; sFfSim = sFfOther = null; sFfRecipe = null; sFfProc = null; sFfPlate = null; sFfStand = null; sFfRest = null;
                sFfBase = sFfAfter = null; sFfBug = sFfFixed = false;
                string what = FfSetup(sw);
                sFfBase = (int[])FfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["case"] = sw; r["setup"] = what;
                return r;
            }
            if (sFfCase != sw || sFfBase == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sFfBase = (int[])FfCounters().Clone();  // deltas of this one synchronous call only
                FfTrigger(sw);
                sFfAfter = (int[])FfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = sFfFacts;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFfAfter == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = sFfWould[Array.IndexOf(sFfCases, sw)];
            int would = sFfAfter[w] - sFfBase[w], fixd = sFfAfter[w + 1] - sFfBase[w + 1], err = sFfAfter[kFfErr] - sFfBase[kFfErr];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFfBug ? "BROKEN" : fixd > 0 && would == 0 && sFfFixed ? "FIXED" : "NOBUG";
            bool? on = ModOn(sw);
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFfFacts + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + w] = would; res["fixed_" + (w + 1)] = fixd; res["errors_" + kFfErr] = err;
            return res;
        }

        static int FfUndoAll()
        {
            int n = sFfUndo.Count;
            for (int i = n - 1; i >= 0; i--)
            {
                try { sFfUndo[i](); } catch (Exception) { }
            }
            sFfUndo.Clear();
            return n;
        }

        // NPC Sims: in the world, human, not selectable, not in the active household, with a household, not working a service
        static List<Sim> FfNpcs(bool adult)
        {
            List<Sim> l = new List<Sim>();
            Household act = Household.ActiveHousehold;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.Service != null) continue;
                SimDescription d = s.SimDescription;
                if (d == null || !d.IsHuman || d.IsVampire || d.Household == null || d.Household == act || !(adult ? d.YoungAdultOrAbove : d.TeenOrAbove)) continue;
                if (s.TraitManager == null || s.SkillManager == null || s.BuffManager == null) continue;
                l.Add(s);
            }
            if (l.Count == 0) throw new McpException("food force: no NPC Sim in the world (human, not in the active household, with a household)");
            return l;
        }

        // the trait on the Sim (added with EA's TraitManager.AddElement, undone), or false when it cannot take it
        static bool FfTrait(Sim s, TraitNames t)
        {
            if (s.TraitManager.HasElement(t)) return true;
            if (!s.TraitManager.AddElement(t)) return false;
            sFfUndo.Add(delegate { if (!s.HasBeenDestroyed && s.TraitManager != null) s.TraitManager.RemoveElement(t); });
            return true;
        }

        // a Cooking skill (EA's SkillManager.AddElement when missing, removed by undo; known recipes restored by undo)
        static Cooking FfCooking(Sim s, bool mustBeNew)
        {
            Cooking k = s.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
            if (k != null && mustBeNew) return null;
            if (k == null)
            {
                s.SkillManager.AddElement(SkillNames.Cooking);
                k = s.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
                if (k == null) return null;
                sFfUndo.Add(delegate { if (!s.HasBeenDestroyed && s.SkillManager != null) s.SkillManager.RemoveElement(SkillNames.Cooking); });
            }
            if (k.KnownRecipes == null) k.KnownRecipes = new List<string>();
            List<string> known = new List<string>(k.KnownRecipes);
            Cooking kk = k;
            sFfUndo.Add(delegate { kk.KnownRecipes.Clear(); kk.KnownRecipes.AddRange(known); });
            return k;
        }

        static bool FfMeal(Recipe r) { return r != null && !r.IsSnack && !r.IsPetFood && r.Key != "Ambrosia"; }

        static string FfSetup(string sw)
        {
            if (sw == "menumavenbuff" || sw == "foodenhancekeep")
            {
                // a fresh Cooking skill (not Star Chef: no recipes prepared) with every recipe known: Menu Maven
                int fresh = 0, notMaven = 0, lastKnown = -1;
                foreach (Sim s in FfNpcs(false))
                {
                    if (s.SkillManager.GetSkill<Cooking>(SkillNames.Cooking) != null) continue;
                    fresh++;
                    Cooking k = FfCooking(s, true);
                    if (k == null) continue;
                    // every recipe, not only meals: with meals alone no NPC reached EA's IsMenuMaven in the 12-21d runs (144 recipes)
                    foreach (Recipe r in Recipe.Recipes) if (r != null && r.Key != null && !k.KnownRecipes.Contains(r.Key)) k.KnownRecipes.Add(r.Key);
                    if (!k.IsMenuMaven() || k.IsStarChef()) { notMaven++; lastKnown = k.KnownRecipes.Count; FfUndoAll(); continue; }
                    foreach (Recipe r in Recipe.Recipes) if (FfMeal(r) && r.CookingSkillLevelRequired == 0) { sFfRecipe = r; break; }
                    if (sFfRecipe == null) throw new McpException(sw + "_force: no level 0 meal recipe");
                    sFfSim = s;
                    break;
                }
                if (sFfSim == null) throw new McpException(sw + "_force: no NPC without a Cooking skill to make a Menu Maven of (" + fresh + " without the skill, " + notMaven + " not Menu Maven (last one knew " + lastKnown + " of " + Recipe.Recipes.Count + " recipes); the setup looks at NPC teens or older of other households only)");
                if (sw == "menumavenbuff") return sFfSim.FullName + " Menu Maven (fresh Cooking skill, " + FfCook().KnownRecipes.Count + " recipes known), recipe " + sFfRecipe.Key;
                sFfProc = FfNewProc();
                sFfProc.CompletedMakingARecipe(sFfSim, null);  // EA's cook step: Menu Maven tier (menumavenbuff at its default)
                sFfQ1 = (int)sFfProc.Quality; sFfS1 = sFfProc.BuffStrength;
                return sFfSim.FullName + " Menu Maven cooked " + sFfRecipe.Key + ": quality " + (FoodQuality)sFfQ1 + ", buff strength " + sFfS1;
            }
            if (sw == "naturalcooklearn")
            {
                foreach (Sim s in FfNpcs(false))
                {
                    Cooking have = s.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
                    if (have != null && have.SkillLevel < 2) continue;
                    if (!FfTrait(s, TraitNames.NaturalCook)) { FfUndoAll(); continue; }
                    Cooking k = FfCooking(s, false);
                    if (k == null) { FfUndoAll(); continue; }
                    if (k.SkillLevel < 2) k.ForceSkillLevelUp(2);  // only a skill setup added (removed by undo)
                    foreach (Recipe r in Recipe.Recipes)
                        if (FfMeal(r) && r.Learnable && r.CookingSkillLevelRequired == 2 && !k.KnownRecipes.Contains(r.Key)) { sFfRecipe = r; break; }
                    if (sFfRecipe == null || k.SkillLevel < 2) { FfUndoAll(); sFfRecipe = null; continue; }
                    sFfSim = s;
                    break;
                }
                if (sFfSim == null) throw new McpException(sw + "_force: no NPC that can be a Natural Cook with Cooking 2 and an unknown level 2 recipe");
                return sFfSim.FullName + " Natural Cook, Cooking " + FfCook().SkillLevel + ", recipe " + sFfRecipe.Key + " (level 2) not known";
            }
            if (sw == "vegretchtest" || sw == "foodstandveg")
            {
                List<Sim> npcs = FfNpcs(false);
                foreach (Sim s in npcs) if (FfTrait(s, TraitNames.Vegetarian)) { sFfSim = s; break; }
                if (sFfSim == null) throw new McpException(sw + "_force: no NPC is or can be made a Vegetarian");
                if (sw == "foodstandveg") return sFfSim.FullName + " Vegetarian; stand " + FfStandSetup();
                foreach (Sim s in npcs) if (s != sFfSim && !s.TraitManager.HasElement(TraitNames.Vegetarian)) { sFfOther = s; break; }
                if (sFfOther == null) throw new McpException(sw + "_force: no non-vegetarian NPC to cook");
                int tries = 0;
                foreach (Recipe r in Recipe.Recipes)
                {
                    if (!FfMeal(r) || !r.IsVegetarian || string.IsNullOrEmpty(r.SingleServingContainer) || ++tries > 20) continue;
                    IFoodContainer fc = r.CreateFinishedFood(Recipe.MealQuantity.Single, FoodQuality.Neutral, sFfOther, false);
                    ServingContainerSingle plate = fc as ServingContainerSingle;
                    if (plate == null) { GameObject g = fc as GameObject; if (g != null) g.Destroy(); continue; }
                    sFfUndo.Add(delegate { if (!plate.HasBeenDestroyed) plate.Destroy(); });
                    sFfPlate = plate; sFfRecipe = r;
                    break;
                }
                if (sFfPlate == null) throw new McpException(sw + "_force: no vegetarian recipe made a single serving");
                return sFfSim.FullName + " Vegetarian eats " + sFfRecipe.Key + " made by " + sFfOther.FullName + " (StartedByVegetarian " + sFfPlate.CookingProcess.StartedByVegetarian + ")";
            }
            if (sw == "culinarydiscount") return FfCulinarySetup();
            if (sw == "nectarmealstack")
            {
                foreach (Sim s in FfNpcs(false))
                {
                    BuffManager bm = s.BuffManager;
                    if (bm.HasElement(BuffNames.GoodNectar) || bm.HasElement(BuffNames.Meal) || bm.HasElement(BuffNames.DivineMeal)) continue;
                    if (!bm.AddElement(BuffNames.GoodNectar, Origin.FromNectar)) continue;
                    Sim ss = s;
                    sFfUndo.Add(delegate { if (!ss.HasBeenDestroyed && ss.BuffManager != null) { ss.BuffManager.RemoveElement(BuffNames.Meal); ss.BuffManager.RemoveElement(BuffNames.GoodNectar); } });
                    BuffGoodNectar.BuffInstanceGoodNectar n = bm.GetElement(BuffNames.GoodNectar) as BuffGoodNectar.BuffInstanceGoodNectar;
                    if (n == null || n.HasStacked) { FfUndoAll(); continue; }
                    sFfSim = s;
                    break;
                }
                if (sFfSim == null) throw new McpException(sw + "_force: no NPC took Good Nectar (one without Meal / nectar buffs)");
                return sFfSim.FullName + " has Good Nectar (not stacked), no Meal";
            }
            if (sw == "favfoodrange")
            {
                sFfSim = FfNpcs(false)[0];
                SimDescription d = sFfSim.SimDescription;
                string[] names = { "mZodiacSign", "mFavouriteMusicType", "mFavouriteFoodType", "mFavouriteColor" };
                foreach (string f in names)
                {
                    FieldInfo fi = null;
                    for (Type t = d.GetType(); t != null && fi == null; t = t.BaseType) fi = t.GetField(f, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                    if (fi == null) throw new McpException(sw + "_force: SimDescription." + f + " not found (cannot restore the preferences)");
                    object v = fi.GetValue(d);
                    FieldInfo ff = fi;
                    sFfUndo.Add(delegate { ff.SetValue(d, v); });
                }
                Array list = CASCharacter.GetInstalledFavoriteFoodList();
                if (list == null || list.Length < 2) throw new McpException(sw + "_force: fewer than 2 installed favorite foods");
                return sFfSim.FullName + ", " + list.Length + " installed favorite foods, first " + list.GetValue(0);
            }
            throw new McpException("food force: unknown case " + sw);
        }

        static Cooking FfCook() { return sFfSim.SkillManager.GetSkill<Cooking>(SkillNames.Cooking); }

        static CookingProcess FfNewProc()
        {
            return new CookingProcess(sFfRecipe, null, null, null, Recipe.MealDestination.Inventory, Recipe.MealQuantity.Single, Recipe.MealRepetition.MakeOne,
                null, null, null, sFfSim);
        }

        // a ConcessionsStand: one in the world, else one created out of world from the catalogue (destroyed by undo)
        static string FfStandSetup()
        {
            foreach (ConcessionsStand c in Sims3.Gameplay.Queries.GetObjects<ConcessionsStand>()) { sFfStand = c; return "in world"; }
            foreach (BuildBuyProduct p in Catalog())
            {
                string nm = ((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant();
                if (nm.IndexOf("concession", StringComparison.Ordinal) < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                ConcessionsStand c = g as ConcessionsStand;
                if (c == null) { g.Destroy(); continue; }
                sFfUndo.Add(delegate { if (!c.HasBeenDestroyed) c.Destroy(); });
                sFfStand = c;
                return "created out of world";
            }
            throw new McpException("foodstandveg_force: no ConcessionsStand in the world or the catalogue (Seasons)");
        }

        static string FfCulinarySetup()
        {
            int all = Culinary.kLevelToGetDiscountAtAllRestaurants;
            foreach (Sim s in FfNpcs(true))
            {
                if (s.SimDescription.Occupation != null || s.TraitManager.HasElement(TraitNames.DiscountDiner)) continue;
                CareerLocation loc = Career.FindClosestCareerLocation(s, OccupationNames.Culinary);
                if (loc == null) throw new McpException("culinarydiscount_force: no Culinary workplace in this world");
                AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, false);
                p.CharacterImportRequest = false;
                if (!s.AcquireOccupation(p)) continue;
                Sim ss = s;
                sFfUndo.Add(delegate { Occupation o = ss.SimDescription.Occupation; if (o != null) o.LeaveJob(Career.LeaveJobReason.kQuit); });
                Career c = s.OccupationAsCareer;
                for (int i = 0; i < 15 && c != null && c.CurLevel != null && c.CurLevel.Level <= all; i++) { c.PromoteSim(); c = s.OccupationAsCareer; }
                if (!(c is Culinary) || c.CurLevel == null || c.CurLevel.Level <= all) { FfUndoAll(); continue; }
                sFfSim = s;
                RabbitHole work = c.CareerLoc == null ? null : c.CareerLoc.Owner;
                foreach (Restaurant r in Sims3.Gameplay.Queries.GetObjects<Restaurant>()) if ((object)r != work) { sFfRest = r; break; }
                if (sFfRest == null) throw new McpException("culinarydiscount_force: no restaurant other than the chef's workplace in this world");
                return s.FullName + " Culinary level " + c.CurLevel.Level + " (all-restaurants discount tuned at " + all + "), restaurant not the workplace";
            }
            throw new McpException("culinarydiscount_force: no jobless adult NPC could join Culinary and rise above level " + all);
        }

        static void FfTrigger(string sw)
        {
            if (sw == "menumavenbuff")
            {
                CookingProcess p = FfNewProc();
                p.CompletedMakingARecipe(sFfSim, null);  // EA's cook step (SetQualityAndFoodPoints)
                int baseQ = (int)Cooking.GetQualityFromFoodPoints(sFfRecipe, p.FoodPoints);
                int ea = Cooking.MealQualityToBuffStrengthMap[(FoodQuality)baseQ], bumped = Cooking.MealQualityToBuffStrengthMap[p.Quality];
                bool bump = (int)p.Quality > baseQ && ea != bumped;
                sFfBug = bump && p.BuffStrength == ea;
                sFfFixed = bump && p.BuffStrength == bumped;
                sFfFacts = sFfSim.FullName + " (Menu Maven) cooked " + sFfRecipe.Key + ": food points " + p.FoodPoints + ", quality " + (FoodQuality)baseQ + " -> " + p.Quality
                    + " (bump), buff strength " + p.BuffStrength + " (strength of " + (FoodQuality)baseQ + " " + ea + ", of " + p.Quality + " " + bumped + ")";
                return;
            }
            if (sw == "foodenhancekeep")
            {
                sFfProc.UpdateQuality();  // the call EA's enhancements make after the cook step
                int q2 = (int)sFfProc.Quality;
                sFfBug = q2 < sFfQ1;
                sFfFixed = q2 == sFfQ1 && sFfProc.BuffStrength == sFfS1;
                sFfFacts = sFfSim.FullName + " (Menu Maven) " + sFfRecipe.Key + ": UpdateQuality after the cook step, quality " + (FoodQuality)sFfQ1 + " -> " + sFfProc.Quality
                    + ", buff strength " + sFfS1 + " -> " + sFfProc.BuffStrength;
                return;
            }
            if (sw == "naturalcooklearn")
            {
                Cooking k = FfCook();
                int tries = 0;
                while (tries < 20 && !k.KnownRecipes.Contains(sFfRecipe.Key)) { tries++; sFfRecipe.LearnFromEating(sFfSim); }
                bool learned = k.KnownRecipes.Contains(sFfRecipe.Key);
                sFfBug = !learned; sFfFixed = learned;
                sFfFacts = sFfSim.FullName + " (Natural Cook, Cooking " + k.SkillLevel + ") ate " + sFfRecipe.Key + " (level 2) " + tries + " times, shipped rate "
                    + Sims3.Gameplay.TuningValues.TraitTuning.NaturalCookTraitChanceToLearnRecipe + ": learned " + learned;
                return;
            }
            if (sw == "vegretchtest")
            {
                sFfPlate.BeforeEatingCallback(sFfSim);  // EA: retch unless the recipe is vegetarian AND the cook was
                bool shape = sFfRecipe.IsVegetarian && !sFfPlate.CookingProcess.StartedByVegetarian;
                sFfBug = sFfFixed = shape;  // the outcome is the retch call, seen through the counters
                sFfFacts = "vegetarian " + sFfSim.FullName + " before eating " + sFfRecipe.Key + " (IsVegetarian " + sFfRecipe.IsVegetarian + ", cooked by non-vegetarian "
                    + sFfOther.FullName + ", StartedByVegetarian " + sFfPlate.CookingProcess.StartedByVegetarian + "): EA's retch test true";
                return;
            }
            if (sw == "foodstandveg")
            {
                List<ushort> l = sFfStand.GetAvailibleFoodGuids(BaseFoodStand.FoodType.None, sFfSim);
                Dictionary<ushort, BaseFoodStand.BaseFoodData> data = sFfStand.FoodStandData;
                int meat = 0, n = l == null ? 0 : l.Count;
                if (l != null && data != null)
                    foreach (ushort g in l)
                    {
                        BaseFoodStand.BaseFoodData d;
                        Recipe r = null;
                        if (!data.TryGetValue(g, out d) || d == null || d.RecipeKey == null) continue;
                        if ((d.FoodType == BaseFoodStand.FoodType.Food || d.FoodType == BaseFoodStand.FoodType.IceCream) && Recipe.NameToRecipeHash.TryGetValue(d.RecipeKey, out r)
                            && r != null && !r.IsVegetarian) meat++;
                    }
                sFfBug = meat > 0; sFfFixed = n > 0 && meat == 0;
                sFfFacts = "ConcessionsStand.GetAvailibleFoodGuids(None, vegetarian " + sFfSim.FullName + "): " + n + " items, " + meat + " with meat";
                return;
            }
            if (sw == "culinarydiscount")
            {
                int cost = sFfRest.GetCostForSim(sFfSim, 100);
                int want = (int)(100f * Culinary.kChefDiscount);
                sFfBug = cost == 100; sFfFixed = want < 100 && cost == want;
                sFfFacts = sFfSim.FullName + " (Culinary level " + sFfSim.OccupationAsCareer.CurLevel.Level + ") Restaurant.GetCostForSim(100) = " + cost + " (chef discount price " + want + ")";
                return;
            }
            if (sw == "nectarmealstack")
            {
                BuffManager bm = sFfSim.BuffManager;
                BuffGoodNectar.BuffInstanceGoodNectar n = bm.GetElement(BuffNames.GoodNectar) as BuffGoodNectar.BuffInstanceGoodNectar;
                if (n == null) throw new McpException("nectarmealstack_force: Good Nectar gone before the trigger");
                int n0 = n.mEffectValue;
                bm.AddElement(BuffNames.Meal, Cooking.GoodMealBuffTuning.kBuffThreshold, Cooking.GoodMealBuffTuning.kBuffDuration, Origin.FromGoodMeal);
                BuffInstance m = bm.GetElement(BuffNames.Meal);
                BuffGoodNectar.BuffInstanceGoodNectar n1 = bm.GetElement(BuffNames.GoodNectar) as BuffGoodNectar.BuffInstanceGoodNectar;
                int bonus = BuffGoodNectar.kFoodNectarBonus, after = n1 == null ? int.MinValue : n1.mEffectValue;
                int meal = m == null ? int.MinValue : m.mEffectValue, base0 = Cooking.GoodMealBuffTuning.kBuffThreshold;
                sFfBug = m != null && after == n0 && meal == base0 + 2 * bonus;
                sFfFixed = m != null && after == n0 + bonus && meal == base0 + bonus;
                sFfFacts = sFfSim.FullName + " Meal (" + base0 + ") added on Good Nectar: meal " + meal + ", nectar " + n0 + " -> " + after + " (bonus " + bonus + ")";
                return;
            }
            if (sw == "favfoodrange")
            {
                SimDescription d = sFfSim.SimDescription;
                Array list = CASCharacter.GetInstalledFavoriteFoodList();
                object first = list.GetValue(0);
                int picks = 0;
                try
                {
                    for (int i = 0; i < 300; i++) { d.RandomizePreferences(); if (d.FavoriteFood.Equals(first)) picks++; }
                }
                finally
                {
                    for (int i = sFfUndo.Count - 1; i >= 0; i--) { try { sFfUndo[i](); } catch (Exception) { } }  // preferences back now
                }
                sFfBug = picks == 0; sFfFixed = picks > 0;
                sFfFacts = sFfSim.FullName + " RandomizePreferences x300 over " + list.Length + " foods: first food " + first + " picked " + picks + " times";
                return;
            }
            throw new McpException("food force: unknown case " + sw);
        }
    }
}

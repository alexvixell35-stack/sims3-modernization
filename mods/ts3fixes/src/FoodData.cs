using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Food data and leftovers fixes (docs/2049). simler90's core has the same code [verified, decompiled]. Rules:
    // FoodDataCore.cs, tools/selftest/fooddata. Nothing saved. Counters (block 23360-23399): per fix i (kFddAll order) would
    // 23360 + 3i (the case seen with the switch off, EA's value / code kept), fixed + 1, errors + 2 (that fix's catches).
    // Data items count once per value per world load. FoodDataCheck("status" | "result"); forced repros:
    // ForceFoodDataHandlers.cs in ts3agent (FoodDataApply(item) re-runs one item after its setup restored EA's value).
    //
    // Data items, one switch each (default on, no hh), applied at every world load (FoodDataWorldLoad, idempotent). A value
    // is changed only while it still equals EA's shipped bad value, so another mod's override wins:
    //  icecreamveg: four stand ice creams ship without Is_Vegetarian, so vegetarians never get them; set vegetarian.
    //  barcrepes: nine venue bar menus list "Crepes", the recipe key is "Crepe"; a missing key becomes its trailing-"s" twin.
    //  tofuprep: TofuDog / TriTipTofuSteak load the meat recipes' prep files (hot dog / steak props); their own files are
    //    loaded with EA's own loaders. VegetarianDimSum's own file is a copy of DimSum's: its fish fillet props become tofu.
    //  venuecostfix: six recipes keep the placeholder VenueCost 8 (bar menus, food synthesizer); the level's price is used.
    //  banananectar: Banana ships with no Nectar_Value (0) though the nectar maker takes it; 7, as the same-price fruit.
    //  neverspoil: four EP9 / EP10 stand foods ship without Can_Spoil; their siblings spoil.
    //  barfoodflags: foods with no serving flag on bar menus: EA's menu never offers them, the NPC order serves them.
    //  adultonlytypo: MacAndCheese, AutumnSalad and BellagianWaffles ship AdultOnly "10" / "14" (their RegisterCost in the
    //    wrong column); EA reads any non-empty value as adult-only, so teens and children cannot eat them. Cleared.
    // Code items, base switch + hh switch (both on):
    //  ingrpickfirst: Recipe.UseUpIngredientsForOneServing takes the first match per slot in slot order, so a general slot
    //    eats a specific slot's item (TriTip's Potato, rebought at +50%) and valuable or inedible items (Glow Orbs,
    //    fertilizer). Carried by FodFridgeHook (FoodFix.cs, already swapped): specific slots first, then the cheapest match.
    //    Kept as his copy of the rest of EA's method (FodUseUpPicked), entered only when the fixed pick differs from EA's.
    //  registeradultonly: the register food lists (ShoppingRegister.BuyAndEatFood, FoodStoreRegister.ItemDictionary) offer
    //    adult-only food (ColdOne) to teens, children and pregnant Sims; EA's own rule hides it there too.
    //  putawaydestroy: PutAwayLeftovers on a lot the active household owns with no household of its own (a resort) puts the
    //    leftovers in a fridge whose lot has no fridge inventory: EA destroys them. They stay in the Sim's hands instead.
    public static partial class Fixes
    {
        static int sFddErrors;  // of v0.3.6, used only by the kept released bodies
        static readonly Type sFddNp = typeof(Recipe).GetNestedType("NonPersistableData", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sFddRecipe = typeof(Recipe).GetField("mNonPersistableData", kInstAll);
        static readonly FieldInfo sFddRegCost = FddNpField("mRegisterCost");
        static readonly FieldInfo sFddBars = typeof(Bartending).GetField("sData", kStaticAll);
        static readonly FieldInfo sFddFoods = typeof(Bartending.BarData).GetField("mFoods", kInstAll);
        static readonly FieldInfo sFddNectar = typeof(IngredientData).GetField("NectarValue", kInstAll);
        static readonly MethodInfo sFddTray = typeof(Recipe).GetMethod("LoadFoodTrayArrangement", kInstAll);
        static readonly MethodInfo sFddBoard = typeof(Recipe).GetMethod("LoadCuttingBoardPrepSteps", kInstAll);
        static readonly string[] kFddItems = { "icecreamveg", "barcrepes", "tofuprep", "venuecostfix", "banananectar", "neverspoil", "barfoodflags", "adultonlytypo" };
        static readonly string[] kFddAll = { "icecreamveg", "barcrepes", "tofuprep", "venuecostfix", "banananectar", "neverspoil", "barfoodflags", "adultonlytypo",
            "ingrpickfirst", "registeradultonly", "putawaydestroy" };
        const int kFddSlot0 = 23360, kFddWould = 0, kFddFixed = 1, kFddErr = 2;
        static readonly Dictionary<string, int> sFddSkipped = new Dictionary<string, int>();  // per data item: values another mod changed (left alone)
        static bool sFddOn;  // the data item being applied: its switch (off: would only)
        static readonly List<string> sFddMissing = new List<string>();
        static int sFddLogFrom = -1, sFddLogTo = -1;
        static int sFddAdultDepth;  // registeradultonly: nested register calls that hide adult-only food
        static readonly List<object> sFddAdultNp = new List<object>();  // hidden recipes' data and their register cost
        static readonly List<int> sFddAdultCost = new List<int>();

        static FieldInfo FddNpField(string name) { return sFddNp == null ? null : sFddNp.GetField(name, kInstAll); }

        static void ApplyFoodData()
        {
            if (sFddRegCost == null || sFddRecipe == null) { AppliedLog().Add("registeradultonly: not found: Recipe+NonPersistableData.mRegisterCost (register lists left to EA)"); FddMiss("Recipe+NonPersistableData.mRegisterCost"); }
            sFddLogFrom = AppliedLog().Count;
            Patch(typeof(ShoppingRegister), "BuyAndEatFood", new Type[] { typeof(Sim), typeof(bool) }, typeof(FddBuyHook), "BuyHook", "BuyOrig");
            Patch(typeof(FoodStoreRegister), "ItemDictionary", new Type[] { typeof(Sim) }, typeof(FddStoreHook), "DictHook", "DictOrig");
            Patch(typeof(Fridge), "PutServingContainerInFridge", new Type[] { typeof(InteractionInstance), typeof(ServingContainer) }, typeof(FddFridgeHook), "PutHook", "PutOrig");
            sFddLogTo = AppliedLog().Count;
        }

        // ---- counters ---------------------------------------------------------------------------------------------
        static int FddSlot(string fix, int k) { return kFddSlot0 + 3 * Array.IndexOf(kFddAll, fix) + k; }
        static void FddCount(string fix, int k) { PatchCounters()[FddSlot(fix, k)]++; }
        static void FddSkip(string item) { int n; sFddSkipped.TryGetValue(item, out n); sFddSkipped[item] = n + 1; }

        // ---- data items (world load) --------------------------------------------------------------------------------

        static void FddMiss(string what) { if (!sFddMissing.Contains(what)) sFddMissing.Add(what); }

        // f of target: EA's shipped value bad becomes want; another value is left alone
        static void FddSet(string item, FieldInfo f, object target, object bad, object want)
        {
            int d = FoodDataCore.Decide(f.GetValue(target), bad, want);
            if (d == FoodDataCore.kSkip) { FddSkip(item); return; }
            if (d != FoodDataCore.kFix) return;
            if (!sFddOn) { FddCount(item, kFddWould); return; }  // EA's shipped value kept
            f.SetValue(target, want);
            FddCount(item, Equals(f.GetValue(target), want) ? kFddFixed : kFddErr);  // a refused write is an error
        }

        static void FddRecipeField(string item, string field, string[] keys, object bad, object[] want)
        {
            FieldInfo f = FddNpField(field);
            if (f == null || sFddRecipe == null) { FddMiss("Recipe+NonPersistableData." + field); return; }
            for (int i = 0; i < keys.Length; i++)
            {
                Recipe r;
                if (Recipe.NameToRecipeHash.TryGetValue(keys[i], out r) && r != null) FddSet(item, f, sFddRecipe.GetValue(r), bad, want[i]);  // absent: pack not installed
            }
        }

        static object[] FddAll(object v, int n) { object[] a = new object[n]; for (int i = 0; i < n; i++) a[i] = v; return a; }

        static void FddTofu()
        {
            FieldInfo cls = FddNpField("mRecipeClass"), tray = FddNpField("mFoodTrayArrangement"), board = FddNpField("mCuttingBoardPrepSteps");
            if (cls == null || tray == null || board == null || sFddRecipe == null || sFddTray == null || sFddBoard == null) { FddMiss("Recipe tray / board loaders"); return; }
            for (int i = 0; i < FoodDataCore.kTofuKeys.Length; i++)
            {
                Recipe r;
                string own = FoodDataCore.kTofuKeys[i];
                if (!Recipe.NameToRecipeHash.TryGetValue(own, out r) || r == null) continue;
                object np = sFddRecipe.GetValue(r);
                int d = FoodDataCore.Decide(cls.GetValue(np), FoodDataCore.kTofuShippedClass[i], own);
                if (d == FoodDataCore.kSkip) { FddSkip("tofuprep"); continue; }
                if (d != FoodDataCore.kFix) continue;
                if (!sFddOn) { FddCount("tofuprep", kFddWould); continue; }  // the meat recipe's prep kept
                // EA's constructor path (Recipe.LoadThisRecipesData) on the recipe's own file; the cooking process table is
                // the same in both files, so mCookingProcessData stays
                XmlDbData x = XmlDbData.ReadData(own);
                if (x == null || x.Tables == null || !x.Tables.ContainsKey("FoodTray") || !x.Tables.ContainsKey("CuttingBoard")) { FddMiss(own + " prep file"); continue; }
                object t = sFddTray.Invoke(r, new object[] { x }), b = sFddBoard.Invoke(r, new object[] { x });
                if (t == null || b == null) { FddCount("tofuprep", kFddErr); continue; }
                tray.SetValue(np, t);
                board.SetValue(np, b);
                cls.SetValue(np, own);
                FddCount("tofuprep", kFddFixed);
            }
            Recipe v;
            if (!Recipe.NameToRecipeHash.TryGetValue(FoodDataCore.kDimSumVeg, out v) || v == null) return;
            object vnp = sFddRecipe.GetValue(v);
            int n = FddSwapProp(tray.GetValue(vnp) as Dictionary<Slot, string>, sFddOn);
            List<CuttingBoardPrepStep> steps = board.GetValue(vnp) as List<CuttingBoardPrepStep>;
            if (steps != null) foreach (CuttingBoardPrepStep s in steps) if (s != null) n += FddSwapProp(s.PropLayout, sFddOn);
            if (n > 0) FddCount("tofuprep", sFddOn ? kFddFixed : kFddWould);
        }

        // VegetarianDimSum's props only (its tray and board are its own objects, built from its own file); swap false: count only
        static int FddSwapProp(Dictionary<Slot, string> d, bool swap)
        {
            if (d == null) return 0;
            List<Slot> keys = new List<Slot>();
            foreach (KeyValuePair<Slot, string> e in d) if (e.Value == FoodDataCore.kDimSumFish) keys.Add(e.Key);
            if (swap) foreach (Slot k in keys) d[k] = FoodDataCore.kTofuProp;
            return keys.Count;
        }

        // barcrepes (drop false) / barfoodflags (drop true) over every venue's bar menu
        static void FddBars(string item, bool drop)
        {
            if (sFddBars == null || sFddFoods == null) { FddMiss("Bartending.sData / BarData.mFoods"); return; }
            Dictionary<Lot.MetaAutonomyType, Bartending.BarData> bars = sFddBars.GetValue(null) as Dictionary<Lot.MetaAutonomyType, Bartending.BarData>;
            if (bars == null) return;
            foreach (Bartending.BarData bd in bars.Values)
            {
                List<string> foods = bd == null ? null : sFddFoods.GetValue(bd) as List<string>;
                if (foods == null) continue;
                for (int i = foods.Count - 1; i >= 0; i--)
                {
                    if (!drop)
                    {
                        string t = FoodDataCore.Twin(foods[i], Recipe.NameToRecipeHash.Keys);
                        if (t == null) continue;
                        if (foods.Contains(t)) { FddSkip(item); continue; }
                        if (!sFddOn) { FddCount(item, kFddWould); continue; }  // the missing key kept
                        foods[i] = t;
                        FddCount(item, kFddFixed);
                        continue;
                    }
                    Recipe r;
                    bool found = Recipe.NameToRecipeHash.TryGetValue(foods[i], out r) && r != null;
                    if (!FoodDataCore.DropNoServing(found, found && r.CanMakeSingleServing, found && r.CanMakeGroupServing)) continue;
                    if (!sFddOn) { FddCount(item, kFddWould); continue; }  // EA's menu entry kept
                    foods.RemoveAt(i);
                    FddCount(item, kFddFixed);
                }
            }
        }

        internal static void FoodDataWorldLoad()
        {
            try { FddAdultRestore(); } catch (Exception) { FddCount("registeradultonly", kFddErr); }  // a register call killed inside its dialog left adult-only food hidden
            FoodDataApply(null);
        }

        // The data items (only: one of them, for the forced repro; null: all). An item whose switch is off changes nothing
        // and counts "would" per value still EA's shipped one (read-only, world load only).
        static void FoodDataApply(string only)
        {
            foreach (string item in kFddItems)
            {
                if (only != null && item != only) continue;
                sFddOn = ShortcutOn(item);
                try
                {
                    switch (item)
                    {
                        case "icecreamveg": FddRecipeField(item, "mIsVegetarian", FoodDataCore.kVegIceCream, false, FddAll(true, FoodDataCore.kVegIceCream.Length)); break;
                        case "neverspoil": FddRecipeField(item, "mCanSpoil", FoodDataCore.kNeverSpoil, false, FddAll(true, FoodDataCore.kNeverSpoil.Length)); break;
                        case "adultonlytypo": FddRecipeField(item, "mAdultOnly", FoodDataCore.kAdultOnlyTypo, true, FddAll(false, FoodDataCore.kAdultOnlyTypo.Length)); break;
                        case "venuecostfix":
                            object[] want = new object[FoodDataCore.kVenueCostWant.Length];
                            for (int i = 0; i < want.Length; i++) want[i] = FoodDataCore.kVenueCostWant[i];
                            FddRecipeField(item, "mVenueCost", FoodDataCore.kVenueCostKeys, FoodDataCore.kVenueCostShipped, want);
                            break;
                        case "banananectar":
                            IngredientData b;
                            if (sFddNectar == null) FddMiss("IngredientData.NectarValue");
                            else if (IngredientData.NameToDataMap.TryGetValue(FoodDataCore.kBanana, out b) && b != null) FddSet(item, sFddNectar, b, FoodDataCore.kBananaShipped, FoodDataCore.kBananaWant);
                            break;
                        case "tofuprep": FddTofu(); break;
                        case "barcrepes": FddBars(item, false); break;
                        case "barfoodflags": FddBars(item, true); break;  // after barcrepes: a missing key is no food to drop
                    }
                }
                catch (Exception) { FddCount(item, kFddErr); }
            }
        }

        // ---- ingrpickfirst (called by FodFridgeHook.UseHook, FoodFix.cs) --------------------------------------------
        // Whether the fixed pick applies to this cook; fridge: butlerfridge's employer fridge, else EA's own (set here).
        // Switch off (same scope): the pick is compared read-only and "would" counted when it differs; EA's cook runs.
        static bool FddPickOn(Recipe recipe, Sim sim, ref Sims3.Gameplay.Inventory fridge)
        {
            if (sim == null) return false;
            Household owner = fridge != null && sim.LotCurrent != null ? sim.LotCurrent.Household : sim.Household;
            if (!FoodFixCore.Applies(true, ShortcutOn("ingrpickfirsthh"), IsPlayerSim(sim) || owner == null || owner == Household.ActiveHousehold)) return false;
            Sims3.Gameplay.Inventory f = fridge;
            if (f == null && (sim.Household == null || sim.Household.SharedFridgeInventory == null || sim.Household.SharedFridgeInventory.Inventory == null)) return false;  // EA's own tests stay EA's
            if (f == null) f = sim.Household.SharedFridgeInventory.Inventory;
            if (!ShortcutOn("ingrpickfirst"))
            {
                List<IngredientData> r;
                int c;
                if (recipe != null && sim.Inventory != null) FddPick(recipe, Recipe.GetCookableIngredients(sim.Inventory), Recipe.GetCookableIngredients(f), null, null, out r, out c);
                return false;
            }
            fridge = f;
            return true;
        }

        // The fixed pick for this cook when it differs from EA's (false: EA's method runs). employer: butlerfridge's
        // employer household (FoodFix.cs), whose fridge the pick then reads; else the cook's own (FddPickOn).
        static bool FddPickPlan(Recipe recipe, Sim sim, Household employer, out Sims3.Gameplay.Inventory fridge, out List<Ingredient> toSim, out List<Ingredient> toFridge, out List<IngredientData> remaining, out int cost)
        {
            fridge = employer == null ? null : employer.SharedFridgeInventory.Inventory;
            toSim = new List<Ingredient>(); toFridge = new List<Ingredient>(); remaining = null; cost = 0;
            if (recipe == null || !FddPickOn(recipe, sim, ref fridge)) return false;
            return FddPick(recipe, Recipe.GetCookableIngredients(sim.Inventory), Recipe.GetCookableIngredients(fridge), toSim, toFridge, out remaining, out cost);
        }

        // The fixed pick when it differs from EA's (false: EA's Recipe.CalculateCost runs). Lists filled only on true.
        // toSim null: the switch is off; a differing pick counts "would" and returns false.
        static bool FddPick(Recipe recipe, List<Ingredient> fromSim, List<Ingredient> fromFridge, List<Ingredient> toSim, List<Ingredient> toFridge, out List<IngredientData> remaining, out int cost)
        {
            remaining = null;
            cost = 0;
            try
            {
                List<IngredientData> slots = recipe.IngredientsAll;
                if (slots == null || fromSim == null || fromFridge == null) return false;
                List<Ingredient> items = new List<Ingredient>(fromSim);
                items.AddRange(fromFridge);
                int n = slots.Count, m = items.Count;
                bool[] general = new bool[n], skip = new bool[m];
                bool[][] match = new bool[n][];
                int[] price = new int[m];
                for (int s = 0; s < n; s++) { general[s] = slots[s].IsAbstract; match[s] = new bool[m]; }
                for (int i = 0; i < m; i++)
                {
                    IngredientData d = items[i] == null ? null : items[i].Data;
                    if (d == null) continue;  // EA's match test is false for it too
                    bool named = false;
                    for (int s = 0; s < n; s++)
                    {
                        match[s][i] = slots[s].IsIngredientMeOrAChildOfMe(items[i], null);
                        if (!slots[s].IsAbstract && slots[s].Key == d.Key) named = true;
                    }
                    price[i] = d.Price;
                    skip[i] = FoodDataCore.SkipInGeneral(d.IsEdible, d.UiTab == "Fish", named);  // fish data never sets IsEdible
                }
                int[] want = FoodDataCore.Pick(general, match, price, skip);
                if (FoodDataCore.Same(want, FoodDataCore.EaPick(general, match, price))) return false;
                if (toSim == null) { FddCount("ingrpickfirst", kFddWould); return false; }  // EA's first-match pick kept
                List<IngredientData> left = new List<IngredientData>();
                for (int s = 0; s < n; s++) if (want[s] < 0) left.Add(slots[s]);
                int c = FddCost(left);
                for (int s = 0; s < n; s++) if (want[s] >= 0) (want[s] < fromSim.Count ? toSim : toFridge).Add(items[want[s]]);
                remaining = left;
                cost = c;
                FddCount("ingrpickfirst", kFddFixed);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { FddCount("ingrpickfirst", kFddErr); remaining = null; cost = 0; return false; }
        }

        // EA's Recipe.CalculateCost after BuildIngredientList: the price of the slots left, plus the restocking markup
        static int FddCost(List<IngredientData> left)
        {
            int num = 0;
            foreach (IngredientData r in left)
            {
                if (!r.IsAbstract)
                {
                    if (!r.CanBuyFromStore) return int.MinValue;
                    num += r.Price;
                }
                else
                {
                    IngredientData c = IngredientData.GetCheapestIngredientOfAbstractType(r.Key, false);
                    if (c != null) num += c.Price;
                }
            }
            return num + (int)Math.Ceiling((float)(num * Recipe.kFridgeRestockingPriceMarkupPercentage) / 100f);
        }

        // ---- registeradultonly ------------------------------------------------------------------------------------
        // For a teen-or-younger or pregnant buyer, adult-only recipes read RegisterValue 0 during EA's call: EA's register
        // lists skip RegisterValue <= 0. Restored after the call (and at world load, should a call die in its dialog).
        static bool FddAdultBegin(Sim sim)
        {
            if (sim == null || sim.SimDescription == null || sFddRegCost == null || sFddRecipe == null) return false;
            SimDescription d = sim.SimDescription;
            if (!FoodDataCore.AdultOnlyBlocked(true, d.TeenOrBelow, d.IsPregnant)) return false;
            if (!FoodFixCore.Applies(true, ShortcutOn("registeradultonlyhh"), IsPlayerSim(sim))) return false;
            if (!ShortcutOn("registeradultonly"))
            {
                foreach (Recipe r in Recipe.Recipes) if (r != null && r.AdultOnly && r.RegisterValue > 0) { FddCount("registeradultonly", kFddWould); break; }  // EA lists it
                return false;
            }
            if (sFddAdultDepth++ == 0)
            {
                foreach (Recipe r in Recipe.Recipes)
                {
                    if (r == null || !r.AdultOnly || r.RegisterValue <= 0) continue;
                    object np = sFddRecipe.GetValue(r);
                    sFddAdultNp.Add(np);
                    sFddAdultCost.Add(r.RegisterValue);
                    sFddRegCost.SetValue(np, 0);
                }
            }
            if (sFddAdultNp.Count > 0) FddCount("registeradultonly", kFddFixed);
            return true;
        }

        static void FddAdultEnd() { if (--sFddAdultDepth <= 0) FddAdultRestore(); }

        static void FddAdultRestore()
        {
            for (int i = 0; i < sFddAdultNp.Count; i++) sFddRegCost.SetValue(sFddAdultNp[i], sFddAdultCost[i]);
            sFddAdultNp.Clear();
            sFddAdultCost.Clear();
            sFddAdultDepth = 0;
        }

        public class FddBuyHook
        {
            public bool BuyHook(Sim sim, bool autonomous)
            {
                bool on = false;
                try { on = FddAdultBegin(sim); }
                catch (ResetException) { throw; }
                catch (Exception) { FddCount("registeradultonly", kFddErr); try { FddAdultRestore(); } catch (Exception) { } on = false; }
                if (!on) return BuyOrig(sim, autonomous);
                try { return BuyOrig(sim, autonomous); }
                finally { try { FddAdultEnd(); } catch (Exception) { FddCount("registeradultonly", kFddErr); } }
            }

            // BuyHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool BuyHook_v036(Sim sim, bool autonomous)
            {
                bool on = false;
                try { on = FddAdultBegin(sim); } catch (Exception) { sFddErrors++; try { FddAdultRestore(); } catch (Exception) { } on = false; }
                if (!on) return BuyOrig(sim, autonomous);
                try { return BuyOrig(sim, autonomous); }
                finally { try { FddAdultEnd(); } catch (Exception) { sFddErrors++; } }
            }
            public bool BuyOrig(Sim sim, bool autonomous) { return false; } // receives ShoppingRegister.BuyAndEatFood's original header
        }

        public class FddStoreHook
        {
            public Dictionary<string, List<StoreItem>> DictHook(Sim sim)
            {
                bool on = false;
                try { on = FddAdultBegin(sim); }
                catch (ResetException) { throw; }
                catch (Exception) { FddCount("registeradultonly", kFddErr); try { FddAdultRestore(); } catch (Exception) { } on = false; }
                if (!on) return DictOrig(sim);
                try { return DictOrig(sim); }
                finally { try { FddAdultEnd(); } catch (Exception) { FddCount("registeradultonly", kFddErr); } }
            }

            // DictHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public Dictionary<string, List<StoreItem>> DictHook_v036(Sim sim)
            {
                bool on = false;
                try { on = FddAdultBegin(sim); } catch (Exception) { sFddErrors++; try { FddAdultRestore(); } catch (Exception) { } on = false; }
                if (!on) return DictOrig(sim);
                try { return DictOrig(sim); }
                finally { try { FddAdultEnd(); } catch (Exception) { sFddErrors++; } }
            }
            public Dictionary<string, List<StoreItem>> DictOrig(Sim sim) { return null; } // receives FoodStoreRegister.ItemDictionary's original header
        }

        // ---- putawaydestroy ---------------------------------------------------------------------------------------
        // EA's PutServingContainerInFridge asks Lot.GetSharedFridgeInventory() (the selected Sim) after the animation and
        // destroys the leftovers when there is none. Then EA's call is skipped: PutAwayLeftovers.Run gets false and puts
        // the held leftovers down, as it does on a lot nobody owns.
        static bool FddKeepLeftovers(Fridge f, InteractionInstance instance)
        {
            if (f.LotCurrent == null || f.LotCurrent.GetSharedFridgeInventory() != null) return false;
            Sim a = instance == null ? null : instance.InstanceActor;
            if (!FoodFixCore.Applies(true, ShortcutOn("putawaydestroyhh"), IsPlayerSim(a))) return false;
            if (!ShortcutOn("putawaydestroy")) { FddCount("putawaydestroy", kFddWould); return false; }  // EA destroys them
            if (a != null) f.RemoveFromUseList(a);  // Run added it just before this call and adds it again on its retry
            FddCount("putawaydestroy", kFddFixed);
            return true;
        }

        public class FddFridgeHook
        {
            public bool PutHook(InteractionInstance instance, ServingContainer container)
            {
                bool keep = false;
                try { keep = FddKeepLeftovers((Fridge)(object)this, instance); }
                catch (ResetException) { throw; }
                catch (Exception) { FddCount("putawaydestroy", kFddErr); keep = false; }
                if (keep) return false;
                return PutOrig(instance, container);
            }

            // PutHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool PutHook_v036(InteractionInstance instance, ServingContainer container)
            {
                bool keep = false;
                try { keep = FddKeepLeftovers((Fridge)(object)this, instance); } catch (Exception) { sFddErrors++; keep = false; }
                if (keep) return false;
                return PutOrig(instance, container);
            }
            public bool PutOrig(InteractionInstance instance, ServingContainer container) { return false; } // receives Fridge.PutServingContainerInFridge's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string FddMissed()
        {
            if (sFddLogFrom < 0 || sFddLogTo < sFddLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sFddLogFrom; i < sFddLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': hooks in place (3: the 3 Patch calls of ApplyFoodData) and the refused ones (missed=), use-hook = the
        // UseUpIngredientsForOneServing swap ingrpickfirst rides on (FoodFix.cs), how often each code fix acted this
        // session (picks changed, register calls that hid adult-only food, leftovers kept), and per data item
        // fixed/skipped/errors since the game started (skipped: another mod changed the value).
        // 'result': one line per fix "<sw> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, errors <slot>=<n>" (each
        // also to ts3native.log with DiagLine, for the queue's logRequire); lines joined with " | ".
        static string FddResult()
        {
            int[] c = PatchCounters();
            List<string> l = new List<string>();
            foreach (string sw in kFddAll)
            {
                int w = FddSlot(sw, kFddWould);
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1]
                    + ", errors " + (w + 2) + "=" + c[w + 2];
                DiagLine(line);
                l.Add(line);
            }
            return string.Join(" | ", l.ToArray());
        }

        public static string FoodDataCheck(string op)
        {
            if (op == "result") return FddResult();
            if (op != "status") return "fooddata <status|result>";
            int[] cn = PatchCounters();
            int errors = 0;
            foreach (string f in kFddAll) errors += cn[FddSlot(f, kFddErr)];
            int hooks = EpSwapCount(typeof(FddBuyHook)) + EpSwapCount(typeof(FddStoreHook)) + EpSwapCount(typeof(FddFridgeHook));
            string data = "";
            string sw = "";
            foreach (string item in kFddItems)
            {
                int skipped;
                sFddSkipped.TryGetValue(item, out skipped);
                data += " " + item + "=" + cn[FddSlot(item, kFddFixed)] + "/" + skipped + "/" + cn[FddSlot(item, kFddErr)];
                sw += ShortcutOn(item) ? "1" : "0";
            }
            return "fooddata: status hooks=" + hooks + "/3 missed=" + FddMissed() + " use-hook=" + EpSwapCount(typeof(FodFridgeHook))
                + " ingrpickfirst=" + cn[FddSlot("ingrpickfirst", kFddFixed)] + " registeradultonly=" + cn[FddSlot("registeradultonly", kFddFixed)]
                + " putawaydestroy=" + cn[FddSlot("putawaydestroy", kFddFixed)] + data + " errors=" + errors
                + " not-found=" + (sFddMissing.Count == 0 ? "none" : string.Join(",", sFddMissing.ToArray()).Replace(' ', '_'))
                + " switches=" + sw + FodSw("ingrpickfirst") + FodSw("registeradultonly") + FodSw("putawaydestroy");
        }
    }
}

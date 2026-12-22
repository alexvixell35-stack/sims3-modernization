using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Food data force steps (repros <sw>-force, docs/2049): synchronous cases for ts3fixes FoodData.cs. Step "<sw>_force",
    // args {op: "setup"|"trigger"|"read"|"undo"}:
    //   data items (icecreamveg, barcrepes, tofuprep, venuecostfix, banananectar, neverspoil, barfoodflags, adultonlytypo):
    //     setup puts EA's shipped value back on one target (a recipe field, the banana's nectar value, one bar menu entry);
    //     trigger re-runs ts3fixes' world-load pass for that item only (Fixes.FoodDataApply(item)); read looks at the target.
    //   ingrpickfirst: an NPC holds one item of a recipe's specific slot and one of an earlier general slot; trigger runs EA's
    //     Recipe.UseUpIngredientsForOneServing (private; the swapped body) for the NPC.
    //   registeradultonly: a teen-or-younger NPC; trigger calls FoodStoreRegister.ItemDictionary (a register in the world,
    //     else one created out of world) and counts adult-only recipes in the prepared food list.
    //   read: line "<sw> force (switch off|on): <facts>; would N, fixed N, errors N; verdict: BROKEN|FIXED|NOBUG" and the
    //     counter deltas of the trigger. BROKEN = would up, nothing fixed, EA's outcome seen; FIXED = fixed up, no would,
    //     the fixed outcome seen. "undo" (and the next setup) takes back what setup changed or added.
    // putawaydestroy has no step: EA's PutServingContainerInFridge animates the Sim first (its own thread, a lot with no
    // fridge inventory the household owns); fooddata-check arms it.
    public static partial class Handlers
    {
        static readonly string[] sFdfCases = { "icecreamveg", "barcrepes", "tofuprep", "venuecostfix", "banananectar", "neverspoil", "barfoodflags",
            "adultonlytypo", "ingrpickfirst", "registeradultonly" };
        const int kFdfSlot0 = 23360;  // FoodData.cs: would 23360 + 3i, fixed + 1, errors + 2 (i: order of sFdfCases, putawaydestroy 10)
        const BindingFlags kFdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FdfUndoStep();
        delegate string FdfLook();
        delegate bool FdfUseUpFn(Sim sim, ref List<Ingredient> chosenIngredients);  // EA's private UseUpIngredientsForOneServing called like the game calls it, so the swapped hook runs

        static string sFdfCase, sFdfFacts;
        static readonly List<FdfUndoStep> sFdfUndo = new List<FdfUndoStep>();
        static int[] sFdfBase, sFdfAfter;
        static bool sFdfBug, sFdfFixed;
        static FdfLook sFdfLook;  // data items: "<facts>" after the trigger; sets sFdfBug / sFdfFixed
        static Sim sFdfSim;
        static Recipe sFdfRecipe;
        static Ingredient sFdfSpec, sFdfGen;
        static FoodStoreRegister sFdfReg;

        static void RegisterForceFoodData()
        {
            Dispatcher.Register("icecreamveg_force", delegate(Args a) { return ForceFoodData("icecreamveg", a); });
            Dispatcher.Register("barcrepes_force", delegate(Args a) { return ForceFoodData("barcrepes", a); });
            Dispatcher.Register("tofuprep_force", delegate(Args a) { return ForceFoodData("tofuprep", a); });
            Dispatcher.Register("venuecostfix_force", delegate(Args a) { return ForceFoodData("venuecostfix", a); });
            Dispatcher.Register("banananectar_force", delegate(Args a) { return ForceFoodData("banananectar", a); });
            Dispatcher.Register("neverspoil_force", delegate(Args a) { return ForceFoodData("neverspoil", a); });
            Dispatcher.Register("barfoodflags_force", delegate(Args a) { return ForceFoodData("barfoodflags", a); });
            Dispatcher.Register("adultonlytypo_force", delegate(Args a) { return ForceFoodData("adultonlytypo", a); });
            Dispatcher.Register("ingrpickfirst_force", delegate(Args a) { return ForceFoodData("ingrpickfirst", a); });
            Dispatcher.Register("registeradultonly_force", delegate(Args a) { return ForceFoodData("registeradultonly", a); });
        }

        static int[] FdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 23392) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without FoodData 23360-23392)");
            return c;
        }

        static object ForceFoodData(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { int n = FdfUndoAll(); Dictionary<string, object> u = Util.Obj(); u["undone"] = n; return u; }
            if (op == "setup")
            {
                FdfUndoAll();
                sFdfCase = sw; sFdfFacts = null; sFdfLook = null; sFdfSim = null; sFdfRecipe = null; sFdfSpec = sFdfGen = null; sFdfReg = null;
                sFdfBase = sFdfAfter = null; sFdfBug = sFdfFixed = false;
                string what = FdfSetup(sw);
                sFdfBase = (int[])FdfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["case"] = sw; r["setup"] = what;
                return r;
            }
            if (sFdfCase != sw || sFdfBase == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sFdfBase = (int[])FdfCounters().Clone();
                FdfTrigger(sw);
                sFdfAfter = (int[])FdfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = sFdfFacts;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFdfAfter == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = kFdfSlot0 + 3 * Array.IndexOf(sFdfCases, sw);
            int would = sFdfAfter[w] - sFdfBase[w], fixd = sFdfAfter[w + 1] - sFdfBase[w + 1], err = sFdfAfter[w + 2] - sFdfBase[w + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFdfBug ? "BROKEN" : fixd > 0 && would == 0 && sFdfFixed ? "FIXED" : "NOBUG";
            bool? on = ModOn(sw);
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFdfFacts + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + w] = would; res["fixed_" + (w + 1)] = fixd; res["errors_" + (w + 2)] = err;
            return res;
        }

        static int FdfUndoAll()
        {
            int n = sFdfUndo.Count;
            for (int i = n - 1; i >= 0; i--)
            {
                try { sFdfUndo[i](); } catch (Exception) { }
            }
            sFdfUndo.Clear();
            return n;
        }

        // ---- data items --------------------------------------------------------------------------------------------
        static object FdfNp(Recipe r)
        {
            FieldInfo f = typeof(Recipe).GetField("mNonPersistableData", kFdfAll);
            object np = f == null ? null : f.GetValue(r);
            if (np == null) throw new McpException("food data force: Recipe.mNonPersistableData not found");
            return np;
        }

        static FieldInfo FdfNpField(object np, string name)
        {
            FieldInfo f = np.GetType().GetField(name, kFdfAll);
            if (f == null) throw new McpException("food data force: Recipe+NonPersistableData." + name + " not found");
            return f;
        }

        // the first installed recipe of keys (index out), or a setup failure
        static Recipe FdfRecipe(string sw, string[] keys, out int index)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                Recipe r;
                if (Recipe.NameToRecipeHash.TryGetValue(keys[i], out r) && r != null) { index = i; return r; }
            }
            throw new McpException(sw + "_force: none of " + string.Join(", ", keys) + " is installed");
        }

        // field of target set to EA's shipped value (restored by undo); look: the value after the trigger
        static string FdfShipped(string sw, FieldInfo f, object target, string what, object bad, object want)
        {
            object keep = f.GetValue(target);
            f.SetValue(target, bad);
            if (!Equals(f.GetValue(target), bad)) throw new McpException(sw + "_force: could not set " + what + " to EA's shipped value " + bad);
            sFdfUndo.Add(delegate { f.SetValue(target, keep); });
            sFdfLook = delegate
            {
                object now = f.GetValue(target);
                sFdfBug = Equals(now, bad); sFdfFixed = Equals(now, want);
                return what + " set to EA's shipped " + bad + ", after the world-load pass " + now + " (fixed value " + want + ")";
            };
            return what + " = " + bad + " (EA's shipped value; was " + keep + ")";
        }

        static string FdfRecipeItem(string sw, string[] keys, string field, object bad, object[] want)
        {
            int i;
            Recipe r = FdfRecipe(sw, keys, out i);
            object np = FdfNp(r);
            return FdfShipped(sw, FdfNpField(np, field), np, r.Key + "." + field, bad, want[i]);
        }

        static object[] FdfAll(object v, int n) { object[] a = new object[n]; for (int i = 0; i < n; i++) a[i] = v; return a; }

        static List<string> FdfBar(string sw, string have, out string bar)
        {
            FieldInfo dataF = typeof(Bartending).GetField("sData", kFdfAll);
            System.Collections.IDictionary data = dataF == null ? null : dataF.GetValue(null) as System.Collections.IDictionary;
            if (data == null) throw new McpException(sw + "_force: Bartending.sData not loaded (no bar menus)");
            List<string> first = null;
            bar = null;
            FieldInfo foodsF = typeof(Bartending.BarData).GetField("mFoods", kFdfAll);
            if (foodsF == null) throw new McpException(sw + "_force: Bartending.BarData.mFoods not found");
            foreach (System.Collections.DictionaryEntry e in data)
            {
                List<string> foods = e.Value == null ? null : foodsF.GetValue(e.Value) as List<string>;
                if (foods == null) continue;
                if (first == null) { first = foods; bar = e.Key.ToString(); }
                if (have != null && foods.Contains(have)) { bar = e.Key.ToString(); return foods; }
            }
            if (first == null) throw new McpException(sw + "_force: no bar menu with a food list");
            return first;
        }

        // the bar menu's list as it was (restored by undo)
        static void FdfKeepList(List<string> l)
        {
            List<string> keep = new List<string>(l);
            sFdfUndo.Add(delegate { l.Clear(); l.AddRange(keep); });
        }

        static int FdfCountIn(List<string> l, string k) { int n = 0; foreach (string s in l) if (s == k) n++; return n; }

        static string FdfSetup(string sw)
        {
            switch (sw)
            {
                case "icecreamveg": return FdfRecipeItem(sw, new string[] { "IceCreamCone", "RainbowPop", "FreezerBunnyPop", "FudgePop" }, "mIsVegetarian", false, FdfAll(true, 4));
                case "neverspoil": return FdfRecipeItem(sw, new string[] { "EP9Empanada", "PineappleSpear", "FriedPlantains", "CubanSandwich" }, "mCanSpoil", false, FdfAll(true, 4));
                case "adultonlytypo": return FdfRecipeItem(sw, new string[] { "MacAndCheese", "AutumnSalad", "BellagianWaffles" }, "mAdultOnly", true, FdfAll(false, 3));
                case "venuecostfix": return FdfRecipeItem(sw, new string[] { "StuffedTurkey", "StuffedTursoykey", "BakedAngelFoodCake", "LobsterThermador", "VegetarianLobsterThermador", "PumpkinPie" },
                    "mVenueCost", 8, new object[] { 60, 60, 80, 80, 80, 15 });
                case "banananectar":
                {
                    IngredientData b;
                    if (!IngredientData.NameToDataMap.TryGetValue("Banana", out b) || b == null) throw new McpException(sw + "_force: no Banana ingredient data");
                    FieldInfo f = typeof(IngredientData).GetField("NectarValue", kFdfAll);
                    if (f == null) throw new McpException(sw + "_force: IngredientData.NectarValue not found");
                    return FdfShipped(sw, f, b, "Banana.NectarValue", 0, 7);
                }
                case "tofuprep":
                {
                    int i;
                    Recipe r = FdfRecipe(sw, new string[] { "TofuDog", "TriTipTofuSteak" }, out i);
                    string meat = i == 0 ? "HotDog" : "TriTipSteak";
                    object np = FdfNp(r);
                    FieldInfo tray = FdfNpField(np, "mFoodTrayArrangement"), board = FdfNpField(np, "mCuttingBoardPrepSteps");
                    object t0 = tray.GetValue(np), b0 = board.GetValue(np);
                    sFdfUndo.Add(delegate { tray.SetValue(np, t0); board.SetValue(np, b0); });
                    Recipe m;
                    if (Recipe.NameToRecipeHash.TryGetValue(meat, out m) && m != null)
                    {
                        object mnp = FdfNp(m);  // EA's shipped state: the meat recipe's prep (the trigger reloads the recipe's own)
                        tray.SetValue(np, tray.GetValue(mnp));
                        board.SetValue(np, board.GetValue(mnp));
                    }
                    return FdfShipped(sw, FdfNpField(np, "mRecipeClass"), np, r.Key + ".mRecipeClass", meat, r.Key) + ", prep of " + meat;
                }
                case "barcrepes":
                {
                    if (!Recipe.NameToRecipeHash.ContainsKey("Crepe") || Recipe.NameToRecipeHash.ContainsKey("Crepes")) throw new McpException(sw + "_force: needs the recipe key Crepe and no key Crepes");
                    string bar;
                    List<string> l = FdfBar(sw, "Crepe", out bar);
                    FdfKeepList(l);
                    int at = l.IndexOf("Crepe");
                    if (at >= 0) l[at] = "Crepes"; else l.Add("Crepes");
                    sFdfLook = delegate
                    {
                        int bad = FdfCountIn(l, "Crepes"), good = FdfCountIn(l, "Crepe");
                        sFdfBug = bad > 0; sFdfFixed = bad == 0 && good > 0;
                        return bar + " bar menu with EA's entry Crepes: after the world-load pass Crepes=" + bad + " Crepe=" + good;
                    };
                    return bar + " bar menu entry Crepes (EA's shipped key, no such recipe)";
                }
                case "barfoodflags":
                {
                    Recipe pick = null;
                    foreach (Recipe r in Recipe.Recipes) if (r != null && !r.CanMakeSingleServing && !r.CanMakeGroupServing && Recipe.NameToRecipeHash.ContainsKey(r.Key)) { pick = r; break; }
                    if (pick == null) throw new McpException(sw + "_force: no recipe without a serving flag");
                    string bar;
                    List<string> l = FdfBar(sw, null, out bar);
                    FdfKeepList(l);
                    if (!l.Contains(pick.Key)) l.Add(pick.Key);
                    string key = pick.Key;
                    sFdfLook = delegate
                    {
                        int n = FdfCountIn(l, key);
                        sFdfBug = n > 0; sFdfFixed = n == 0;
                        return bar + " bar menu with " + key + " (no single or group serving): after the world-load pass listed " + n;
                    };
                    return bar + " bar menu lists " + key + " (EA's shipped kind of entry)";
                }
                case "ingrpickfirst": return FdfPickSetup();
                case "registeradultonly": return FdfRegSetup();
            }
            throw new McpException("food data force: unknown case " + sw);
        }

        static void FdfTrigger(string sw)
        {
            if (sw == "ingrpickfirst") { FdfPickTrigger(); return; }
            if (sw == "registeradultonly") { FdfRegTrigger(); return; }
            MethodInfo m = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) { m = t.GetMethod("FoodDataApply", kFdfAll, null, new Type[] { typeof(string) }, null); if (m != null) break; }
            }
            if (m == null) throw new McpException(sw + "_force: Ts3Fixes.Fixes.FoodDataApply(string) not found (ts3fixes without PR 1124)");
            m.Invoke(null, new object[] { sw });
            sFdfFacts = sFdfLook();
        }

        // ---- ingrpickfirst -----------------------------------------------------------------------------------------
        // An NPC (household fridge present) gets two items: S for a specific slot and G for an earlier general slot that
        // S also matches (G the general slot's cheapest kind, not matching S's slot). EA's first match puts S in the general
        // slot and buys the specific one; the fixed pick puts S in its own slot and G in the general one.
        static string FdfPickSetup()
        {
            foreach (Sim s in FfNpcs(false))
            {
                Household h = s.Household;
                if (s.Inventory == null || h == null || h.SharedFridgeInventory == null || h.SharedFridgeInventory.Inventory == null) continue;
                foreach (Recipe r in Recipe.Recipes)
                {
                    List<IngredientData> sl = r == null ? null : r.IngredientsAll;
                    if (sl == null || r.IsSnack || r.IsPetFood) continue;
                    for (int g = 0; g < sl.Count; g++)
                    {
                        if (sl[g] == null || !sl[g].IsAbstract) continue;
                        IngredientData gd = IngredientData.GetCheapestIngredientOfAbstractType(sl[g].Key, false);
                        for (int p = g + 1; p < sl.Count && gd != null; p++)
                        {
                            if (sl[p] == null || sl[p].IsAbstract || sl[p].Key == gd.Key) continue;
                            Ingredient si = Ingredient.Create(sl[p]), gi = null;
                            bool ok = si != null && sl[g].IsIngredientMeOrAChildOfMe(si, null);
                            if (ok) { gi = Ingredient.Create(gd); ok = gi != null && sl[g].IsIngredientMeOrAChildOfMe(gi, null) && !sl[p].IsIngredientMeOrAChildOfMe(gi, null); }
                            // TryToAddTemporary: EA's TryToAdd destroys anything put in an NPC's inventory (Inventory.AddInternal
                            // testPurge) yet answers true; the 12-21 loads cooked with neither item there
                            if (ok) ok = s.Inventory.TryToAddTemporary(si) && s.Inventory.Contains(si);
                            if (ok && !(s.Inventory.TryToAddTemporary(gi) && s.Inventory.Contains(gi))) { if (s.Inventory.Contains(si)) s.Inventory.RemoveByForce(si); ok = false; }
                            if (!ok) { if (si != null) si.Destroy(); if (gi != null) gi.Destroy(); continue; }
                            Ingredient a1 = si, a2 = gi;
                            Sim owner = s;
                            sFdfUndo.Add(delegate
                            {
                                foreach (Ingredient x in new Ingredient[] { a1, a2 })
                                {
                                    if (x == null || x.HasBeenDestroyed) continue;
                                    if (owner.Inventory != null && owner.Inventory.Contains(x)) owner.Inventory.RemoveByForce(x);
                                    x.Destroy();
                                }
                            });
                            int funds = h.FamilyFunds, bills = s.UnpaidBills;
                            sFdfUndo.Add(delegate { if (h.FamilyFunds != funds) h.ModifyFamilyFunds(funds - h.FamilyFunds); s.UnpaidBills = bills; });
                            sFdfSim = s; sFdfRecipe = r; sFdfSpec = si; sFdfGen = gi;
                            return s.FullName + " holds " + sl[p].Key + " (slot " + p + ", specific) and " + gd.Key + " (for slot " + g + ", general " + sl[g].Key + "), recipe " + r.Key;
                        }
                    }
                }
            }
            throw new McpException("ingrpickfirst_force: no NPC with a household fridge, or no recipe with a general slot before a specific slot it matches");
        }

        static void FdfPickTrigger()
        {
            MethodInfo m = typeof(Recipe).GetMethod("UseUpIngredientsForOneServing", kFdfAll, null, new Type[] { typeof(Sim), typeof(List<Ingredient>).MakeByRefType() }, null);
            if (m == null) throw new McpException("ingrpickfirst_force: Recipe.UseUpIngredientsForOneServing not found");
            if (sFdfSpec.HasBeenDestroyed || sFdfGen.HasBeenDestroyed || !sFdfSim.Inventory.Contains(sFdfSpec) || !sFdfSim.Inventory.Contains(sFdfGen))
                throw new McpException("ingrpickfirst_force: the two items left " + sFdfSim.FullName + "'s inventory since setup; run setup again");
            int funds = sFdfSim.Household.FamilyFunds, bills = sFdfSim.UnpaidBills;
            List<Ingredient> used = new List<Ingredient>();
            bool ok = ((FdfUseUpFn)Delegate.CreateDelegate(typeof(FdfUseUpFn), sFdfRecipe, m))(sFdfSim, ref used);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
            if (used == null) used = new List<Ingredient>();
            foreach (Ingredient x in used) { Ingredient y = x; if (y != sFdfSpec && y != sFdfGen) sFdfUndo.Add(delegate { if (!y.HasBeenDestroyed) y.Destroy(); }); }
            bool spec = used.Contains(sFdfSpec), gen = used.Contains(sFdfGen);
            int paid = funds - sFdfSim.Household.FamilyFunds + sFdfSim.UnpaidBills - bills;
            sFdfBug = spec && !gen; sFdfFixed = spec && gen;
            sFdfFacts = sFdfSim.FullName + " cooks " + sFdfRecipe.Key + " (EA's UseUpIngredientsForOneServing " + ok + "): " + sFdfSpec.Data.Key + " used " + spec
                + ", " + sFdfGen.Data.Key + " used " + gen + " (left in inventory " + (!sFdfGen.HasBeenDestroyed && sFdfSim.Inventory.Contains(sFdfGen)) + "), " + used.Count + " items, paid " + paid;
        }

        // ---- registeradultonly -------------------------------------------------------------------------------------
        static string FdfRegSetup()
        {
            Recipe.MealTime now = Food.GetCurrentMealTime();
            Recipe adult = null;
            foreach (Recipe r in Recipe.Recipes) if (r != null && r.AdultOnly && r.RegisterValue > 0 && r.IsAvailableFor(now)) { adult = r; break; }
            if (adult == null) throw new McpException("registeradultonly_force: no adult-only recipe a register sells at this meal time (" + now + ")");
            Household act = Household.ActiveHousehold;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.TraitManager == null) continue;
                SimDescription d = s.SimDescription;
                if (d == null || !d.IsHuman || !d.TeenOrBelow || d.ToddlerOrBelow || d.Household == null || d.Household == act || d.TraitManager == null) continue;
                if (s.TraitManager.HasElement(TraitNames.Vegetarian) && !adult.IsVegetarian) continue;
                sFdfSim = s;
                break;
            }
            if (sFdfSim == null) throw new McpException("registeradultonly_force: no teen or child NPC (not in the active household) in the world");
            string where = "in world";
            foreach (FoodStoreRegister g in Sims3.Gameplay.Queries.GetObjects<FoodStoreRegister>()) { sFdfReg = g; break; }
            if (sFdfReg == null)
            {
                foreach (BuildBuyProduct p in Catalog())
                {
                    string nm = ((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant();
                    if (nm.IndexOf("register", StringComparison.Ordinal) < 0) continue;
                    GameObject o = null;
                    try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                    if (o == null) continue;
                    FoodStoreRegister c = o as FoodStoreRegister;
                    if (c == null) { o.Destroy(); continue; }
                    sFdfUndo.Add(delegate { if (!c.HasBeenDestroyed) c.Destroy(); });
                    sFdfReg = c;
                    where = "created out of world";
                    break;
                }
            }
            if (sFdfReg == null) throw new McpException("registeradultonly_force: no FoodStoreRegister in the world or the catalogue");
            return sFdfSim.FullName + " (" + sFdfSim.SimDescription.Age + ") at a FoodStoreRegister (" + where + "), " + adult.Key + " adult-only, sold at " + now;
        }

        static void FdfRegTrigger()
        {
            Dictionary<string, List<StoreItem>> d = sFdfReg.ItemDictionary(sFdfSim);
            List<StoreItem> food;
            if (d == null || !d.TryGetValue("prepared_food", out food) || food == null) throw new McpException("registeradultonly_force: ItemDictionary has no prepared_food list");
            int adult = 0;
            List<string> keys = new List<string>();
            foreach (StoreItem i in food)
            {
                Recipe r = i == null ? null : i.CustomData as Recipe;
                if (r == null || !r.AdultOnly) continue;
                adult++;
                if (keys.Count < 3) keys.Add(r.Key);
            }
            sFdfBug = adult > 0; sFdfFixed = adult == 0 && food.Count > 0;
            sFdfFacts = "FoodStoreRegister.ItemDictionary(" + sFdfSim.FullName + ", " + sFdfSim.SimDescription.Age + "): prepared food " + food.Count + ", adult-only " + adult
                + (keys.Count > 0 ? " (" + string.Join(", ", keys.ToArray()) + ")" : "");
        }
    }
}

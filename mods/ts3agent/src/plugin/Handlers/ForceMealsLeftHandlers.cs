using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12258 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // platecancelspoil also has mark (the dish of the last trigger gets a marker that goes into the save) and count (reads the marked dish).
    public static partial class Handlers
    {
        static void RegisterForceMealsLeft()
        {
            Dispatcher.Register("platecancelspoil_force", delegate (Args a) { return FmlsRun(a, 0); });
            Dispatcher.Register("putawaynohome_force", delegate (Args a) { return FmlsRun(a, 1); });
            Dispatcher.Register("stovepotclear_force", delegate (Args a) { return FmlsRun(a, 2); });
        }

        static readonly string[] kFmlsSwitch = { "platecancelspoil", "putawaynohome", "stovepotclear" };
        static readonly int[] kFmlsWould = { 115430, 115433, 115436 };
        const int kFmlsMark = 7741;  // food points no real meal has; food points are saved with the dish
        static int[] sFmlsBase;
        static bool sFmlsSet, sFmlsBad, sFmlsCut, sFmlsHadTimer, sFmlsMayRaw, sFmlsMayBurnt;
        static string sFmlsLine;
        static Sim sFmlsCook;
        static ServingContainer sFmlsDish;
        static readonly List<GameObject> sFmlsMade = new List<GameObject>();

        // An idle adult human NPC on a lot; his actions are cancelled.
        static Sim FmlsPick()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot
                    && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping
                    && s.Household != null && s.Parent == null && !s.IsHoldingAnything())
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // A real one from the catalogue (it needs its slots), placed near this point.
        static T FmlsReal<T>(string hint, Vector3 near) where T : GameObject
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                T t = o as T;
                if (t == null) { o.Destroy(); continue; }
                sFmlsMade.Add(o);
                FmlsPlace(o, near);
                return t;
            }
            throw new McpException("no " + typeof(T).Name + " in the catalogue");
        }

        static void FmlsPlace(GameObject o, Vector3 near)
        {
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(near);
            if (!GlobalFunctions.PlaceAtGoodLocation(o, at, false)) throw new McpException("no room for the " + o.GetType().Name);
        }

        delegate bool FmlsRecipeTest(Recipe r);

        static Recipe FmlsRecipe(string what, bool hardest, FmlsRecipeTest test)
        {
            Recipe best = null;
            foreach (Recipe r in Recipe.Recipes)
                if (r != null && r.ModelCodeVersion == ProductVersion.BaseGame && !r.IsPetFood && !r.IsSnack && r.CanSpoil && !string.IsNullOrEmpty(r.GroupServingContainer) && test(r)
                    && (best == null || (hardest ? r.CookingSkillLevelRequired > best.CookingSkillLevelRequired : r.CookingSkillLevelRequired < best.CookingSkillLevelRequired))) best = r;
            if (best == null) throw new McpException("no recipe for " + what);
            return best;
        }

        static CookingProcess FmlsProcess(Recipe r, IPartOfCookingProcess owner, Sim cook, GameObject at)
        {
            return new CookingProcess(r, null, at, cook.LotCurrent, Recipe.MealDestination.SurfaceOnly, Recipe.MealQuantity.Group, Recipe.MealRepetition.MakeOne, "", new string[0], owner, cook);
        }

        static InteractionInstance FmlsOrder(Type of, IGameObject target, Sim actor)
        {
            InteractionDefinition d = of.GetField("Singleton", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public).GetValue(null) as InteractionDefinition;
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Type FmlsType(string name)
        {
            Type t = typeof(Grillable).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects." + name, false);
            if (t == null) throw new McpException(name + " not found");
            return t;
        }

        static object FmlsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmlsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (part == 0 && op == "count") { r["line"] = "marked dish: " + FmlsState(FmlsMarked()); return r; }
            if (op == "setup") { FmlsUndo(); sFmlsSet = true; sFmlsCook = FmlsPick(); if (part == 1) FmlsColdPlace(); return r; }
            if (op == "undo") { r["undone"] = sFmlsSet; FmlsUndo(); return r; }
            if (!sFmlsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115438) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFmlsBase = (int[])c.Clone(); sFmlsLine = null; sFmlsBad = false;
                if (part == 0) FmlsGrill(); else if (part == 1) FmlsAway(); else FmlsPot();
                return r;
            }
            if (part == 0 && op == "mark")
            {
                FmlsPlated();
                sFmlsDish.CookingProcess.FoodPoints = kFmlsMark;
                r["line"] = "marked dish: " + FmlsState(sFmlsDish);
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmlsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part == 0)
            {
                FmlsPlated();
                sFmlsBad = sFmlsDish.GetTimeToNextSpoilageState() == PreparedFood.kInvalidSpoilageTime;
                sFmlsLine = FmlsState(sFmlsDish);
            }
            else if (part == 2)
            {
                Stove stove = (Stove)sFmlsMade[0];
                bool free = !stove.IsCookingSomething();
                sFmlsBad = !sFmlsMayBurnt || !free;
                sFmlsLine = "allowed for the burnt pot " + sFmlsMayBurnt + ", for one that is not burnt " + sFmlsMayRaw + ", stove free " + free;
                if (sFmlsMayRaw) sFmlsLine += " (must be refused)";
            }
            int ws = kFmlsWould[part];
            int would = c[ws] - sFmlsBase[ws], fixd = c[ws + 1] - sFmlsBase[ws + 1], err = c[ws + 2] - sFmlsBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 || part == 2 && sFmlsMayRaw ? "NOBUG" : would > 0 && fixd == 0 && sFmlsBad ? "BROKEN" : fixd > 0 && would == 0 && !sFmlsBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFmlsLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // ---- platecancelspoil: EA's own steps of the grill order after the food is done, with the cancel in the place EA tests for one.
        // SIMULATED: nobody walks or grills; the plate is put into the Sim's hand.

        static void FmlsGrill()
        {
            Sim cook = sFmlsCook;
            cook.SkillManager.AddElement(SkillNames.Cooking);
            Grill grill = FmlsReal<Grill>("grill", cook.Position);
            Recipe food = FmlsRecipe("the grill", false, delegate (Recipe r) { return !string.IsNullOrEmpty(r.ModelsAndMaterials.GrillModel_Uncooked) && !string.IsNullOrEmpty(r.ModelsAndMaterials.GroupServingFull); });
            Grillable raw = Grillable.CreateGrillable(food.ModelsAndMaterials.GrillModel_Uncooked);
            sFmlsMade.Add(raw);
            raw.CookingProcess = FmlsProcess(food, raw, cook, grill);
            raw.CookingProcess.CurrentStep = CookingStep.CookOnGrill;
            raw.CookingProcess.CookTimeLeftMinutes = 0f;
            raw.ParentToSlot(grill, Grill.kContainmentSlot);
            InteractionInstance order = FmlsOrder(FmlsType("Grillable_Grill"), raw, cook);
            sFmlsDish = raw.CookingProcess.CreateFinishedFood(raw, true);
            if (sFmlsDish == null) throw new McpException("setup: EA made no dish from the grilled food");
            sFmlsDish.ParentToSlot(cook, Sim.ContainmentSlots.RightHand);
            if (cook.GetObjectInRightHand() != sFmlsDish) throw new McpException("setup: the dish is not in the cook's hand");
            sFmlsHadTimer = sFmlsDish.GetTimeToNextSpoilageState() != PreparedFood.kInvalidSpoilageTime;
            bool had = cook.HasExitReason(ExitReason.UserCanceled);
            cook.AddExitReason(ExitReason.UserCanceled);
            try { sFmlsCut = order.CheckForCancelAndCleanup(); }
            finally
            {
                if (!had) cook.RemoveExitReason(ExitReason.UserCanceled);
                sFmlsDish.UnParent();
            }
            FmlsPlace(sFmlsDish, cook.Position);
        }

        static void FmlsPlated()
        {
            if (sFmlsHadTimer) throw new McpException("setup: the dish has a timer before the cancel (no verdict)");
            if (!sFmlsCut) throw new McpException("setup: EA's test did not see the cancel (no verdict)");
            if (sFmlsDish == null || sFmlsDish.HasBeenDestroyed || sFmlsDish.CookingProcess == null) throw new McpException("setup: the dish is gone (no verdict)");
        }

        static ServingContainer FmlsMarked()
        {
            foreach (ServingContainer s in Sims3.Gameplay.Queries.GetObjects<ServingContainer>())
                if (s.CookingProcess != null && s.CookingProcess.FoodPoints == kFmlsMark) return s;
            throw new McpException("the marked dish is not in this save");
        }

        static string FmlsState(ServingContainer s)
        {
            return "hours until it spoils " + s.GetTimeToNextSpoilageState().ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + ", quality " + s.CookingProcess.Quality + ", food points " + s.CookingProcess.FoodPoints;
        }

        // ---- putawaynohome: the last line of EA's test (our hook's place), called directly on a community lot and on a household's lot -----------------------------------------

        static Lot sFmlsTown, sFmlsHome;
        static string sFmlsWhy;
        static Fridge sFmlsCold;

        // Placed one step before the question: the engine's list of a lot's objects may not know a new one in the same tick.
        static void FmlsColdPlace()
        {
            Lot town = null, home = null;
            Fridge cold = null, new1 = null;
            foreach (Lot l in LotManager.AllLots)
                if (l != null && !l.IsWorldLot && l.Household != null && home == null && l.GetObjects<Fridge>().Length > 0) home = l;
            if (home == null) throw new McpException("no home with a fridge (setup failure, no verdict)");
            // EA's test asks for a fridge on the dish's own lot; a free place near a lot's entry can belong to the street or to the next lot
            for (int pass = 0; pass < 2 && cold == null; pass++)
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l.IsWorldLot || !l.IsCommunityLot || l.Household != null || l.GetSharedFridgeInventory() != null) continue;
                    if (pass == 0) { foreach (Fridge f in l.GetObjects<Fridge>()) if (f.InWorld) cold = f; }
                    else
                    {
                        if (new1 == null) new1 = FmlsReal<Fridge>("fridge", l.EntryPoint());
                        List<Vector3> spots = new List<Vector3>();
                        spots.Add(l.EntryPoint());
                        foreach (GameObject o in l.GetObjects<GameObject>()) { if (o.InWorld && !(o is Sim)) spots.Add(o.Position); if (spots.Count > 5) break; }
                        foreach (Vector3 v in spots)
                        {
                            World.FindGoodLocationParams at = new World.FindGoodLocationParams(v);
                            if (cold == null && GlobalFunctions.PlaceAtGoodLocation(new1, at, false) && new1.LotCurrent == l) cold = new1;
                        }
                    }
                    if (cold != null) { town = l; break; }
                }
            if (town == null) throw new McpException("no community lot takes a fridge (setup failure, no verdict)");
            sFmlsTown = town; sFmlsHome = home; sFmlsCold = cold;
        }

        static void FmlsAway()
        {
            Lot town = sFmlsTown, home = sFmlsHome;
            Fridge cold = sFmlsCold;
            if (cold == null || cold.HasBeenDestroyed || Array.IndexOf(town.GetObjects<Fridge>(), cold) < 0) throw new McpException("the engine does not list the fridge on the community lot (setup failure, no verdict)");
            bool there = FmlsOffered(town, cold.Position), ours = FmlsOffered(home, home.GetObjects<Fridge>()[0].Position);
            if (!ours) throw new McpException("the dish is refused on a household's lot too (setup failure, no verdict): " + sFmlsWhy);
            sFmlsBad = there;
            sFmlsLine = "offered on the community lot " + there + ", on a household lot " + ours;
        }

        static bool FmlsOffered(Lot at, Vector3 near)
        {
            Recipe food = FmlsRecipe("a group meal", false, delegate (Recipe r) { return !string.IsNullOrEmpty(r.ModelsAndMaterials.GroupServingFull); });
            ServingContainer dish = food.CreateFinishedFood(Recipe.MealQuantity.Group, Sims3.Gameplay.Objects.Quality.Nice) as ServingContainer;
            if (dish == null) throw new McpException("no dish");
            sFmlsMade.Add(dish);
            FmlsPlace(dish, near);
            if (dish.LotCurrent != at) throw new McpException("the dish is not on the lot (setup failure, no verdict)");
            if (ServingContainer.PutAwayLeftovers.CanContainerBePutAway(dish)) return true;
            sFmlsWhy = "in use " + dish.InUse + ", step " + (dish.CookingProcess == null ? "none" : dish.CookingProcess.CurrentStep.ToString()) + ", food left " + dish.HasFoodLeft() + ", spoiled " + dish.IsSpoiled;
            return false;
        }

        // ---- stovepotclear: EA's own test of Clean Up at a stove, then our step that takes the pot off it.
        // SIMULATED: nobody walks; the pot goes from the stove into the Sim's hand.

        static void FmlsPot()
        {
            Stove stove = FmlsReal<Stove>("stove", sFmlsCook.Position);
            Recipe food = FmlsRecipe("a pot", true, delegate (Recipe r) { List<string> m = r.ModelsAndMaterials.PotMaterials; return m != null && m.Count > (int)FoodCookState.Burnt && !string.IsNullOrEmpty(m[(int)FoodCookState.Burnt]); });
            Pot pot = GlobalFunctions.CreateObject("Pot", Vector3.OutOfWorld, 0, Vector3.UnitZ) as Pot;
            if (pot == null) throw new McpException("no pot");
            sFmlsMade.Add(pot);
            pot.CookingProcess = FmlsProcess(food, pot, sFmlsCook, stove);
            FoodProp stew = FoodProp.Create(food.ModelsAndMaterials.PotMaterial_Uncooked);
            stew.ParentToSlot(pot, Pot.kContainmentSlot);
            pot.ParentToSlot(stove, Slot.ContainmentSlot_3);
            InteractionInstance order = FmlsOrder(FmlsType("Pot_CleanUp"), pot, sFmlsCook);
            sFmlsMayRaw = order.Test();
            pot.CookingProcess.FoodState = FoodCookState.Burnt;
            pot.FoodCookStateChanged(FoodCookState.Burnt);
            sFmlsMayBurnt = order.Test();
            if (!sFmlsMayBurnt) return;
            System.Reflection.MethodInfo take = null;
            foreach (System.Reflection.Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null && (take = t.GetMethod("MlsOffStove")) != null) break;
            }
            if (take == null) throw new McpException("MlsOffStove not found (an older ts3fixes package)");
            take.Invoke(null, new object[] { sFmlsCook, pot, stove });
        }

        static void FmlsUndo()
        {
            if (sFmlsCook != null && !sFmlsCook.HasBeenDestroyed && sFmlsBase != null) sFmlsCook.InteractionQueue.CancelAllInteractions();
            if (sFmlsDish != null && !sFmlsDish.HasBeenDestroyed) sFmlsDish.Destroy();
            for (int k = sFmlsMade.Count - 1; k >= 0; k--) if (sFmlsMade[k] != null && !sFmlsMade[k].HasBeenDestroyed) sFmlsMade[k].Destroy();
            sFmlsMade.Clear();
            sFmlsTown = sFmlsHome = null; sFmlsCold = null;
            sFmlsDish = null; sFmlsCook = null; sFmlsBase = null; sFmlsLine = null;
            sFmlsSet = sFmlsCut = sFmlsHadTimer = sFmlsMayRaw = sFmlsMayBurnt = false;
        }
    }
}

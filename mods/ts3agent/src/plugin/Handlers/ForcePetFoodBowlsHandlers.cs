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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using EaCounter = Sims3.Gameplay.Objects.Counters.Counter;

namespace Ts3Agent
{
    // Forced repros for docs/12257 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // gourmetused is SIMULATED: EA's two fill orders are made, not given, and their food cost is called directly.
    // NPCs get EA's own orders at objects made for the test; undo takes the objects away and gives money and hunger back.
    public static partial class Handlers
    {
        static void RegisterForcePetFoodBowls()
        {
            Dispatcher.Register("catstealshare_force", delegate (Args a) { return FpfdRun(a, 0); });
            Dispatcher.Register("gourmetused_force", delegate (Args a) { return FpfdRun(a, 1); });
            Dispatcher.Register("babybowlagain_force", delegate (Args a) { return FpfdRun(a, 2); });
        }

        static readonly string[] kFpfdSwitch = { "catstealshare", "gourmetused", "babybowlagain" };
        const int kFpfdFirst = 115400;
        const BindingFlags kFpfdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate List<ServingContainer> FpfdFood(Sim sim);
        static int[] sFpfdBase;
        static bool sFpfdSet, sFpfdDone, sFpfdListed, sFpfdEnded;
        static Sim sFpfdSim;
        static readonly bool[] sFpfdPaid = new bool[2];
        static readonly List<GameObject> sFpfdMade = new List<GameObject>();
        static InteractionInstance sFpfdOrder;
        delegate bool FpfdCost();
        static ServingContainer sFpfdMeal;
        static float sFpfdHunger, sFpfdEndHunger;
        const float kFpfdCutHunger = -50f;  // low enough that EA's 100 for a whole serving is not cut off at the motive's maximum
        static int sFpfdServings;

        // An idle NPC on a lot; his actions are cancelled.
        // One at home first: on a lot where he is not greeted EA refuses most orders.
        static Sim FpfdPick(bool cat)
        {
            for (int pass = 0; pass < 2; pass++)
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || pass == 0 && (s.LotCurrent == null || !s.LotCurrent.CanSimTreatAsHome(s))) continue;
                if (s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.IsSleeping || s.Household == null || s.Parent != null || s.LotCurrent == null || s.LotCurrent.IsWorldLot) continue;
                SimDescription d = s.SimDescription;
                if (cat ? !s.IsCat || d.Child : !s.IsHuman || !d.YoungAdultOrAbove || d.Elder || d.IsPregnant || d.IsGhost || d.IsRobot || d.IsMummy || d.IsImaginaryFriend || s.Service != null || d.AssignedRole != null) continue;
                if (!cat && s.Inventory.Find<PetFood>() != null) continue;
                s.InteractionQueue.CancelAllInteractions();
                return s;
            }
            throw new McpException("no idle " + (cat ? "cat" : "adult") + " NPC on a lot (setup failure)");
        }

        static void FpfdNear(GameObject o, Sim s)
        {
            sFpfdMade.Add(o);
            if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(s.Position), false)) throw new McpException("no room for " + o.GetType().Name + " (setup failure)");
        }

        static T FpfdBuy<T>(string name, Sim near) where T : GameObject
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                string n = p.ObjectInstanceName;
                if (n == null || n.ToLowerInvariant().IndexOf(name) < 0) continue;
                GameObject go = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (go == null) continue;
                T t = go as T;
                if (t == null) { go.Destroy(); continue; }
                if (near != null) FpfdNear(t, near); else sFpfdMade.Add(t);
                return t;
            }
            throw new McpException("no " + typeof(T).Name + " in the catalogue (setup failure)");
        }

        static T FpfdModel<T>(string model, Sim near) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(model, ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no " + typeof(T).Name + " made (setup failure)");
            if (near != null) FpfdNear(t, near); else sFpfdMade.Add(t);
            return t;
        }

        static ServingContainer FpfdCook(bool pet, Recipe.MealQuantity q)
        {
            foreach (Recipe c in Recipe.Recipes)
            {
                if (c == null || c.IsPetFood != pet || !pet && (!c.Learnable || string.IsNullOrEmpty(c.GroupServingContainer) || Recipe.Snacks.Contains(c))) continue;
                GameObject g = c.CreateFinishedFood(q, Quality.Nice) as GameObject;
                ServingContainer m = g as ServingContainer;
                if (m != null && (pet ? m is PetFood : q == Recipe.MealQuantity.Group ? m is ServingContainerGroup : m is ServingContainerSingle)) { sFpfdMade.Add(m); return m; }
                if (g != null) g.Destroy();
            }
            throw new McpException("no " + (pet ? "pet food" : "meal") + " made (setup failure)");
        }

        static InteractionInstance FpfdGive(InteractionDefinition d, GameObject target, Sim s)
        {
            // a pet's order may be one that only autonomy gives: then as autonomy gives it, but urgent
            string why = "";
            for (int k = 0; k < 2; k++)
            {
                InteractionInstance i = d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), k == 1, true);
                InteractionInstanceParameters q = i.GetInteractionParameters();
                GreyedOutTooltipCallback tip = null;
                InteractionTestResult t = d.Test(ref q, ref tip);
                why += (k == 0 ? "by order " : ", on its own ") + t;
                if (IUtil.IsPass(t) && s.InteractionQueue.Add(i)) return i;
                if (s.IsHuman) break;
            }
            throw new McpException("the NPC does not take the order at " + target.GetType().Name + " (setup failure): " + why);
        }

        static object FpfdRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpfdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpfdUndo(); sFpfdSet = true; FpfdSetup(part); r["ready"] = true; return r; }
            if (op == "undo") { r["undone"] = sFpfdSet; FpfdUndo(); return r; }
            if (!sFpfdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFpfdFirst + 8) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpfdBase = (int[])c.Clone(); FpfdTrigger(part); r["given"] = true; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpfdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpfdFirst + part * 3;
            int would = c[ws] - sFpfdBase[ws], fixd = c[ws + 1] - sFpfdBase[ws + 1], err = c[ws + 2] - sFpfdBase[ws + 2];
            bool bug;
            string detail = FpfdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpfdSetup(int part)
        {
            if (part == 0)
            {
                Sim cat = sFpfdSim = FpfdPick(true);
                EaCounter counter = FpfdBuy<EaCounter>("counter", cat);
                sFpfdMeal = FpfdCook(false, Recipe.MealQuantity.Group);
                sFpfdMeal.AddToWorld();
                sFpfdMeal.ParentToSlot(counter, Cabinetry.kContainmentSlotCenterBase);
                if (!ServingContainer.StealFoodPet.IsInValidSlot(sFpfdMeal)) throw new McpException("the platter is in no place for a cat, counter " + counter.Section + " (setup failure)");
                sFpfdHunger = cat.Motives.GetValue(CommodityKind.Hunger);
                return;
            }
            Sim s = sFpfdSim = FpfdPick(false);
            if (part == 1)
            {
                FpfdBuy<PetBowl>("petbowl", null);
                FpfdBuy<PetBowl>("petbowl", null);
                sFpfdMeal = FpfdCook(true, Recipe.MealQuantity.Single);
                if (!s.Inventory.TryToAddTemporary(sFpfdMeal) || sFpfdMeal.HasBeenDestroyed || s.Inventory.Find<PetFood>() == null) throw new McpException("the pet food does not go into the inventory (setup failure)");
                return;
            }
            ServingContainer meal = FpfdCook(false, Recipe.MealQuantity.Single);
            HighChairBase.BabyBowl bowl = FpfdModel<HighChairBase.BabyBowl>("Bowl", null);
            bowl.CookingProcess = meal.CookingProcess;
            FpfdNear(bowl, s);
            sFpfdMeal = bowl;
            EaCounter under = FpfdBuy<EaCounter>("counter", s);  // it stands on a counter, not on the floor
            FoodProcessor mill = FpfdBuy<FoodProcessor>("foodprocessor", null);
            mill.AddToWorld();
            mill.ParentToSlot(under, Cabinetry.kContainmentSlotCenterBase);
            if (mill.Parent != under) throw new McpException("the food processor does not stand on the counter, " + under.Section + " (setup failure)");
            FpfdBuy<HighChair>("highchair", s).Toddler = s;  // only so that the order is offered; it is stopped before the chair
        }

        static void FpfdTrigger(int part)
        {
            Sim s = sFpfdSim;
            if (part == 0)
            {
                s.Motives.SetValue(CommodityKind.Hunger, kFpfdCutHunger);
                sFpfdServings = ((ServingContainerGroup)sFpfdMeal).NumServingsLeft;
                sFpfdOrder = FpfdGive(ServingContainer.StealFoodPet.Singleton, sFpfdMeal, s);
            }
            else if (part == 1)
            {
                FpfdFill(s);
                return;
            }
            else
            {
                Type serve = typeof(HighChairBase).GetNestedType("ServeFood", kFpfdAll);
                FpfdFood food = (FpfdFood)Delegate.CreateDelegate(typeof(FpfdFood), serve.GetMethod("GetPreparedFood", kFpfdAll));  // bind-ok: EA's list itself is not hooked
                sFpfdListed = food(s).Contains(sFpfdMeal);
                if (!sFpfdListed) return;
                HighChair chair = null;
                foreach (GameObject g in sFpfdMade) if (g is HighChair) chair = (HighChair)g;
                object d = serve.GetNestedType("Definition", kFpfdAll).GetConstructor(new Type[] { typeof(ServingContainer), typeof(string[]), typeof(string) }).Invoke(new object[] { sFpfdMeal, new string[0], "" });
                sFpfdOrder = FpfdGive((InteractionDefinition)d, chair, s);
            }
            Simulator.AddObject(new OneShotFunctionTask(delegate { FpfdWatch(part); }));
        }

        // SIMULATED: both orders are made while the portion is in the inventory, as when the player gives them one after the other, then EA's
        // DoFoodCost runs for each, then the end of our hook on the fill animation (PfdEaten) for the first. No walk, no animation.
        static void FpfdFill(Sim s)
        {
            MethodInfo cost = typeof(PetBowl.FeedPetGourmet).GetMethod("DoFoodCost", kFpfdAll, null, Type.EmptyTypes, null);
            Type fixes = FindType("Ts3Fixes.Fixes");
            MethodInfo eaten = fixes == null ? null : fixes.GetMethod("PfdEaten", kFpfdAll);
            if (cost == null || eaten == null) throw new McpException("not found: PetBowl.FeedPetGourmet.DoFoodCost or Fixes.PfdEaten");
            List<PetBowl.FeedPetGourmet> orders = new List<PetBowl.FeedPetGourmet>();
            foreach (GameObject g in sFpfdMade)
                if (g is PetBowl) orders.Add((PetBowl.FeedPetGourmet)PetBowl.FeedPetGourmet.FillWithGourmet.CreateInstance(g, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            foreach (PetBowl.FeedPetGourmet o in orders)
                if (o.mFoodToUse != sFpfdMeal) throw new McpException("an order does not hold the test's portion (setup failure)");
            for (int k = 0; k < 2; k++)
            {
                FpfdCost pay = (FpfdCost)Delegate.CreateDelegate(typeof(FpfdCost), orders[k], cost);  // bind-ok: concrete override on the order's own class
                sFpfdPaid[k] = pay();
                if (k == 0) eaten.Invoke(null, new object[] { sFpfdMeal });
            }
            sFpfdDone = true;
        }

        // Every tick until the moment of the test, at most three sim-hours.
        static void FpfdWatch(int part)
        {
            InteractionInstance w = sFpfdOrder;
            DateAndTime start = SimClock.CurrentTime();
            float ate = -1f;
            while (sFpfdSet && w != null && sFpfdOrder == w && !sFpfdDone && SimClock.ElapsedTime(TimeUnit.Hours, start) < 3f)
            {
                Sim s = sFpfdSim;
                if (part == 0 && s.CurrentInteraction == w && w.mCurrentStateMachine != null)
                {
                    float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                    if (ate < 0f) ate = now;
                    else if (now - ate > 8f)
                    {
                        s.Motives.SetValue(CommodityKind.Hunger, kFpfdCutHunger);  // he is fed while he eats too; the end counts from here
                        sFpfdDone = true;
                        s.InteractionQueue.CancelInteraction(w.Id, ExitReason.UserCanceled);
                    }
                }
                else if (part == 2)
                {
                    HighChairBase.ServeHeldFood h = s.CurrentInteraction as HighChairBase.ServeHeldFood;
                    if (h != null && h.FoodBowl == sFpfdMeal) { sFpfdDone = true; s.InteractionQueue.CancelAllInteractions(); }
                }
                Simulator.Sleep(0u);
            }
            // the values at the end of the order, before hunger falls again
            while (part == 0 && sFpfdSet && w != null && sFpfdOrder == w && sFpfdDone && !sFpfdEnded && SimClock.ElapsedTime(TimeUnit.Hours, start) < 4f)
            {
                if (sFpfdSim.CurrentInteraction != w)
                {
                    sFpfdEndHunger = sFpfdSim.Motives.GetValue(CommodityKind.Hunger);
                    sFpfdServings -= ((ServingContainerGroup)sFpfdMeal).NumServingsLeft;
                    sFpfdEnded = true;
                }
                else Simulator.Sleep(0u);
            }
        }

        static string FpfdRead(int part, out bool bug)
        {
            Sim s = sFpfdSim;
            string does = s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name;
            if (part == 0)
            {
                if (!sFpfdEnded) throw new McpException("the cat was not stopped while it ate (setup failure, no verdict); it does " + does);
                bug = sFpfdServings > 0;
                bool whole = sFpfdEndHunger - kFpfdCutHunger > 75f;  // EA adds 100 for the whole serving, the share for 8 to 9 minutes of 20 is about 40
                if (bug != whole) throw new McpException("mixed result, no verdict: servings gone " + sFpfdServings + ", hunger " + kFpfdCutHunger + " to " + sFpfdEndHunger);
                return "a cat stopped after about 8 of the minutes at the platter: serving gone " + bug + ", fed for a whole serving " + whole + " (hunger " + (int)kFpfdCutHunger + " to " + (int)sFpfdEndHunger + ")";
            }
            if (part == 1)
            {
                if (!sFpfdDone || !sFpfdPaid[0]) throw new McpException("the first bowl was not paid for (setup failure, no verdict)");
                bool left = !sFpfdMeal.HasBeenDestroyed;
                bug = sFpfdPaid[1] && left;
                if (!bug && (sFpfdPaid[1] || left)) throw new McpException("mixed result, no verdict: second bowl for free " + sFpfdPaid[1] + ", portion left over " + left);
                return "one portion, two bowls: second bowl filled for free " + sFpfdPaid[1] + ", used portion left over " + left;
            }
            if (sFpfdListed && !sFpfdDone) throw new McpException("the bowl is offered but the NPC never carried it to the chair (no verdict); he does " + does);
            bug = !sFpfdListed;
            return "a full baby bowl on the lot: offered " + sFpfdListed + ", carried to the high chair without the food processor " + sFpfdDone;
        }

        static void FpfdUndo()
        {
            sFpfdDone = true;  // ends the task
            Sim s = sFpfdSim;
            if (s != null && !s.HasBeenDestroyed)
            {
                s.InteractionQueue.CancelAllInteractions();
                if (sFpfdMeal is ServingContainerGroup) s.Motives.SetValue(CommodityKind.Hunger, sFpfdHunger);
            }
            for (int k = sFpfdMade.Count - 1; k >= 0; k--)
            {
                GameObject g = sFpfdMade[k];
                if (g == null || g.HasBeenDestroyed) continue;
                if (g is HighChair) ((HighChair)g).Toddler = null;
                g.Destroy();
            }
            sFpfdMade.Clear();
            Array.Clear(sFpfdPaid, 0, 2);
            sFpfdSim = null; sFpfdOrder = null;
            sFpfdMeal = null; sFpfdBase = null;
            sFpfdSet = sFpfdDone = sFpfdListed = sFpfdEnded = false;
        }
    }
}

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
    // NPCs get EA's own orders at objects made for the test; undo takes the objects away and gives money and hunger back.
    public static partial class Handlers
    {
        static void RegisterForcePetFoodBowls()
        {
            Dispatcher.Register("catstealshare_force", delegate (Args a) { return FpfdRun(a, 0); });
            Dispatcher.Register("gourmetused_force", delegate (Args a) { return FpfdRun(a, 1); });
            Dispatcher.Register("babybowlagain_force", delegate (Args a) { return FpfdRun(a, 2); });
            Dispatcher.Register("tipgone_force", delegate (Args a) { return FpfdRun(a, 3); });
        }

        static readonly string[] kFpfdSwitch = { "catstealshare", "gourmetused", "babybowlagain", "tipgone" };
        const int kFpfdFirst = 115400;
        const BindingFlags kFpfdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate List<ServingContainer> FpfdFood(Sim sim);
        static int[] sFpfdBase;
        static bool sFpfdSet, sFpfdDone, sFpfdListed;
        static readonly Sim[] sFpfdSims = new Sim[3];
        static readonly int[] sFpfdFunds = new int[3];
        static readonly List<GameObject> sFpfdMade = new List<GameObject>();
        static readonly InteractionInstance[] sFpfdOrder = new InteractionInstance[2];
        static readonly bool[] sFpfdLeft = new bool[2];
        static ServingContainer sFpfdMeal;
        static float sFpfdHunger, sFpfdCutHunger;
        static int sFpfdServings;

        static FieldInfo FpfdField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kFpfdAll);
            if (f == null) throw new McpException("not found: " + t.Name + "." + name);
            return f;
        }

        // An NPC on a lot with a household unlike the others' picked so far; his actions are cancelled.
        static Sim FpfdPick(bool cat)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || Array.IndexOf(sFpfdSims, s) >= 0 || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.IsSleeping || s.Household == null || s.Parent != null || s.LotCurrent == null || s.LotCurrent.IsWorldLot) continue;
                SimDescription d = s.SimDescription;
                if (cat ? !s.IsCat || d.Child : !s.IsHuman || !d.YoungAdultOrAbove || d.Elder || d.IsPregnant || d.IsGhost || d.IsRobot || d.IsMummy || d.IsImaginaryFriend || s.Service != null || d.AssignedRole != null) continue;
                bool same = false;
                foreach (Sim o in sFpfdSims) if (o != null && o.Household == s.Household) same = true;
                if (same || !cat && (s.FamilyFunds < 100 || s.Inventory.Find<PetFood>() != null)) continue;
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
                FpfdNear(t, near);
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
            InteractionInstance i = d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the NPC does not take the order at " + target.GetType().Name + " (setup failure)");
            return i;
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
            if (c == null || c.Length <= kFpfdFirst + 11) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpfdBase = (int[])c.Clone(); FpfdTrigger(part); r["given"] = true; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpfdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpfdFirst + part * 3;
            int would = c[ws] - sFpfdBase[ws], fixd = c[ws + 1] - sFpfdBase[ws + 1], err = c[ws + 2] - sFpfdBase[ws + 2];
            bool bug;
            string detail = FpfdRead(part, out bug);
            int least = part == 3 ? 2 : 1;  // two places for the tip
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would >= least && fixd == 0 && bug ? "BROKEN" : fixd >= least && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpfdSetup(int part)
        {
            if (part == 0)
            {
                Sim cat = sFpfdSims[0] = FpfdPick(true);
                EaCounter counter = FpfdBuy<EaCounter>("counter", cat);
                sFpfdMeal = FpfdCook(false, Recipe.MealQuantity.Group);
                sFpfdMeal.AddToWorld();
                sFpfdMeal.ParentToSlot(counter, Cabinetry.kContainmentSlotCenterBase);
                if (!ServingContainer.StealFoodPet.IsInValidSlot(sFpfdMeal)) throw new McpException("the platter is in no place for a cat, counter " + counter.Section + " (setup failure)");
                sFpfdHunger = cat.Motives.GetValue(CommodityKind.Hunger);
                return;
            }
            Sim s = sFpfdSims[0] = FpfdPick(false);
            if (part == 1)
            {
                FpfdBuy<PetBowl>("petbowl", s);
                FpfdBuy<PetBowl>("petbowl", s);
                sFpfdMeal = FpfdCook(true, Recipe.MealQuantity.Single);
                if (!s.Inventory.TryToAdd(sFpfdMeal)) throw new McpException("the pet food does not go into the inventory (setup failure)");
                return;
            }
            if (part == 2)
            {
                ServingContainer meal = FpfdCook(false, Recipe.MealQuantity.Single);
                HighChairBase.BabyBowl bowl = FpfdModel<HighChairBase.BabyBowl>("Bowl", null);
                bowl.CookingProcess = meal.CookingProcess;
                FpfdNear(bowl, s);
                sFpfdMeal = bowl;
                FpfdBuy<FoodProcessor>("foodprocessor", s);
                FpfdBuy<HighChair>("highchair", s).Toddler = s;  // only so that the order is offered; it is stopped before the chair
                return;
            }
            Sim t = sFpfdSims[1] = FpfdPick(false), p = sFpfdSims[2] = FpfdPick(false);
            for (int k = 0; k < 3; k++) sFpfdFunds[k] = sFpfdSims[k].FamilyFunds;
            PoolTable pool = FpfdBuy<PoolTable>("pool", s);
            GraffitiSurface mural = FpfdModel<GraffitiSurface>("BookWritten", t);  // any model will do: nobody paints
            GameObject[] at = { pool, mural };
            for (int k = 0; k < 2; k++)
            {
                GameObject jar = GlobalFunctions.CreateObjectOutOfWorld("TipJar") as GameObject;
                if (jar == null) throw new McpException("no tip jar (setup failure)");
                FpfdNear(jar, sFpfdSims[k]);
                FpfdField(at[k].GetType(), "mTipJar").SetValue(at[k], jar);
            }
            FpfdField(typeof(PoolTable), "mCurrentShooter").SetValue(pool, p);
            FpfdField(typeof(PoolTable), "mCurrentGameState").SetValue(pool, PoolTable.GameState.PerformingForTips);
            FpfdField(typeof(GraffitiSurface), "mPainter").SetValue(mural, p);
            FpfdField(typeof(GraffitiSurface), "mPainterSkillLevel").SetValue(mural, 10);
            mural.AddToUseList(p);
        }

        static void FpfdTrigger(int part)
        {
            Sim s = sFpfdSims[0];
            if (part == 0)
            {
                s.Motives.SetValue(CommodityKind.Hunger, -50f);
                sFpfdServings = ((ServingContainerGroup)sFpfdMeal).NumServingsLeft;
                sFpfdOrder[0] = FpfdGive(ServingContainer.StealFoodPet.Singleton, sFpfdMeal, s);
            }
            else if (part == 1)
            {
                foreach (GameObject g in sFpfdMade) if (g is PetBowl) FpfdGive(PetBowl.FeedPetGourmet.FillWithGourmet, g, s);
                return;
            }
            else if (part == 2)
            {
                Type serve = typeof(HighChairBase).GetNestedType("ServeFood", kFpfdAll);
                FpfdFood food = (FpfdFood)Delegate.CreateDelegate(typeof(FpfdFood), serve.GetMethod("GetPreparedFood", kFpfdAll));  // bind-ok: EA's list itself is not hooked
                sFpfdListed = food(s).Contains(sFpfdMeal);
                if (!sFpfdListed) return;
                HighChair chair = null;
                foreach (GameObject g in sFpfdMade) if (g is HighChair) chair = (HighChair)g;
                object d = serve.GetNestedType("Definition", kFpfdAll).GetConstructor(new Type[] { typeof(ServingContainer), typeof(string[]), typeof(string) }).Invoke(new object[] { sFpfdMeal, new string[0], "" });
                sFpfdOrder[0] = FpfdGive((InteractionDefinition)d, chair, s);
            }
            else
            {
                Type tip = typeof(PoolTable).GetNestedType("Tip", kFpfdAll).GetNestedType("Definition", kFpfdAll);
                object d = tip.GetConstructor(new Type[] { typeof(string), typeof(float) }).Invoke(new object[] { "", 10f });
                Type mural = typeof(GraffitiSurface).GetNestedType("Tip", kFpfdAll);
                foreach (GameObject g in sFpfdMade)
                {
                    if (g is PoolTable) sFpfdOrder[0] = FpfdGive((InteractionDefinition)d, g, s);
                    if (g is GraffitiSurface) sFpfdOrder[1] = FpfdGive((InteractionDefinition)mural.GetField("Singleton", kFpfdAll).GetValue(null), g, sFpfdSims[1]);
                }
            }
            Simulator.AddObject(new OneShotFunctionTask(delegate { FpfdWatch(part); }));
        }

        // Every tick until the moment of the test, at most three sim-hours.
        static void FpfdWatch(int part)
        {
            InteractionInstance w = sFpfdOrder[0];
            DateAndTime start = SimClock.CurrentTime();
            float ate = -1f;
            while (sFpfdSet && w != null && sFpfdOrder[0] == w && !sFpfdDone && SimClock.ElapsedTime(TimeUnit.Hours, start) < 3f)
            {
                Sim s = sFpfdSims[0];
                if (part == 0 && s.CurrentInteraction == w && w.mCurrentStateMachine != null)
                {
                    float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                    if (ate < 0f) ate = now;
                    else if (now - ate > 8f)
                    {
                        sFpfdCutHunger = s.Motives.GetValue(CommodityKind.Hunger);
                        sFpfdDone = true;
                        s.InteractionQueue.CancelInteraction(w.Id, ExitReason.UserCanceled);
                    }
                }
                else if (part == 2)
                {
                    HighChairBase.ServeHeldFood h = s.CurrentInteraction as HighChairBase.ServeHeldFood;
                    if (h != null && h.FoodBowl == sFpfdMeal) { sFpfdDone = true; s.InteractionQueue.CancelAllInteractions(); }
                }
                else if (part == 3)
                {
                    for (int k = 0; k < 2; k++)
                    {
                        Sim p = sFpfdSims[k];
                        InteractionInstance i = sFpfdOrder[k];
                        if (sFpfdLeft[k] || i == null || p.CurrentInteraction != i || !p.IsRouting) continue;
                        if (k == 0) FpfdField(typeof(PoolTable), "mCurrentGameState").SetValue(i.Target, PoolTable.GameState.None);
                        else
                        {
                            FpfdField(typeof(GraffitiSurface), "mPainter").SetValue(i.Target, null);
                            FpfdField(typeof(GraffitiSurface), "mPainterSkillLevel").SetValue(i.Target, 0);
                        }
                        sFpfdLeft[k] = true;
                    }
                    sFpfdDone = sFpfdLeft[0] && sFpfdLeft[1];
                }
                Simulator.Sleep(0u);
            }
        }

        static string FpfdRead(int part, out bool bug)
        {
            Sim s = sFpfdSims[0];
            string does = s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name;
            if (part == 0)
            {
                if (!sFpfdDone || s.CurrentInteraction == sFpfdOrder[0]) throw new McpException("the cat was not stopped while it ate (setup failure, no verdict); it does " + does);
                int gone = sFpfdServings - ((ServingContainerGroup)sFpfdMeal).NumServingsLeft;
                float now = s.Motives.GetValue(CommodityKind.Hunger);
                bug = gone > 0;
                bool whole = now - sFpfdCutHunger > 75f;  // EA adds 100 for the whole serving, the share for 8 to 9 minutes of 20 is about 40
                if (bug != whole) throw new McpException("mixed result, no verdict: servings gone " + gone + ", hunger " + sFpfdCutHunger + " to " + now);
                return "a cat stopped after about 8 of the minutes at the platter: serving gone " + bug + ", fed for a whole serving " + whole + " (hunger " + (int)sFpfdCutHunger + " to " + (int)now + ")";
            }
            if (part == 1)
            {
                int full = 0;
                foreach (GameObject g in sFpfdMade) if (g is PetBowl && ((PetBowl)g).FilledWithGourmetFood) full++;
                if (full == 0) throw new McpException("no bowl was filled (setup failure, no verdict); the NPC does " + does);
                bool left = !sFpfdMeal.HasBeenDestroyed;
                bug = full == 2 && left;
                if (!bug && (full == 2 || left)) throw new McpException("mixed result, no verdict: bowls filled " + full + ", portion left over " + left);
                return "one portion, two bowls: second bowl filled for free " + (full == 2) + ", used portion left over " + left;
            }
            if (part == 2)
            {
                if (sFpfdListed && !sFpfdDone) throw new McpException("the bowl is offered but the NPC never carried it to the chair (no verdict); he does " + does);
                bug = !sFpfdListed;
                return "a full baby bowl on the lot: offered " + sFpfdListed + ", carried to the high chair without the food processor " + sFpfdDone;
            }
            if (!sFpfdDone) throw new McpException("walks to the jar seen: pool " + sFpfdLeft[0] + ", mural " + sFpfdLeft[1] + " (setup failure, no verdict)");
            for (int k = 0; k < 2; k++) if (sFpfdSims[k].CurrentInteraction == sFpfdOrder[k]) throw new McpException("a tip order still runs (setup failure, no verdict)");
            bug = s.FamilyFunds < sFpfdFunds[0];
            return "player and painter stopped during the walk to the jar: pool tip paid " + bug;
        }

        static void FpfdUndo()
        {
            sFpfdDone = true;  // ends the task
            for (int k = 0; k < 3; k++)
            {
                Sim s = sFpfdSims[k];
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (sFpfdFunds[k] != 0) s.ModifyFunds(sFpfdFunds[k] - s.FamilyFunds);
            }
            if (sFpfdMeal is ServingContainerGroup && sFpfdSims[0] != null && !sFpfdSims[0].HasBeenDestroyed) sFpfdSims[0].Motives.SetValue(CommodityKind.Hunger, sFpfdHunger);
            for (int k = sFpfdMade.Count - 1; k >= 0; k--)
            {
                GameObject g = sFpfdMade[k];
                if (g == null || g.HasBeenDestroyed) continue;
                if (g is HighChair) ((HighChair)g).Toddler = null;
                if (g is GraffitiSurface && sFpfdSims[2] != null) g.RemoveFromUseList(sFpfdSims[2]);
                g.Destroy();
            }
            sFpfdMade.Clear();
            Array.Clear(sFpfdSims, 0, 3); Array.Clear(sFpfdFunds, 0, 3); Array.Clear(sFpfdOrder, 0, 2); Array.Clear(sFpfdLeft, 0, 2);
            sFpfdMeal = null; sFpfdBase = null;
            sFpfdSet = sFpfdDone = sFpfdListed = false;
        }
    }
}

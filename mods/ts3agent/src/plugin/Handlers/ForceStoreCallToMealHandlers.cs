using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // storecalltomeal_force (repro storecalltomeal-force, docs/2112): the store teppanyaki grill, wood fire oven and deep
    // fryer push EA's CallToMeal with every actor on the lot and an empty menu text (the fryer keeps the cook in the list).
    //   {op: "setup"}   the active Sim is the cook: clears its queue and puts a group serving (EA's Recipe.CreateFinishedFood)
    //                   next to it. Remembers the dish.
    //   {op: "trigger"} builds the fryer's call (CallToMeal.Definition(lot.GetAllActors(), "", no path), priority High) and
    //                   runs it with EA's InteractionInstance.RunInteractionWithoutCleanup (what EA's ImmediateInteractionTask calls; synchronous, so the counters and the queued
    //                   Grab A Serving entries are read right after it), then cancels the entries it queued so nobody eats.
    //   {op: "read"}    line "storecalltomeal force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = the store list was kept (would counter up) and the cook has two entries or a Sim outside EA's
    //                   list has one; FIXED = the list was trimmed (fixed counter up), the cook has one entry and nobody
    //                   outside EA's list has one.
    //   {op: "undo"}    destroys the dish.
    //   cake: true (setup; repro weddingcakecall-force): the dish is a buy-catalog WeddingCake (first product whose name or
    //                   instance name holds "wedding" and that makes a WeddingCake) instead of a recipe serving; read then
    //                   judges weddingcakecall's counters (would 29604 / fixed 29605 / dropped 29606 / errors 29607) and
    //                   names the line "weddingcakecall force". The call is the same list (every actor, the cook included,
    //                   empty menu text: the cake cut's own definition shape); the cook is outside EA's list and is no
    //                   party guest, so it is always the Sim the fix takes out.
    public static partial class Handlers
    {
        static void RegisterForceStoreCallToMeal() { Dispatcher.Register("storecalltomeal_force", ForceStoreCallToMeal); }

        static Sim sSctmCook;
        static ServingContainerGroup sSctmDish;
        static int[] sSctmBase, sSctmAfter;
        static int sSctmStore, sSctmEa, sSctmCookN, sSctmOutside, sSctmInside;
        static bool sSctmRan, sSctmCake;
        const int kWccWould = 29604, kWccFixed = 29605, kWccDropped = 29606, kWccErr = 29607;
        const int kSctmWould = 27400, kSctmFixed = 27401, kSctmDropped = 27402, kSctmErr = 27403;

        static int[] SctmCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSctmErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static List<InteractionInstance> SctmGrabs(Sim s, ServingContainerGroup dish)
        {
            List<InteractionInstance> r = new List<InteractionInstance>();
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return r;
            foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                if (ii is ServingContainerGroup.ServingContainerGroup_GrabAServing && ii.Target == dish) r.Add(ii);
            return r;
        }

        static object ForceStoreCallToMeal(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sSctmDish != null; SctmUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                SctmUndo();
                Sim cook = Sim.ActiveActor;
                if (cook == null || cook.HasBeenDestroyed || !cook.InWorld || cook.LotCurrent == null || cook.InteractionQueue == null)
                    throw new McpException("storecalltomeal_force: no active Sim in the world");
                bool cake = a.Bool("cake", false);
                string made;
                ServingContainerGroup dish = cake ? SctmMakeCake(out made) : SctmMakeServing(out made);
                dish.SetPosition(cook.Position + cook.ForwardVector);
                dish.SetForward(Vector3.UnitZ);
                dish.AddToWorld();
                if (dish.LotCurrent == null) { dish.Destroy(); throw new McpException("storecalltomeal_force: the dish is on no lot"); }
                cook.InteractionQueue.CancelAllInteractions();
                sSctmCook = cook; sSctmDish = dish; sSctmBase = null; sSctmAfter = null; sSctmCake = cake;
                Dictionary<string, object> r = Util.Obj();
                r["cook"] = cook.FullName; r["dish"] = made; r["lot_actors"] = cook.LotCurrent.GetAllActorsCount();
                return r;
            }
            if (sSctmCook == null || sSctmDish == null || sSctmCook.HasBeenDestroyed || sSctmDish.HasBeenDestroyed || sSctmCook.LotCurrent == null)
                throw new McpException("storecalltomeal_force: run op setup first");
            if (op == "trigger")
            {
                List<Sim> all = sSctmCook.LotCurrent.GetAllActors(); // the fryer's list: every actor, the cook included
                InteractionObjectPair iop = ServingContainerGroup.CallToMeal.GetCallToMealInteractionForEveryone(sSctmCook, sSctmDish);
                List<Sim> ea = ((ServingContainerGroup.CallToMeal.Definition)iop.InteractionDefinition).SelectedSims;
                ServingContainerGroup.CallToMeal.Definition def = new ServingContainerGroup.CallToMeal.Definition(new List<Sim>(all), string.Empty, new string[0]);
                InteractionInstance inst = def.CreateInstance(sSctmDish, sSctmCook, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                sSctmBase = (int[])SctmCounters().Clone();
                sSctmRan = inst.RunInteractionWithoutCleanup(); // the call EA's ImmediateInteractionTask makes after its Test
                sSctmAfter = (int[])SctmCounters().Clone();
                sSctmStore = all.Count; sSctmEa = ea.Count; sSctmCookN = 0; sSctmOutside = 0; sSctmInside = 0;
                foreach (Sim s in all)
                {
                    List<InteractionInstance> grabs = SctmGrabs(s, sSctmDish);
                    if (s == sSctmCook) sSctmCookN += grabs.Count; else if (ea.Contains(s)) sSctmInside += grabs.Count; else sSctmOutside += grabs.Count;
                    foreach (InteractionInstance g in grabs) s.InteractionQueue.CancelInteraction(g.Id, ExitReason.CanceledByScript);
                }
                Dictionary<string, object> t = Util.Obj();
                t["ran"] = sSctmRan; t["cook_entries"] = sSctmCookN; t["outside_entries"] = sSctmOutside; t["inside_entries"] = sSctmInside;
                return t;
            }
            if (op != "read") throw new McpException("storecalltomeal_force: op setup|trigger|read|undo");
            if (sSctmAfter == null) throw new McpException("storecalltomeal_force: run op trigger before read");
            int iw = sSctmCake ? kWccWould : kSctmWould, ifx = sSctmCake ? kWccFixed : kSctmFixed, idr = sSctmCake ? kWccDropped : kSctmDropped, ier = sSctmCake ? kWccErr : kSctmErr;
            int would = sSctmAfter[iw] - sSctmBase[iw], fixedN = sSctmAfter[ifx] - sSctmBase[ifx];
            int dropped = sSctmAfter[idr] - sSctmBase[idr], err = sSctmAfter[ier] - sSctmBase[ier];
            string name = sSctmCake ? "weddingcakecall" : "storecalltomeal";
            int extra = (sSctmCookN > 1 ? sSctmCookN - 1 : 0) + sSctmOutside;
            bool? on = ModOn(name);
            string verdict = err > 0 || !sSctmRan ? "NOBUG" : would > 0 && fixedN == 0 && extra > 0 ? "BROKEN" : fixedN > 0 && would == 0 && extra == 0 && sSctmCookN == 1 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = name + " force (switch " + (on == true ? "on" : "off") + "): cook " + sSctmCook.FullName + ", store list " + sSctmStore
                + " (EA's list " + sSctmEa + "), Grab A Serving queued: cook " + sSctmCookN + ", Sims outside EA's list " + sSctmOutside + ", Sims in EA's list "
                + sSctmInside + "; store list kept " + would + ", trimmed " + fixedN + " (Sims taken out " + dropped + "), errors " + err + "; verdict: " + verdict;
            res["would_" + iw] = would; res["fixed_" + ifx] = fixedN; res["dropped_" + idr] = dropped; res["errors_" + ier] = err;
            return res;
        }

        static ServingContainerGroup SctmMakeServing(out string made)
        {
            Recipe recipe = null;
            foreach (Recipe c in Recipe.Recipes)
                if (c != null && !string.IsNullOrEmpty(c.GroupServingContainer) && !Recipe.Snacks.Contains(c)) { recipe = c; break; }
            if (recipe == null) throw new McpException("storecalltomeal_force: no group recipe");
            ServingContainerGroup dish = recipe.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice) as ServingContainerGroup;
            if (dish == null) throw new McpException("storecalltomeal_force: recipe " + recipe.Key + " made no group serving");
            made = recipe.Key;
            return dish;
        }

        static WeddingCake SctmMakeCake(out string made)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                string n = ((p.CatalogName ?? "") + " " + (p.ObjectInstanceName ?? "")).ToLowerInvariant();
                if (n.IndexOf("wedding") < 0) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                WeddingCake cake = g as WeddingCake;
                if (cake != null)
                {
                    // EA cuts the cake (CutWeddingCake: SetToServed) before the partner's CallToMeal; on an uncut cake Grab A Serving's Test refuses every Sim
                    FieldInfo served = typeof(WeddingCake).GetField("mbIsServed", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (served == null) { cake.Destroy(); throw new McpException("storecalltomeal_force: WeddingCake.mbIsServed not found"); }
                    served.SetValue(cake, true);
                    made = p.ObjectInstanceName;
                    return cake;
                }
                if (g != null) g.Destroy();
            }
            throw new McpException("storecalltomeal_force: no WeddingCake in the buy catalog");
        }

        static void SctmUndo()
        {
            if (sSctmDish != null && !sSctmDish.HasBeenDestroyed)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    foreach (InteractionInstance g in SctmGrabs(s, sSctmDish)) s.InteractionQueue.CancelInteraction(g.Id, ExitReason.CanceledByScript);
                sSctmDish.Destroy();
            }
            sSctmDish = null; sSctmCook = null; sSctmBase = null; sSctmAfter = null;
        }
    }
}

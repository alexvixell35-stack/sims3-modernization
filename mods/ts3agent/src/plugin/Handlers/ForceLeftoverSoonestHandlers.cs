using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // leftoversoonest_force (repro leftoversoonest-force, docs/2186): the fridge's autonomous Eat Leftovers (the definition
    // with no chosen dish) takes a random container of the shared fridge in Fridge_EatLeftovers.Init.
    //   {op: "setup"}   the active Sim, a fridge on its home lot, and four finished group meals (EA's Recipe.CreateFinishedFood,
    //                   a vegetarian recipe that can spoil) put in the shared fridge inventory with EA's TryToAdd; their
    //                   spoilage alarms are set with EA's AddSpoilageAlarm to 1 h (the first) and 30-32 h (the rest).
    //   {op: "trigger", tries?: 16} EA's own Fridge_EatLeftovers.Singleton.CreateInstance(fridge, sim, autonomous) that many
    //                   times (CreateInstance runs Init; nothing is queued, so no Sim moves) and reads each instance's
    //                   ChosenContainer. The counters are taken right around this synchronous loop.
    //   {op: "read"}    line "leftoversoonest force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the loop's counter deltas.
    //                   BROKEN = some picks were a later-spoiling plate and the would counter rose; FIXED = every pick was the
    //                   soonest plate and the fixed counter rose.
    //   {op: "undo"}    takes the four meals out of the fridge and destroys them.
    public static partial class Handlers
    {
        static void RegisterForceLeftoverSoonest() { Dispatcher.Register("leftoversoonest_force", ForceLeftoverSoonest); }

        static Sim sLsfSim;
        static Fridge sLsfFridge;
        static List<ServingContainer> sLsfMade = new List<ServingContainer>();
        static int[] sLsfBase, sLsfAfter;
        static int sLsfSoon, sLsfLater, sLsfTries;
        static float sLsfSoonHours;
        const int kLsfWould = 47010, kLsfNpc = 47011, kLsfHh = 47012, kLsfErr = 47013, kLsfSame = 47014;

        static int[] LsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kLsfSame) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // Sim-hours until the container's spoilage alarm fires (lot manager, then the global one); 0 = none.
        static float LsfHours(ServingContainer c)
        {
            FieldInfo f = typeof(PreparedFood).GetField("mSpoilageAlarm", BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) throw new McpException("PreparedFood.mSpoilageAlarm not found");
            AlarmHandle h = (AlarmHandle)f.GetValue(c);
            if (h == AlarmHandle.kInvalidHandle) return 0f;
            float t = c.GetTimeLeft(h, TimeUnit.Hours);
            if (t <= 0f) t = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours);
            return t;
        }

        static object ForceLeftoverSoonest(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { int n = LsfUndo(); Dictionary<string, object> u = Util.Obj(); u["removed"] = n; return u; }
            if (op == "setup")
            {
                LsfUndo();
                Sim sim = Util.ActiveSim();
                Household hh = Household.ActiveHousehold;
                if (sim == null || hh == null || hh.LotHome == null) throw new McpException("leftoversoonest_force: no active Sim with a home lot");
                Fridge fridge = null;
                foreach (Fridge f in hh.LotHome.GetObjects<Fridge>())
                    if (f != null && !f.HasBeenDestroyed && f.LotCurrent != null && f.LotCurrent.GetSharedFridgeInventory(sim) != null) { fridge = f; break; }
                if (fridge == null) throw new McpException("leftoversoonest_force: no fridge with a shared inventory on the active household's home lot");
                Recipe recipe = null;
                foreach (Recipe r in Recipe.Recipes)
                    if (r != null && r.IsVegetarian && r.CanSpoil && !string.IsNullOrEmpty(r.GroupServingContainer) && r.SingleServingContainer != "PlateChild"
                        && !Recipe.Snacks.Contains(r)) { recipe = r; break; }
                if (recipe == null) throw new McpException("leftoversoonest_force: no vegetarian group recipe that can spoil");
                Sims3.Gameplay.Inventory inv = fridge.LotCurrent.GetSharedFridgeInventory(sim).Inventory;
                float[] hours = { 1f, 30f, 31f, 32f };
                foreach (float h in hours)
                {
                    ServingContainer g = recipe.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice) as ServingContainer;
                    if (g == null) throw new McpException("leftoversoonest_force: recipe " + recipe.Key + " made no group serving");
                    if (!inv.TryToAdd(g)) { g.Destroy(); throw new McpException("leftoversoonest_force: the shared fridge refused the meal"); }
                    sLsfMade.Add(g);
                    g.AddSpoilageAlarm(h);
                }
                sLsfSim = sim; sLsfFridge = fridge; sLsfAfter = null;
                sLsfBase = (int[])LsfCounters().Clone();
                Dictionary<string, object> res = Util.Obj();
                res["sim"] = sim.FullName; res["fridge"] = Util.Id(fridge.ObjectId.Value); res["recipe"] = recipe.Key; res["made"] = sLsfMade.Count;
                List<object> hl = new List<object>();
                foreach (ServingContainer g in sLsfMade) hl.Add(LsfHours(g));
                res["hours_left"] = hl;
                return res;
            }
            if (sLsfSim == null || sLsfFridge == null || sLsfMade.Count == 0) throw new McpException("leftoversoonest_force: run op setup first");
            if (op == "trigger")
            {
                Type t = typeof(Fridge).Assembly.GetType("Sims3.Gameplay.Objects.Appliances.Fridge_EatLeftovers");
                FieldInfo single = t == null ? null : t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo chosen = t == null ? null : t.GetField("ChosenContainer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                InteractionDefinition def = single == null ? null : single.GetValue(null) as InteractionDefinition;
                if (def == null || chosen == null) throw new McpException("leftoversoonest_force: Fridge_EatLeftovers.Singleton / ChosenContainer not found");
                // the plate that spoils soonest among EA's candidates for this Sim (ours at 1 h unless the save holds a sooner one)
                Sims3.Gameplay.Inventory inv = sLsfFridge.LotCurrent.GetSharedFridgeInventory(sLsfSim).Inventory;
                float best = 0f;
                foreach (ServingContainer c in inv.FindAll<ServingContainer>(true))
                {
                    float h = LsfHours(c);
                    if (h > 0f && !c.IsSpoiled && c.HasFoodLeft() && (best <= 0f || h < best)) best = h;
                }
                if (best <= 0f) throw new McpException("leftoversoonest_force: no plate in the fridge has a running spoilage alarm");
                sLsfSoonHours = best;
                sLsfTries = (int)a.Long("tries", 16);
                sLsfSoon = 0; sLsfLater = 0;
                sLsfBase = (int[])LsfCounters().Clone();
                for (int i = 0; i < sLsfTries; i++)
                {
                    InteractionInstance inst = def.CreateInstance(sLsfFridge, sLsfSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    ServingContainer pick = chosen.GetValue(inst) as ServingContainer;
                    if (pick != null && LsfHours(pick) <= best + 0.01f && LsfHours(pick) > 0f) sLsfSoon++; else sLsfLater++;
                }
                sLsfAfter = (int[])LsfCounters().Clone();
                Dictionary<string, object> tr = Util.Obj();
                tr["tries"] = sLsfTries; tr["soonest"] = sLsfSoon; tr["later"] = sLsfLater; tr["soonest_hours"] = best;
                return tr;
            }
            if (op != "read") throw new McpException("leftoversoonest_force: op setup|trigger|read|undo");
            if (sLsfAfter == null) throw new McpException("leftoversoonest_force: run op trigger before read");
            int would = sLsfAfter[kLsfWould] - sLsfBase[kLsfWould], npc = sLsfAfter[kLsfNpc] - sLsfBase[kLsfNpc], hhc = sLsfAfter[kLsfHh] - sLsfBase[kLsfHh],
                err = sLsfAfter[kLsfErr] - sLsfBase[kLsfErr], same = sLsfAfter[kLsfSame] - sLsfBase[kLsfSame];
            bool? on = ModOn("leftoversoonest");
            string verdict = err > 0 ? "NOBUG" : sLsfLater > 0 && would > 0 && npc + hhc == 0 ? "BROKEN" : sLsfLater == 0 && npc + hhc > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> o = Util.Obj();
            o["line"] = "leftoversoonest force (switch " + (on == true ? "on" : "off") + "): " + sLsfSim.FullName + ", " + sLsfMade.Count
                + " leftovers added (soonest spoils in " + sLsfSoonHours.ToString("0.0") + " h), " + sLsfTries + " autonomous Eat Leftovers picks: soonest "
                + sLsfSoon + ", later " + sLsfLater + "; would " + would + ", fixed " + (npc + hhc) + ", already soonest " + same + ", errors " + err
                + "; verdict: " + verdict;
            o["would_47010"] = would; o["fixed_npc_47011"] = npc; o["fixed_hh_47012"] = hhc; o["errors_47013"] = err; o["same_47014"] = same;
            return o;
        }

        static int LsfUndo()
        {
            int n = 0;
            foreach (ServingContainer g in sLsfMade)
            {
                if (g == null || g.HasBeenDestroyed) continue;
                if (g.ItemComp != null && g.ItemComp.InventoryParent != null) g.ItemComp.InventoryParent.RemoveByForce(g);
                g.Destroy();
                n++;
            }
            sLsfMade.Clear();
            return n;
        }
    }
}

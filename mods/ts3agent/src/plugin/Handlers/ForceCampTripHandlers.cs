using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/10700 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // campfridge and camprepair let the home lot count as a base camp until undo; packcamp makes a real trip to France.
    public static partial class Handlers
    {
        static void RegisterForceCampTrip()
        {
            Dispatcher.Register("campfridge_force", delegate (Args a) { return FctRun(a, 0); });
            Dispatcher.Register("camprepair_force", delegate (Args a) { return FctRun(a, 1); });
            Dispatcher.Register("packcamp_force", delegate (Args a) { return FctRun(a, 2); });
        }

        static readonly string[] kFctSwitch = { "campfridge", "camprepair", "packcamp" };
        static readonly int[] kFctWould = { 94000, 94003, 94006 };
        const BindingFlags kFctAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFctBase;
        static bool sFctSet;
        delegate void FctVoidFn();
        static readonly List<GameObject> sFctFood = new List<GameObject>();
        static readonly FieldInfo sFctKind = typeof(Lot).GetField("mCommercialSubType", kFctAll);
        static Lot sFctLot;
        static object sFctWas;
        static GameObject sFctBroke;
        static LotLocation sFctPuddle;
        static string sFctWhat;
        static int sFctOthers;

        // The home lot answers "base camp" until undo: EA asks only this field, and a real camp exists only abroad.
        static void FctCamp()
        {
            Sim s = Sim.ActiveActor;
            if (s == null || s.LotHome == null) throw new McpException("no played Sim with a home");
            sFctLot = s.LotHome;
            sFctWas = sFctKind.GetValue(sFctLot);
            sFctKind.SetValue(sFctLot, CommercialLotSubType.kEP1_BaseCamp);
            if (!sFctLot.IsBaseCampLotType) throw new McpException("the home lot does not count as a base camp");
        }

        static List<SleepingBag> FctBags()
        {
            List<SleepingBag> r = new List<SleepingBag>();
            foreach (Sim s in Household.ActiveHousehold.Sims) r.AddRange(s.Inventory.FindAll<SleepingBag>(false));
            return r;
        }

        // Everything the travellers carry, without sleeping bags.
        static int FctCarried()
        {
            int n = 0;
            foreach (Sim s in Household.ActiveHousehold.Sims) n += s.Inventory.FindAll<GameObject>(false).Count - s.Inventory.FindAll<SleepingBag>(false).Count;
            return n;
        }

        static SleepingBag FctNewBag()
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.CatalogName ?? "").ToLowerInvariant().IndexOf("sleeping bag") < 0 && (p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("sleepingbag") < 0) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (g is SleepingBag) return (SleepingBag)g;
                if (g != null) g.Destroy();
            }
            throw new McpException("no sleeping bag in the catalogue (Generations not installed?)");
        }

        // One bag put down by the played Sim, as EA's Place order ends, and one that belongs to the lot.
        static object FctDo(string what, Dictionary<string, object> r)
        {
            if (what != "place") throw new McpException("op do: what is place");
            if (!GameUtils.IsOnVacation()) throw new McpException("not on a trip");
            Sim me = Sim.ActiveActor;
            for (int i = 0; i < 2; i++)
            {
                SleepingBag b = FctNewBag();
                Vector3 pos = me.LotHome.GetCenterPosition(), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(b, ref pos, ref fwd)) { b.Destroy(); throw new McpException("no room for a sleeping bag"); }
                b.SetPosition(pos);
                b.SetForward(fwd);
                b.AddToWorld();
                b.Placed = true;
                if (i == 0) b.PostPlacedBehavior(me);
            }
            sFctOthers = FctCarried();
            r["others"] = sFctOthers;
            return r;
        }

        static object FctRun(Args a, int part)
        {
            RequireLive();
            string sw = kFctSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FctUndo(); sFctSet = true; FctSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFctSet; FctUndo(); return r; }
            if (!sFctSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 94008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFctBase = (int[])c.Clone(); FctTrigger(part, r); return r; }
            if (op == "do") return FctDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFctBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFctWould[part];
            int would = c[ws] - sFctBase[ws], fixd = c[ws + 1] - sFctBase[ws + 1], err = c[ws + 2] - sFctBase[ws + 2];
            bool bug;
            string detail = FctRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FctSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFctSwitch[part];
            switch (sw)
            {
                case "campfridge":
                {
                    FctCamp();
                    SharedFridgeInventory f = Household.ActiveHousehold.SharedFridgeInventory;
                    if (f == null || f.Inventory == null) throw new McpException("no fridge inventory");
                    foreach (IngredientData d in IngredientData.IngredientDataList)
                    {
                        if (d.IsAbstract || sFctFood.Count > 1) continue;
                        Ingredient i = Ingredient.Create(d);
                        if (i == null) continue;
                        if (!f.Inventory.TryToAdd(i)) throw new McpException("the fridge refused the food");
                        sFctFood.Add(i);
                    }
                    if (sFctFood.Count < 2) throw new McpException("no two ingredients");
                    break;
                }
                case "camprepair":
                {
                    FctCamp();
                    Lot home = Sim.ActiveActor.LotHome;
                    foreach (GameObject o in home.GetObjects<GameObject>())
                        if (sFctBroke == null && !o.InUse && o.InWorld && o.Repairable != null && !o.Repairable.Broken) sFctBroke = o;
                    if (sFctBroke == null) throw new McpException("nothing at home that can break");
                    sFctBroke.Repairable.BreakObject();
                    sFctPuddle = PuddleManager.AddPuddle(sFctBroke.Position);
                    if (!sFctBroke.Repairable.Broken) throw new McpException("the game did not break " + sFctBroke.GetType().Name);
                    break;
                }
                case "packcamp":
                {
                    if (GameUtils.IsOnVacation()) throw new McpException("start at home");
                    foreach (SleepingBag b in FctBags()) b.Destroy();
                    break;
                }
            }
        }

        static void FctTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFctSwitch[part];
            switch (sw)
            {
                case "campfridge":
                {
                    ((FctVoidFn)Delegate.CreateDelegate(typeof(FctVoidFn), typeof(LotManager).GetMethod("CleanUpLotsAndInventories", kFctAll)))();  // bind-ok: static
                    break;
                }
                case "camprepair":
                {
                    Sim.ActiveActor.LotHome.MagicallyCleanUp(true);
                    break;
                }
                case "packcamp":
                {
                    sFctWhat = "not placed yet";
                    break;
                }
            }
        }

        static string FctRead(int part, out bool bug)
        {
            string sw = kFctSwitch[part];
            if (sw == "campfridge")
            {
                int left = 0;
                foreach (GameObject g in sFctFood) if (g != null && !g.HasBeenDestroyed && g.InInventory) left++;
                bug = left < sFctFood.Count;
                return "after the 3:00 cleaning " + left + " of " + sFctFood.Count + " ingredients are in the fridge of the base camp";
            }
            if (sw == "camprepair")
            {
                bool wet = false;
                foreach (LotLocation l in World.GetPuddles(sFctLot.LotId, LotLocation.Invalid)) if (l == sFctPuddle) wet = true;
                bug = sFctBroke.Repairable.Broken;
                return "after the cleaning the " + sFctBroke.GetType().Name + " is " + (bug ? "still broken" : "repaired") + ", the puddle " + (wet ? "is there" : "is gone");
            }
            int bags = FctBags().Count, others = FctCarried();
            bug = bags == 0;
            if (bags > 1 || others != sFctOthers) sFctWhat = "WRONG COUNT";  // doubled, lost, or the lot's own bag came along
            else sFctWhat = "counts right";
            if (sFctWhat == "WRONG COUNT") bug = !bug;
            return "one bag of the family and one of the lot stood at the camp; at home the travellers carry " + bags + " bag(s), other things " + sFctOthers + " before and " + others + " after, " + sFctWhat;
        }

        static void FctUndo()
        {
            if (sFctLot != null) { sFctKind.SetValue(sFctLot, sFctWas); sFctLot = null; }
            foreach (GameObject g in sFctFood)
                if (g != null && !g.HasBeenDestroyed)
                {
                    if (g.InInventory) Household.ActiveHousehold.SharedFridgeInventory.Inventory.RemoveByForce(g);
                    g.Destroy();
                }
            sFctFood.Clear();
            if (sFctBroke != null)
            {
                if (!sFctBroke.HasBeenDestroyed && sFctBroke.Repairable.Broken) sFctBroke.Repairable.ForceRepaired(null);
                PuddleManager.RemovePuddle(sFctBroke.LotCurrent.LotId, sFctPuddle);
                sFctBroke = null;
            }
            sFctWhat = null;
            sFctSet = false; sFctBase = null;
        }
    }
}

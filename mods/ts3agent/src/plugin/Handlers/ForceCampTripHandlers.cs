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
            Dispatcher.Register("campfridge_force", delegate (Args a) { return FctwRun(a, 0); });
            Dispatcher.Register("camprepair_force", delegate (Args a) { return FctwRun(a, 1); });
            Dispatcher.Register("packcamp_force", delegate (Args a) { return FctwRun(a, 2); });
        }

        static readonly string[] kFctwSwitch = { "campfridge", "camprepair", "packcamp" };
        static readonly int[] kFctwWould = { 94000, 94003, 94006 };
        const BindingFlags kFctwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFctwBase;
        static bool sFctwSet;
        delegate void FctwVoidFn();
        static readonly List<GameObject> sFctwFood = new List<GameObject>();
        static readonly FieldInfo sFctwKind = typeof(Lot).GetField("mCommercialSubType", kFctwAll);
        static Lot sFctwLot;
        static object sFctwWas;
        static GameObject sFctwBroke;
        static LotLocation sFctwPuddle;
        static string sFctwWhat;
        static int sFctwOthers;

        // The home lot answers "base camp" until undo: EA asks only this field, and a real camp exists only abroad.
        static void FctwCamp()
        {
            Sim s = Sim.ActiveActor;
            if (s == null || s.LotHome == null) throw new McpException("no played Sim with a home");
            sFctwLot = s.LotHome;
            sFctwWas = sFctwKind.GetValue(sFctwLot);
            sFctwKind.SetValue(sFctwLot, CommercialLotSubType.kEP1_BaseCamp);
            if (!sFctwLot.IsBaseCampLotType) throw new McpException("the home lot does not count as a base camp");
        }

        static List<SleepingBag> FctwBags()
        {
            List<SleepingBag> r = new List<SleepingBag>();
            foreach (Sim s in Household.ActiveHousehold.Sims) r.AddRange(s.Inventory.FindAll<SleepingBag>(false));
            return r;
        }

        // Everything the travellers carry, without sleeping bags.
        static int FctwCarried()
        {
            int n = 0;
            foreach (Sim s in Household.ActiveHousehold.Sims) n += s.Inventory.FindAll<GameObject>(false).Count - s.Inventory.FindAll<SleepingBag>(false).Count;
            return n;
        }

        static SleepingBag FctwNewBag()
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
        static object FctwDo(string what, Dictionary<string, object> r)
        {
            if (what != "place") throw new McpException("op do: what is place");
            if (!GameUtils.IsOnVacation()) throw new McpException("not on a trip");
            Sim me = Sim.ActiveActor;
            for (int i = 0; i < 2; i++)
            {
                SleepingBag b = FctwNewBag();
                Vector3 pos = me.LotHome.GetCenterPosition(), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(b, ref pos, ref fwd)) { b.Destroy(); throw new McpException("no room for a sleeping bag"); }
                b.SetPosition(pos);
                b.SetForward(fwd);
                b.AddToWorld();
                b.Placed = true;
                if (i == 0) b.PostPlacedBehavior(me);
            }
            sFctwOthers = FctwCarried();
            r["others"] = sFctwOthers;
            return r;
        }

        static object FctwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFctwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FctwUndo(); sFctwSet = true; FctwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFctwSet; FctwUndo(); return r; }
            if (!sFctwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 94008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFctwBase = (int[])c.Clone(); FctwTrigger(part, r); return r; }
            if (op == "do") return FctwDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFctwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFctwWould[part];
            int would = c[ws] - sFctwBase[ws], fixd = c[ws + 1] - sFctwBase[ws + 1], err = c[ws + 2] - sFctwBase[ws + 2];
            bool bug;
            string detail = FctwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FctwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFctwSwitch[part];
            switch (sw)
            {
                case "campfridge":
                {
                    FctwCamp();
                    SharedFridgeInventory f = Household.ActiveHousehold.SharedFridgeInventory;
                    if (f == null || f.Inventory == null) throw new McpException("no fridge inventory");
                    foreach (IngredientData d in IngredientData.IngredientDataList)
                    {
                        if (d.IsAbstract || sFctwFood.Count > 1) continue;
                        Ingredient i = Ingredient.Create(d);
                        if (i == null) continue;
                        if (!f.Inventory.TryToAdd(i)) throw new McpException("the fridge refused the food");
                        sFctwFood.Add(i);
                    }
                    if (sFctwFood.Count < 2) throw new McpException("no two ingredients");
                    break;
                }
                case "camprepair":
                {
                    FctwCamp();
                    Lot home = Sim.ActiveActor.LotHome;
                    foreach (GameObject o in home.GetObjects<GameObject>())
                        if (sFctwBroke == null && !o.InUse && o.InWorld && o.Repairable != null && !o.Repairable.Broken) sFctwBroke = o;
                    if (sFctwBroke == null) throw new McpException("nothing at home that can break");
                    sFctwBroke.Repairable.BreakObject();
                    sFctwPuddle = PuddleManager.AddPuddle(sFctwBroke.Position);
                    if (!sFctwBroke.Repairable.Broken) throw new McpException("the game did not break " + sFctwBroke.GetType().Name);
                    break;
                }
                case "packcamp":
                {
                    if (GameUtils.IsOnVacation()) throw new McpException("start at home");
                    foreach (SleepingBag b in FctwBags()) b.Destroy();
                    break;
                }
            }
        }

        static void FctwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFctwSwitch[part];
            switch (sw)
            {
                case "campfridge":
                {
                    ((FctwVoidFn)Delegate.CreateDelegate(typeof(FctwVoidFn), typeof(LotManager).GetMethod("CleanUpLotsAndInventories", kFctwAll)))();  // bind-ok: static
                    break;
                }
                case "camprepair":
                {
                    Sim.ActiveActor.LotHome.MagicallyCleanUp(true);
                    break;
                }
                case "packcamp":
                {
                    sFctwWhat = "not placed yet";
                    break;
                }
            }
        }

        static string FctwRead(int part, out bool bug)
        {
            string sw = kFctwSwitch[part];
            if (sw == "campfridge")
            {
                int left = 0;
                foreach (GameObject g in sFctwFood) if (g != null && !g.HasBeenDestroyed && g.InInventory) left++;
                bug = left < sFctwFood.Count;
                return "after the 3:00 cleaning " + left + " of " + sFctwFood.Count + " ingredients are in the fridge of the base camp";
            }
            if (sw == "camprepair")
            {
                bool wet = false;
                foreach (LotLocation l in World.GetPuddles(sFctwLot.LotId, LotLocation.Invalid)) if (l == sFctwPuddle) wet = true;
                bug = sFctwBroke.Repairable.Broken;
                return "after the cleaning the " + sFctwBroke.GetType().Name + " is " + (bug ? "still broken" : "repaired") + ", the puddle " + (wet ? "is there" : "is gone");
            }
            int bags = FctwBags().Count, others = FctwCarried();
            bug = bags == 0;
            if (bags > 1 || others != sFctwOthers) sFctwWhat = "WRONG COUNT";  // doubled, lost, or the lot's own bag came along
            else sFctwWhat = "counts right";
            if (sFctwWhat == "WRONG COUNT") bug = !bug;
            return "one bag of the family and one of the lot stood at the camp; at home the travellers carry " + bags + " bag(s), other things " + sFctwOthers + " before and " + others + " after, " + sFctwWhat;
        }

        static void FctwUndo()
        {
            if (sFctwLot != null) { sFctwKind.SetValue(sFctwLot, sFctwWas); sFctwLot = null; }
            foreach (GameObject g in sFctwFood)
                if (g != null && !g.HasBeenDestroyed)
                {
                    if (g.InInventory) Household.ActiveHousehold.SharedFridgeInventory.Inventory.RemoveByForce(g);
                    g.Destroy();
                }
            sFctwFood.Clear();
            if (sFctwBroke != null)
            {
                if (!sFctwBroke.HasBeenDestroyed && sFctwBroke.Repairable.Broken) sFctwBroke.Repairable.ForceRepaired(null);
                PuddleManager.RemovePuddle(sFctwBroke.LotCurrent.LotId, sFctwPuddle);
                sFctwBroke = null;
            }
            sFctwWhat = null;
            sFctwSet = false; sFctwBase = null;
        }
    }
}

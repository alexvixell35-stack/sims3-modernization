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
    // Forced repros for docs/10700 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // campfridge and camprepair let the home lot count as a base camp until undo; packcamp makes no trip:
    // it calls EA's step right before the packing (our hook sits there) with the state of a return from the future (SIMULATED).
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
        static SleepingBag sFctwOurs, sFctwLots, sFctwHeld;  // put down by the played Sim; without an owner; in a Sim's inventory
        static Tent sFctwTent;
        static Sim sFctwPlacer, sFctwHolder;
        static bool sFctwBug, sFctwOdd;
        static string sFctwWhat;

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

        static SleepingBag FctwNewBag()
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("SleepingBagClassicRoll", ProductVersion.EP4) as GameObject;  // as EA's slumber party does
            if (g is SleepingBag) return (SleepingBag)g;
            if (g != null) g.Destroy();
            throw new McpException("no sleeping bag (Generations not installed?)");
        }

        // tentCheap in the World Adventures package has two entries, one of them for a tent that cannot be packed.
        static Tent FctwNewTent()
        {
            foreach (ulong id in new ulong[] { 0x98972aUL, 0x98992eUL })
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(id, 0x319E4F1Du, 0x08000000u)) as GameObject;
                Tent t = g as Tent;
                if (t != null && !t.Permanent && t.ItemComp != null) return t;
                if (g != null) g.Destroy();
            }
            throw new McpException("no tent that can be packed (World Adventures not installed?)");
        }

        static void FctwPutDown(GameObject g, Lot lot)
        {
            Vector3 pos = lot.GetCenterPosition(), fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(g, ref pos, ref fwd)) throw new McpException("no room for a " + g.GetType().Name);
            g.SetPosition(pos);
            g.SetForward(fwd);
            g.AddToWorld();
        }

        static void FctwPackSetup()
        {
            Sim me = Sim.ActiveActor;
            Household h = Household.ActiveHousehold;
            if (GameUtils.IsOnVacation() || me == null || me.LotHome == null) throw new McpException("start at home");
            if (h.RealEstateManager == null || h.RealEstateManager.FindProperty(me.LotHome) != null) throw new McpException("the home lot counts as a holiday home, bags stay there");
            FieldInfo placer = typeof(SleepingBag).GetField("mSimDescriptionIdOfPlacer", kFctwAll);
            foreach (SleepingBag b in Sims3.Gameplay.Queries.GetObjects<SleepingBag>())
                foreach (Sim s in h.Sims)
                    if (!b.InInventory && b.InWorld && (ulong)placer.GetValue(b) == s.SimDescription.SimDescriptionId) throw new McpException("a bag of the family stands in the world already");
            foreach (Tent t in Sims3.Gameplay.Queries.GetObjects<Tent>())
                if (!t.InInventory && t.InWorld && t.IsTentOwnedByHousehold(h)) throw new McpException("a tent of the family stands in the world already");
            sFctwPlacer = sFctwHolder = me;
            sFctwHeld = FctwNewBag();
            foreach (Sim s in h.Sims) if (s != me && !s.IsNPC && s.Inventory != null && s.Inventory.CanAdd(sFctwHeld)) sFctwHolder = s;
            if (!sFctwHolder.Inventory.TryToAdd(sFctwHeld) || !sFctwHolder.Inventory.Contains(sFctwHeld)) throw new McpException("the inventory refused the bag");
            sFctwOurs = FctwNewBag();
            FctwPutDown(sFctwOurs, me.LotHome);
            sFctwOurs.PostPlacedBehavior(me);  // as EA's Place order ends
            sFctwLots = FctwNewBag();
            FctwPutDown(sFctwLots, me.LotHome);
            sFctwTent = FctwNewTent();
            FctwPutDown(sFctwTent, me.LotHome);
            sFctwTent.Placed = true;
            sFctwTent.PostPlacedBehavior(me);
        }

        static void FctwHolds(Inventory inv, string who, Dictionary<ulong, string> held, ref int doubled)
        {
            if (inv == null) return;
            foreach (GameObject g in inv.FindAll<GameObject>(false))
            {
                ulong id = g.ObjectId.Value;
                if (held.ContainsKey(id)) doubled++;
                held[id] = g.GetType().Name + " " + id.ToString("X") + " " + who;
            }
        }

        // Everything the family's Sims and the family inventory hold, by object id.
        static Dictionary<ulong, string> FctwHeldNow(out int doubled)
        {
            Dictionary<ulong, string> held = new Dictionary<ulong, string>();
            Household h = Household.ActiveHousehold;
            doubled = 0;
            int n = 0;
            foreach (Sim s in h.Sims) FctwHolds(s.Inventory, "Sim " + ++n, held, ref doubled);
            if (h.SharedFamilyInventory != null) FctwHolds(h.SharedFamilyInventory.Inventory, "family", held, ref doubled);
            return held;
        }

        static int FctwCampThings() { return Sims3.Gameplay.Queries.GetObjects<SleepingBag>().Length + Sims3.Gameplay.Queries.GetObjects<Tent>().Length; }

        static FieldInfo FctwFixField(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t != null ? t.GetField(name, kFctwAll) : null;
                if (f != null) return f;
            }
            throw new McpException("ts3fixes has no " + name);
        }

        // Twice the moment at which EA's return home packs, as if the family came back from the future; the second pass must find nothing.
        static void FctwPack(Dictionary<string, object> r)
        {
            FieldInfo returning = FctwFixField("sCtrReturning"), carried = FctwFixField("sCtrCarried");
            int doubled, things = FctwCampThings();
            Dictionary<ulong, string> before = FctwHeldNow(out doubled);
            WorldType was = GameStates.ReturningFromWorld;
            try
            {
                GameStates.ReturningFromWorld = WorldType.Future;
                for (int i = 0; i < 2; i++)
                {
                    carried.SetValue(null, false);
                    returning.SetValue(null, true);
                    Household.ActiveHousehold.RealEstateManager.SavePropertyNamesForTravel();
                }
            }
            finally
            {
                GameStates.ReturningFromWorld = was;
                returning.SetValue(null, false);
                carried.SetValue(null, false);
            }
            Dictionary<ulong, string> after = FctwHeldNow(out doubled);
            int added = 0, gone = 0;
            foreach (ulong id in after.Keys) if (!before.ContainsKey(id)) added++;
            foreach (KeyValuePair<ulong, string> e in before) if (!after.ContainsKey(e.Key) || after[e.Key] != e.Value) gone++;
            r["before"] = new List<string>(before.Values).ToArray();
            r["after"] = new List<string>(after.Values).ToArray();
            bool bag = sFctwPlacer.Inventory.Contains(sFctwOurs), tent = after.ContainsKey(sFctwTent.ObjectId.Value);
            bool lots = !sFctwLots.InInventory && sFctwLots.InWorld, held = sFctwHolder.Inventory.Contains(sFctwHeld);
            bool sound = doubled == 0 && gone == 0 && lots && held && FctwCampThings() == things;
            sFctwBug = added == 0 && !bag && !tent && sFctwOurs.InWorld && sFctwTent.InWorld;
            sFctwOdd = !sound || !(sFctwBug || (added == 2 && bag && tent));
            sFctwWhat = "SIMULATED return from the future, two passes: the family's sleeping bag is " + (bag ? "with the Sim that put it down" : "left behind") + ", its tent " + (tent ? "with the family" : "left behind")
                + ", the lot's bag " + (lots ? "still there" : "GONE") + ", the carried bag " + (held ? "with its Sim" : "GONE") + "; held things " + before.Count + " before and " + after.Count + " after, new " + added + ", gone or moved " + gone
                + ", twice " + doubled + ", bags and tents in the game " + things + " before and " + FctwCampThings() + " after" + (sFctwOdd ? ", WRONG" : ", right");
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
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFctwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFctwWould[part];
            int would = c[ws] - sFctwBase[ws], fixd = c[ws + 1] - sFctwBase[ws + 1], err = c[ws + 2] - sFctwBase[ws + 2];
            bool bug;
            string detail = FctwRead(part, out bug);
            bool? on = ModOn(sw);
            bool odd = part == 2 && (sFctwOdd || (bug ? would != 4 : fixd != 2));  // two things, two passes; a taken thing is not asked again
            string verdict = err > 0 || odd ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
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
                    FctwPackSetup();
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
                    FctwPack(r);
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
            bug = sFctwBug;
            return sFctwWhat;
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
            foreach (GameObject g in new GameObject[] { sFctwOurs, sFctwLots, sFctwHeld, sFctwTent })
            {
                if (g == null || g.HasBeenDestroyed) continue;
                Inventory inv = Inventory.ParentInventory(g);
                if (inv != null) inv.RemoveByForce(g);
                g.Destroy();
            }
            sFctwOurs = sFctwLots = sFctwHeld = null;
            sFctwTent = null;
            sFctwPlacer = sFctwHolder = null;
            sFctwWhat = null;
            sFctwSet = false; sFctwBase = null;
        }
    }
}

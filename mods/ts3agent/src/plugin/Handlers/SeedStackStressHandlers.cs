using System;
using System.Collections.Generic;
using System.IO;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // seedstack_stress (repro seedstackstress, docs/8000): can the ordinary handling of special seeds leave an inventory stack without
    // items, or an item where the inventory cannot find it, and does the fridge still open after that?
    // The active Sim gets 53 special seeds from EA's PlantHelper, with the quality and secrecy of a seed spawner of the world. Then
    // random operations (fixed random seed, logged) run through EA's own inventory, window and planting code. The Sim's other items stay.
    // After every operation each stack of the inventories involved is checked; every 20 operations the fridge is clicked with EA's OnPick
    // and the menus of the Sims at home are compared with those before the seeds.
    //   {op: "start", seed, count: 53, identify: true}   identify false: no seed is identified in the inventory (base game only)
    //   {op: "run", n: 200, ms: 1500}  up to n operations since start / resume, at most ms; done = true when n is reached
    //   {op: "resume"}                 after a save and reload: finds the Sim again, checks everything once and starts a new count
    //   {op: "read"}                   takes the seeds out, builds the Sims' menus again and prints
    //                                  "seedstack stress: ...; verdict: CAUSE|CLEAN|HOLLOW"
    //   {op: "undo"}                   takes the seeds, plants and soils out
    // Kinds of finding: EMPTY (a stack without items), CLICK (no fridge menu), KEY (an item under another stack's number), DEAD (a destroyed
    // or missing item), LOST (the stack's first item does not stack with it, so EA's search by object misses it), PARENT (the item says
    // it is in another inventory), DOUBLE (one item listed twice), THROW (an operation threw). The first of each kind is logged
    // with the last ten operations. CAUSE = EMPTY or CLICK happened. HOLLOW = too few operations or clicks to say anything.
    public static partial class Handlers
    {
        static void RegisterSeedStackStress() { Dispatcher.Register("seedstack_stress", SeedStackStress); }

        static readonly string[] kSssKinds = { "EMPTY", "CLICK", "KEY", "DEAD", "LOST", "PARENT", "DOUBLE", "THROW" };
        const int kSssClickEvery = 20;
        static Sim sSssSim;
        static ulong sSssSimId;
        static Random sSssRnd;
        static int sSssSeed, sSssOps, sSssPart, sSssClicks, sSssAdded, sSssReloads;
        static bool sSssIdentify;
        static Dictionary<string, int> sSssCount;
        static List<string> sSssLast;
        static List<object> sSssFound;
        static List<IGameObject> sSssAway;                 // at the consignment store
        static List<GameObject> sSssPlants;                // plants and soils made here
        static Dictionary<string, Dictionary<string, int>> sSssMenus;  // Sim -> entries before the seeds
        static Dictionary<string, bool> sSssMissing;       // "Sim: entry"

        delegate void SssOp(List<string> d);

        static bool SssIsSeed(IGameObject o) { return o != null && !o.HasBeenDestroyed && PlantHelper.IsSeed(o); }

        static string SssName(IGameObject o)
        {
            if (o == null) return "nothing";
            Ingredient g = o as Ingredient; PlantableNonIngredient n = o as PlantableNonIngredient;
            string s = g != null ? g.IngredientKey : n != null ? n.Key : o.GetType().Name;
            if (o.HasBeenDestroyed) return s + "(destroyed)";
            return s + (PlantHelper.GetPlayerKnowledgeOfPlantableObject(o) == PlayerDisclosure.Concealed ? "?" : "");
        }

        static List<KeyValuePair<string, Inventory>> SssInvs()
        {
            List<KeyValuePair<string, Inventory>> l = new List<KeyValuePair<string, Inventory>>();
            l.Add(new KeyValuePair<string, Inventory>("Sim", sSssSim.Inventory));
            Household h = sSssSim.Household;
            foreach (Sim s in h.AllActors) if (s != sSssSim && s.IsHuman && s.Inventory != null) { l.Add(new KeyValuePair<string, Inventory>("other Sim", s.Inventory)); break; }
            if (h.SharedFamilyInventory != null) l.Add(new KeyValuePair<string, Inventory>("family", h.SharedFamilyInventory.Inventory));
            if (h.SharedFridgeInventory != null) l.Add(new KeyValuePair<string, Inventory>("fridge", h.SharedFridgeInventory.Inventory));
            return l;
        }

        static List<IGameObject> SssSeeds(Inventory inv)
        {
            List<IGameObject> l = new List<IGameObject>();
            foreach (InventoryStack st in inv.InventoryItems.Values)
                if (st != null && st.List != null) foreach (InventoryItem i in st.List) if (i != null && SssIsSeed(i.Object)) l.Add(i.Object);
            return l;
        }

        // the UI's list of stacks that hold seeds, with their position
        static List<IInventoryItemStack> SssStacks(IInventory m)
        {
            List<IInventoryItemStack> l = new List<IInventoryItemStack>();
            foreach (IInventoryItemStack s in m.InventoryItems) if (s.Count > 0 && SssIsSeed(GameObject.GetObject<IGameObject>(s.TopObject))) l.Add(s);
            return l;
        }

        static T SssAny<T>(List<T> l) where T : class { return l.Count == 0 ? null : l[sSssRnd.Next(l.Count)]; }
        static IInventory SssModel(Inventory inv) { return inv.Owner.InventoryComp.InventoryUIModel; }

        // the inventory of one operation: mostly the Sim's
        static Inventory SssWhere(List<string> d)
        {
            List<KeyValuePair<string, Inventory>> l = SssInvs();
            KeyValuePair<string, Inventory> k = l[sSssRnd.Next(100) < 75 ? 0 : sSssRnd.Next(l.Count)];
            d.Add(k.Key);
            return k.Value;
        }

        static Inventory SssNamed(string name) { foreach (KeyValuePair<string, Inventory> k in SssInvs()) if (k.Key == name) return k.Value; return null; }

        static void SssNote(string kind, string what)
        {
            int n;
            sSssCount.TryGetValue(kind, out n);
            sSssCount[kind] = n + 1;
            if (n > 0) return;
            string line = "seedstack stress found: " + kind + " at operation " + sSssOps + " (random seed " + sSssSeed + ", identify " + sSssIdentify + ", reloads " + sSssReloads + "): " + what;
            sSssFound.Add(line);
            SfpLog(line);
            for (int i = 0; i < sSssLast.Count; i++) SfpLog("seedstack stress " + kind + " last operations: " + sSssLast[i]);
        }

        // every stack of every inventory; a state that stays is counted each time, only the first of a kind is logged
        static void SssCheck()
        {
            foreach (KeyValuePair<string, Inventory> k in SssInvs())
            {
                Dictionary<IGameObject, bool> seen = new Dictionary<IGameObject, bool>();
                foreach (KeyValuePair<uint, InventoryStack> kv in k.Value.InventoryItems)
                {
                    string at = k.Key + " stack " + kv.Key;
                    InventoryStack st = kv.Value;
                    int n = 0;
                    if (st != null && st.List != null) foreach (InventoryItem x in st.List) n++;
                    if (n == 0 || n != st.List.Count) { SssNote("EMPTY", at + ": " + (st == null ? "no stack" : st.List == null ? "no list" : "count " + st.List.Count + ", items " + n)); continue; }
                    IGameObject top = st.List[0] == null ? null : st.List[0].Object;
                    foreach (InventoryItem i in st.List)
                    {
                        IGameObject o = i == null ? null : i.Object;
                        if (o == null || o.HasBeenDestroyed) { SssNote("DEAD", at + ": " + SssName(o) + ", first item " + SssName(top) + ", " + n + " items"); continue; }
                        if (!SssIsSeed(o)) continue;  // the Sim's own things are not the subject
                        if (seen.ContainsKey(o)) SssNote("DOUBLE", at + ": " + SssName(o)); else seen[o] = true;
                        if (i.StackNumber != kv.Key) SssNote("KEY", at + ": " + SssName(o) + " says stack " + i.StackNumber);
                        if (o != top && (top == null || top.HasBeenDestroyed || !top.StacksWith(o))) SssNote("LOST", at + ": " + SssName(o) + " under " + SssName(top));
                        if (o.ItemComp != null && o.ItemComp.InventoryParent != k.Value) SssNote("PARENT", at + ": " + SssName(o) + (o.ItemComp.InventoryParent == null ? " has no inventory" : " says another inventory"));
                    }
                }
            }
        }

        static Dictionary<string, int> SssMenu(GameObject o)
        {
            Dictionary<string, int> r = new Dictionary<string, int>();
            foreach (InteractionObjectPair p in o.GetAllInteractionsForActor(sSfpSim))
            {
                string n = p.InteractionDefinition == null ? "no definition" : p.InteractionDefinition.GetType().FullName;
                int c;
                r.TryGetValue(n, out c);
                r[n] = c + 1;
            }
            return r;
        }

        static List<Sim> SssSims() { List<Sim> l = new List<Sim>(); foreach (Sim s in sSssSim.LotHome.GetObjects<Sim>()) if (l.Count < 6) l.Add(s); if (!l.Contains(sSssSim)) l.Add(sSssSim); return l; }

        // entries of a Sim's menu that were there before the seeds; "" when none is missing
        static string SssLess(Dictionary<string, int> was, Dictionary<string, int> now)
        {
            string s = "";
            foreach (KeyValuePair<string, int> k in was)
            {
                int c;
                now.TryGetValue(k.Key, out c);
                if (c < k.Value) s += (s.Length > 0 ? ", " : "") + k.Key + (k.Value - c > 1 ? " x" + (k.Value - c) : "");
            }
            return s;
        }

        static void SssLook()
        {
            GameObject fridge = SfpFind(0);
            Exception e;
            int c = SfpClick(fridge, out e);
            sSssClicks++;
            if (c <= 0) SssNote("CLICK", "no fridge menu" + (e == null ? "" : ", " + SfpStack(e)));
            foreach (Sim s in SssSims())
            {
                Dictionary<string, int> was;
                if (!sSssMenus.TryGetValue(s.FullName, out was)) continue;
                string less;
                try { less = SssLess(was, SssMenu(s)); }
                catch (ResetException) { throw; }
                catch (Exception x) { less = "menu threw " + SfpStack(x); }
                if (less.Length == 0 || sSssMissing.ContainsKey(s.FullName + ": " + less)) continue;
                sSssMissing[s.FullName + ": " + less] = true;
                SfpLog("seedstack stress: at operation " + sSssOps + " the menu of " + s.FullName + " has no longer: " + less);
            }
        }

        // ---- the operations. Every branch calls what EA's own code calls, in its order; d gets the detail for the log ----
        static void SssOne()
        {
            List<string> d = new List<string>();
            int op = sSssRnd.Next(25);
            Inventory sim = sSssSim.Inventory;
            try
            {
                if (op == 0 || SssSeeds(sim).Count < 8) { d.Add("new seeds"); SssNew(op == 0 ? 1 : 12); }
                else SssDo(op, sim, d);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { d.Add("THREW " + e.GetType().Name); SssDone(op, d); SssNote("THROW", string.Join(" ", d.ToArray()) + ": " + SfpStack(e)); return; }
            SssDone(op, d);
        }

        static void SssDone(int op, List<string> d)
        {
            sSssOps++; sSssPart++;
            sSssLast.Add(sSssOps + " #" + op + " " + string.Join(" ", d.ToArray()));
            if (sSssLast.Count > 10) sSssLast.RemoveAt(0);
        }

        static void SssNew(int n)
        {
            sSfpSim = sSssSim;
            List<IGameObject> m = new List<IGameObject>();
            SfpSpecial(m, n, 0);
            sSssAdded += m.Count;
        }

        static void SssBack(IGameObject o) { if (!sSssSim.Inventory.TryToAdd(o)) o.Destroy(); }

        static void SssDo(int op, Inventory sim, List<string> d)
        {
            Inventory inv = op >= 13 && op <= 20 ? sim : SssWhere(d), to;
            IGameObject o = SssAny(SssSeeds(inv));
            if (o == null) { inv = sim; o = SssAny(SssSeeds(sim)); }
            d.Add(SssName(o));
            uint key = inv.GetStackNumber(o);
            switch (op)
            {
                case 1: case 2:
                    // Garden Station, DoIdentifySeeds: the field is set, the stack is left as it is. One seed, or all of them
                    d.Add(op == 1 ? "identified" : "all identified");
                    if (!sSssIdentify) { d.Add("skipped"); break; }
                    if (op == 1) o.Plantable.PlayerKnowledgeOfPlantableType = PlayerDisclosure.Exposed;
                    else foreach (IGameObject x in SssSeeds(inv)) x.Plantable.PlayerKnowledgeOfPlantableType = PlayerDisclosure.Exposed;
                    break;
                case 3:
                    // PlantObject.ReservePlantable, then DoPlant.UnreservePlantablePlantingSucceeded and Plant.CreatePlantFromSeed
                    d.Add("planted");
                    if (!sim.Contains(o)) break;
                    o.AddToUseList(sSssSim); sim.SetInUse(o);
                    o.RemoveFromUseList(sSssSim); sim.SetNotInUse(o); sim.TryToRemove(o);
                    SssPlant(o);
                    break;
                case 4:
                    d.Add("planting cancelled");
                    if (!sim.Contains(o)) break;
                    o.AddToUseList(sSssSim); sim.SetInUse(o);
                    PlantObject.UnreservePlantablePlantingFailed(o, sSssSim, PlantInteractionType.FromInventory);
                    break;
                case 5:
                    d.Add("planted while the inventory window holds the stack");
                    if (!sim.Contains(o)) break;
                    sim.SetStackInUse(key, true);
                    sim.SetInUse(o); sim.SetNotInUse(o); sim.TryToRemove(o);
                    SssPlant(o);
                    sim.SetStackInUse(key, false);
                    break;
                case 6:
                    d.Add("a plant removed");
                    if (sSssPlants.Count > 0) { GameObject p = sSssPlants[0]; sSssPlants.RemoveAt(0); if (!p.HasBeenDestroyed) p.Destroy(); }
                    break;
                case 7:
                    d.Add("sold in the inventory window");
                    if (SssModel(inv).TryRemoveObjectFromInventory(o.ObjectId)) o.Destroy(); else d.Add("refused");
                    break;
                case 8:
                    d.Add("consigned");
                    new ConsignableUIItem((GameObject)o, "x", o.Value, 3, delegate (Sim s, IGameObject x) { sSssAway.Add(x); x.DisableInteractions(); }).SellItem(sSssSim);
                    break;
                case 9:
                    d.Add("back from the store");
                    if (sSssAway.Count > 0) { IGameObject x = sSssAway[0]; sSssAway.RemoveAt(0); x.EnableInteractions(); if (!(SssNamed("family") ?? sim).TryToAdd(x)) SssBack(x); }
                    break;
                case 10: case 11:
                {
                    bool on = op == 11;
                    d.Add(on ? "dragged onto a stack" : "dragged to a new place");
                    IInventory m = SssModel(inv);
                    if (!m.TryRemoveObjectFromInventory(o.ObjectId)) { d.Add("refused"); break; }
                    if (!m.TryInsertObjectAt(o.ObjectId, sSssRnd.Next(m.InventoryItems.Count + 1), on)) { d.Add("not there"); SssBack(o); }
                    break;
                }
                case 12:
                    d.Add("destroyed in place");
                    o.Destroy();
                    break;
                case 13: case 14: case 15:
                {
                    // InventoryPanel.ShiftDragHelper / DoPartialDrop: a whole stack, a part of it, a stack with one seed reserved
                    IInventory m = SssModel(sim);
                    IInventoryItemStack st = SssAny(SssStacks(m));
                    KeyValuePair<string, Inventory> dest = SssInvs()[sSssRnd.Next(SssInvs().Count)];
                    if (op == 15) dest = new KeyValuePair<string, Inventory>("family", SssNamed("family") ?? sim);
                    if (st == null) break;
                    IInventory md = SssModel(dest.Value);
                    List<ObjectGuid> l = st.StackObjects, moved = new List<ObjectGuid>();
                    int part = op == 14 ? 1 + sSssRnd.Next(l.Count) : l.Count;
                    d.Add((op == 14 ? part + " of " : "") + "a stack of " + l.Count + " dragged to " + dest.Key + (op == 15 ? ", one reserved" : ""));
                    if (op == 15) sim.SetInUse(GameObject.GetObject<IGameObject>(l[sSssRnd.Next(l.Count)]));
                    if (op == 14) { for (int i = 0; i < part; i++) { if (!m.TryRemoveObjectFromInventory(l[i])) { d.Add("refused at " + i); break; } moved.Add(l[i]); } }
                    else { if (!m.TryRemoveStackFromInventory(st)) d.Add("refused"); moved = l; }  // as in EA the insert is tried after a refusal too
                    if (moved.Count > 0 && !md.TryInsertNewStackAt(new List<ObjectGuid>(moved), sSssRnd.Next(md.InventoryItems.Count + 1), sSssRnd.Next(2) == 0))
                    {
                        d.Add("no insert");
                        foreach (ObjectGuid g in moved) { IGameObject x = GameObject.GetObject<IGameObject>(g); if (x != null && !x.InInventory) SssBack(x); }
                    }
                    if (op == 15) foreach (IGameObject x in SssSeeds(sim)) if (sim.GetInUse(x)) sim.SetNotInUse(x);
                    break;
                }
                case 16: case 17: case 18:
                {
                    string name = op == 16 ? "other Sim" : op == 17 ? "family" : "fridge";
                    d.Add("moved to " + name);
                    to = SssNamed(name);
                    if (to != null && !to.TryToMove(o)) d.Add("refused");
                    break;
                }
                case 19:
                {
                    d.Add("taken back");
                    foreach (KeyValuePair<string, Inventory> k in SssInvs())
                    {
                        if (k.Key == "Sim") continue;
                        IGameObject x = SssAny(SssSeeds(k.Value));
                        if (x != null) { d.Add(k.Key + " " + SssName(x)); if (!sim.TryToMove(x)) d.Add("refused"); }
                    }
                    break;
                }
                case 20:
                {
                    // a gift or a theft: EA destroys the item in an NPC's inventory at once (testPurge)
                    d.Add("goes to an NPC");
                    Sim npc = WmgPick();
                    if (!npc.Inventory.TryToMove(o)) d.Add("refused");
                    foreach (InventoryStack st in npc.Inventory.InventoryItems.Values) if (st == null || st.List == null || st.List.Count == 0) SssNote("EMPTY", "in the inventory of an NPC");
                    break;
                }
                case 21:
                    d.Add("destroyed while reserved");
                    inv.SetInUse(o);
                    o.Destroy();
                    break;
                case 22:
                    // as opportunities, the workbench and the Science Lab use items up
                    d.Add("used up by type");
                    foreach (IGameObject x in inv.RemoveUpToNumberOfType(sSssRnd.Next(2) == 0 ? typeof(Ingredient) : typeof(PlantableNonIngredient), 1 + sSssRnd.Next(3), delegate (IGameObject y, object z) { return SssIsSeed(y); }, null, null, true)) { d.Add(SssName(x)); x.Destroy(); }
                    break;
                case 23:
                    // Passport and BoardingSchool: the inventory is stored in a list and given back
                    d.Add("inventory stored and given back");
                    sim.RestoreInventoryFromList(sim.DestroyInventoryAndStoreInList());
                    break;
                default:
                    d.Add("exported and imported");
                    SssTrip(sim, d);
                    break;
            }
        }

        // Plant.CreatePlantFromSeed on a soil at the Sim's home; the plant keeps the seed object and destroys it with itself
        static void SssPlant(IGameObject seed)
        {
            Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
            if (soil == null) { seed.Destroy(); return; }
            soil.SetPlantDef(PlantHelper.GetPlantDefinition(seed));
            soil.SetPosition(sSssSim.LotHome.Position);
            soil.AddToWorld();
            soil.SetPlanted();
            Plant p = Plant.CreatePlantFromSeed(seed, soil, sSssSim);
            if (p != null) sSssPlants.Add(p); else seed.Destroy();
            sSssPlants.Add(soil);
            while (sSssPlants.Count > 40) { GameObject x = sSssPlants[0]; sSssPlants.RemoveAt(0); if (!x.HasBeenDestroyed) x.Destroy(); }
        }

        // a trip: Inventory.ExportContent, new objects, Inventory.ImportContent. The Sim's other things are set aside, they are not the subject
        static void SssTrip(Inventory sim, List<string> d)
        {
            List<IGameObject> own = new List<IGameObject>();
            foreach (IGameObject o in sim.FindAllOfType(typeof(GameObject))) if (!SssIsSeed(o) && sim.TryToRemove(o)) own.Add(o);
            try
            {
                List<IGameObject> seeds = SssSeeds(sim);
                ResKeyTable keys = new ResKeyTable();
                ObjectIdTable ids = new ObjectIdTable();
                MemoryStream ms = new MemoryStream();
                PropertyStreamWriter w = new PropertyStreamWriter();
                w.Open(new BinaryWriter(ms));
                sim.ExportContent(keys, ids, w);
                w.Close();
                int made = 0;
                foreach (IGameObject o in seeds)
                {
                    IGameObject copy = ((GameObject)o).Copy(true);
                    if (copy == null || copy is FailureObject || copy == o) continue;
                    ids.RemapId(o.ObjectId, copy.ObjectId);
                    made++;
                }
                ms.Position = 0;
                PropertyStreamReader r = new PropertyStreamReader();
                r.Open(new BinaryReader(ms));
                bool ok = sim.ImportContent(keys, ids, r);
                r.Close();
                d.Add(seeds.Count + " seeds, " + made + " copies, import " + ok + ", now " + SssSeeds(sim).Count);
            }
            finally { foreach (IGameObject o in own) if (!sim.TryToAdd(o)) o.Destroy(); }
        }

        static void SssClean()
        {
            if (sSssSim == null || sSssSim.HasBeenDestroyed || sSssSim.Inventory == null) return;
            foreach (KeyValuePair<string, Inventory> k in SssInvs())
                foreach (uint key in new List<uint>(k.Value.InventoryItems.Keys))
                {
                    InventoryStack st = k.Value.InventoryItems[key];
                    if (st == null || st.List == null) { k.Value.InventoryItems.Remove(key); continue; }
                    // by hand: EA's removal does not find every item that this run leaves behind
                    foreach (InventoryItem i in new List<InventoryItem>(st.List))
                    {
                        if (i != null && i.Object != null && !i.Object.HasBeenDestroyed && !SssIsSeed(i.Object)) continue;
                        st.List.Remove(i);
                        if (i != null && i.Object != null && !i.Object.HasBeenDestroyed) i.Object.Destroy();
                    }
                    if (st.List.Count > 0) continue;
                    k.Value.InventoryItems.Remove(key);
                    if (k.Value.EventCallback != null) k.Value.EventCallback(key, InventoryEvent.kStackDeleted, null);
                }
            foreach (IGameObject o in sSssAway) if (!o.HasBeenDestroyed) o.Destroy();
            foreach (GameObject o in sSssPlants) if (!o.HasBeenDestroyed) o.Destroy();
            sSssAway.Clear(); sSssPlants.Clear();
        }

        static object SeedStackStress(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sSssSim != null; if (sSssSim != null) SssClean(); sSssSim = null; return r; }
            if (op == "start")
            {
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.Inventory == null || sim.LotHome == null) throw new McpException("seedstack_stress: no active Sim with a home");
                if (sSssSim != null) SssClean();
                sSssSim = sSfpSim = sim;
                if (SfpFind(0) == null) { sSssSim = null; throw new McpException("seedstack_stress: no fridge in the world"); }
                sSssSimId = sim.SimDescription.SimDescriptionId;
                sSssSeed = (int)a.Long("seed", 1222);
                sSssRnd = new Random(sSssSeed);
                sSssIdentify = a.Bool("identify", true);
                sSssOps = sSssPart = sSssClicks = sSssAdded = sSssReloads = 0;
                sSssCount = new Dictionary<string, int>(); sSssLast = new List<string>(); sSssFound = new List<object>();
                sSssAway = new List<IGameObject>(); sSssPlants = new List<GameObject>();
                sSssMenus = new Dictionary<string, Dictionary<string, int>>(); sSssMissing = new Dictionary<string, bool>();
                Exception e;
                r["fridge menu lines before the seeds"] = SfpClick(SfpFind(0), out e);
                foreach (Sim s in SssSims())
                {
                    // built twice: what only the first menu of a Sim has is no loss
                    Dictionary<string, int> first = SssMenu(s), second = SssMenu(s);
                    sSssMenus[s.FullName] = second;
                    string less = SssLess(first, second);
                    if (less.Length > 0) SfpLog("seedstack stress: before any seed the second menu of " + s.FullName + " has no longer: " + less);
                }
                SssNew((int)a.Long("count", 53));
                SssCheck();
                r["seeds"] = SssSeeds(sim.Inventory).Count; r["random seed"] = sSssSeed;
                return r;
            }
            if (sSssCount == null) throw new McpException("seedstack_stress: run op start first");
            if (op == "resume")
            {
                sSssSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.SimDescription != null && s.SimDescription.SimDescriptionId == sSssSimId) sSssSim = s;
                if (sSssSim == null || sSssSim.Inventory == null) throw new McpException("seedstack_stress: the Sim is not in this world");
                sSfpSim = sSssSim;
                sSssReloads++; sSssPart = 0;
                sSssLast.Add("save and reload");
                sSssAway.Clear(); sSssPlants.Clear();  // objects of the world before the reload
                SssCheck();
                SssLook();
                r["seeds"] = SssSeeds(sSssSim.Inventory).Count; r["found"] = sSssFound.Count;
                return r;
            }
            if (op == "run")
            {
                int t0 = System.Environment.TickCount, ms = (int)a.Long("ms", 1500), n = (int)a.Long("n", 200);
                while (sSssPart < n && System.Environment.TickCount - t0 < ms)
                {
                    SssOne();
                    SssCheck();
                    if (sSssOps % kSssClickEvery == 0) SssLook();
                }
                r["done"] = sSssPart >= n; r["operations"] = sSssOps; r["found"] = sSssFound.Count; r["seeds"] = SssSeeds(sSssSim.Inventory).Count;
                return r;
            }
            if (op != "read") throw new McpException("seedstack_stress: op start|run|resume|read|undo");
            string kinds = "";
            foreach (string k in kSssKinds) { int n; sSssCount.TryGetValue(k, out n); kinds += (kinds.Length > 0 ? ", " : "") + k + " " + n; }
            // were the missing entries lost to the seeds? the same menus without them
            SssClean();
            int gone = 0;
            foreach (Sim s in SssSims())
            {
                Dictionary<string, int> was;
                if (!sSssMenus.TryGetValue(s.FullName, out was)) continue;
                string less = SssLess(was, SssMenu(s));
                if (less.Length > 0) { gone++; SfpLog("seedstack stress: without the seeds the menu of " + s.FullName + " still has not: " + less); }
            }
            int empty, click;
            sSssCount.TryGetValue("EMPTY", out empty); sSssCount.TryGetValue("CLICK", out click);
            string line = "seedstack stress: random seed " + sSssSeed + ", identify " + sSssIdentify + ", " + sSssOps + " operations, " + sSssAdded + " seeds, " + sSssClicks + " fridge clicks, reloads " + sSssReloads
                + "; " + kinds + "; Sim menus with fewer entries " + sSssMissing.Count + ", still without the seeds " + gone + "; verdict: " + (empty + click > 0 ? "CAUSE" : sSssOps < 100 || sSssClicks < 5 ? "HOLLOW" : "CLEAN");
            SfpLog(line);
            r["line"] = line; r["findings"] = sSssFound; r["missing"] = new List<string>(sSssMissing.Keys).ConvertAll<object>(delegate (string s) { return s; });
            return r;
        }
    }
}

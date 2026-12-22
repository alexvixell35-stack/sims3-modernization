using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // onelist_saveload {op}: the load repair of onelist (docs/8000) with a real save and reload.
    //   wreck:  the active Sim gets, by hand, a seed that is listed twice in his inventory, a seed that is listed in his inventory and in the
    //           fridge, a stack with a dead entry above a living seed, and a seed whose entry names a stack that does not exist; an apple before, a
    //           stack of three seeds behind them. Nothing is undone. The living items of all inventories are remembered (this session only).
    //   cansave: true when EA would write a save without asking first. In r22-m9 the Grim Reaper was with the household: EA asked, the autopilot
    //           answered Cancel, no file was written, and the load of the missing file looked like a broken save.
    //   census: every inventory of the household (each Sim, the family inventory, the fridge): items by id and kind, and in all the living items, those
    //           listed twice or more, dead entries, entries under a wrong stack number, and the remembered items that are listed nowhere any more.
    //           Sims are not named. Verdict: BROKEN = something is listed twice; FIXED = nothing twice, dead or missing and all made items there;
    //           LOST = a remembered item is gone, whatever the rest says.
    public static partial class Handlers
    {
        static void RegisterInvSaveLoad() { Dispatcher.Register("onelist_saveload", IslSaveLoad); }

        static Dictionary<ulong, string> sIslBefore;            // the living items after the wreck: id, kind
        static readonly Dictionary<ulong, string> sIslMade = new Dictionary<ulong, string>();   // the ones made by hand: id, what is wrong with them

        static string IslKind(IGameObject o)
        {
            Ingredient g = o as Ingredient;
            return o.GetType().Name + (g != null && g.Data != null ? " " + g.Data.Name : "");
        }

        static IGameObject IslItem(string kind, bool seed, Quality q, string why)
        {
            IGameObject o = Ingredient.Create(IngredientData.NameToDataMap[kind], q, seed, seed ? PlayerDisclosure.Concealed : PlayerDisclosure.Exposed);
            if (o == null) throw new McpException("onelist_saveload: EA made no " + kind);
            if (why != null) sIslMade[o.ObjectId.Value] = why;
            return o;
        }

        static void IslWreck(Sim s)
        {
            if (s.Household == null || s.Household.SharedFridgeInventory == null || s.Inventory == null) throw new McpException("onelist_saveload: the active Sim has no fridge inventory");
            sIslMade.Clear();
            Inventory sim = s.Inventory, fridge = s.Household.SharedFridgeInventory.Inventory;
            sim.CreateNewStack(IslItem("Apple", false, Quality.Neutral, "ordinary"));
            // 1. twice in one inventory
            IGameObject twice = IslItem("Lifefruit", true, Quality.Neutral, "twice");
            sim.CreateNewStack(twice);
            WohEntry(sim, twice, 0xFFFFFFE1u);
            // 2. as a refused drag leaves it: in both inventories, the item names the fridge
            IGameObject both = IslItem("Flame Fruit", true, Quality.Neutral, "both");
            sim.CreateNewStack(both);
            WohEntry(fridge, both, 0xFFFFFFE2u);
            both.ItemComp.InventoryParent = fridge;
            // 3. a dead entry above a living seed. The item forgets its inventory first, or EA's Destroy takes the entry out with it
            IGameObject dead = IslItem("Steak", true, Quality.Perfect, null), under = IslItem("Steak", true, Quality.Neutral, "under a dead entry");
            uint key = sim.CreateNewStack(dead);
            if (!sim.TryToAddToStack(under, key)) throw new McpException("onelist_saveload: two seeds of one kind did not stack");
            dead.ItemComp.InventoryParent = null;
            dead.Destroy();
            // 4. an entry that names a stack that does not exist
            IGameObject wrong = IslItem("Lifefruit", true, Quality.Neutral, "wrong number");
            InventoryStack st = new InventoryStack();
            st.AddItem(new InventoryItem(wrong, 0xFFFFFFE4u));
            wrong.ItemComp.InventoryParent = sim;
            sim.InventoryItems[0xFFFFFFE3u] = st;
            // ordinary items behind them
            key = sim.CreateNewStack(IslItem("Flame Fruit", true, Quality.Neutral, "ordinary"));
            for (int i = 0; i < 2; i++) if (!sim.TryToAddToStack(IslItem("Flame Fruit", true, Quality.Neutral, "ordinary"), key)) throw new McpException("onelist_saveload: the ordinary seeds did not stack");
        }

        static object IslCanSave()
        {
            string why = null;
            Sims3.UI.IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
            bool asks = Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref why);
            Dictionary<string, object> r = Util.Obj();
            r["cansave"] = !asks && om.CanSaveGame() && !om.SaveGameInProgress && Sims3.UI.UIManager.GetModalWindow() == null;
            r["emergency"] = why;
            return r;
        }

        static object IslSaveLoad(Args a)
        {
            RequireLive();
            string op = a.Str("op", "census");
            if (op == "cansave") return IslCanSave();
            if (op != "wreck" && op != "census") throw new McpException("onelist_saveload: op cansave|wreck|census");
            Sim me = Sim.ActiveActor;
            if (me == null || me.Household == null) throw new McpException("onelist_saveload: no active Sim");
            if (op == "wreck") { sIslBefore = null; IslWreck(me); }
            Household hh = me.Household;
            List<KeyValuePair<string, Inventory>> all = new List<KeyValuePair<string, Inventory>>();
            foreach (Sim s in hh.AllActors) if (s != null && s.Inventory != null) all.Add(new KeyValuePair<string, Inventory>(s == me ? "active Sim" : s.IsPet ? "pet" : "Sim", s.Inventory));
            if (hh.SharedFamilyInventory != null) all.Add(new KeyValuePair<string, Inventory>("family inventory", hh.SharedFamilyInventory.Inventory));
            if (hh.SharedFridgeInventory != null) all.Add(new KeyValuePair<string, Inventory>("fridge", hh.SharedFridgeInventory.Inventory));
            Dictionary<ulong, int> times = new Dictionary<ulong, int>();
            Dictionary<ulong, string> kinds = new Dictionary<ulong, string>();
            List<object> lists = new List<object>();
            int entries = 0, dead = 0, wrong = 0;
            foreach (KeyValuePair<string, Inventory> p in all)
            {
                List<object> items = new List<object>();
                foreach (KeyValuePair<uint, InventoryStack> kv in p.Value.InventoryItems)
                {
                    if (kv.Value == null || kv.Value.List == null) continue;
                    foreach (InventoryItem i in kv.Value.List)
                    {
                        entries++;
                        IGameObject o = i == null ? null : i.Object;
                        bool key = i != null && i.StackNumber != kv.Key;
                        if (key) wrong++;
                        if (o == null || o.HasBeenDestroyed || !Sims3.SimIFace.Objects.IsValid(o.ObjectId)) { dead++; items.Add("stack " + kv.Key + ": dead"); continue; }
                        ulong id = o.ObjectId.Value;
                        int n;
                        times.TryGetValue(id, out n);
                        times[id] = n + 1;
                        kinds[id] = IslKind(o);
                        items.Add("stack " + kv.Key + ": " + id + " " + kinds[id] + (key ? " (names stack " + i.StackNumber + ")" : ""));
                    }
                }
                Dictionary<string, object> l = Util.Obj();
                l["inventory"] = p.Key; l["items"] = items;
                lists.Add(l);
            }
            if (op == "wreck") sIslBefore = new Dictionary<ulong, string>(kinds);
            int twice = 0, missing = 0, extra = 0;
            string which = "";
            foreach (KeyValuePair<ulong, int> t in times)
            {
                if (t.Value > 1) { twice++; which += " " + kinds[t.Key] + " x" + t.Value; }
                if (sIslBefore != null && !sIslBefore.ContainsKey(t.Key)) extra++;
            }
            if (sIslBefore != null) foreach (KeyValuePair<ulong, string> b in sIslBefore) if (!times.ContainsKey(b.Key)) { missing++; which += " missing " + b.Value; }
            string made = "";
            bool good = sIslMade.Count > 0;
            foreach (KeyValuePair<ulong, string> m in sIslMade)
            {
                int n;
                times.TryGetValue(m.Key, out n);
                if (n != 1) good = false;
                made += (made.Length > 0 ? ", " : "") + m.Value + " " + n;
            }
            string verdict = sIslBefore == null ? "NOTYET" : missing > 0 ? "LOST" : twice > 0 ? "BROKEN" : dead == 0 && good ? "FIXED" : "OTHER";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "onelist_saveload " + op + " (switch " + (ModOn("onelist") == true ? "on" : "off") + "): inventories " + all.Count + ", entries " + entries + ", living items " + times.Count + ", listed twice " + twice + ", dead entries " + dead
                + ", wrong stack number " + wrong + ", missing " + missing + ", new " + extra + (which.Length > 0 ? ":" + which : "") + "; entries of the items made by hand: " + (made.Length > 0 ? made : "none") + "; verdict: " + verdict;
            r["listed_twice"] = twice; r["dead"] = dead; r["missing"] = missing; r["living"] = times.Count;
            r["inventories"] = lists;
            return r;
        }
    }
}

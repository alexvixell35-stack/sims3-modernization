using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // seedfridge_probe (repro seedfridgeprobe, docs/8000): which item in a Sim's inventory stops the menu of a fridge?
    // For every seed and plantable kind of the installed packs it puts the item into the active Sim's inventory (emptied for the
    // run with EA's own DestroyInventoryAndStoreInList, put back by undo), builds the menu of the fridge, stove, grill, microwave,
    // food processor, counter, planter and science station as a click does (GetAllInteractionsForActor, then each entry's Test),
    // compares the number of entries with the empty inventory, then removes the item.
    //   {op: "start"}        empties the inventory, takes the baseline, lists the variants
    //   {op: "run", ms: N}   works through variants for at most N ms (default 1500); done = true when none is left
    //   {op: "read"}         "seedfridge probe: ... verdict: ANSWERED|HOLLOW"; findings: kind, object, exception and stack
    //   {op: "undo"}         gives the Sim its inventory back
    // Controls: an empty stack, a stack without a list and an entry without an object are made by hand. The empty stack must
    // throw (menuguard off), else the probe cannot see the bug and the verdict is HOLLOW.
    public static partial class Handlers
    {
        static void RegisterSeedFridgeProbe() { Dispatcher.Register("seedfridge_probe", SeedFridgeProbe); }

        delegate void SfpMake(List<IGameObject> made);
        class SfpVariant { public string Name; public bool AllTargets; public SfpMake Make; }
        const uint kSfpKey = 0xFFFFFFF0u;
        static readonly BindingFlags kSfpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] kSfpNames = { "fridge", "stove", "grill", "microwave", "food processor", "counter", "planter", "science station" };
        static GameObject[] sSfpTargets;
        static int[] sSfpEntries, sSfpPass;
        static List<SfpVariant> sSfpVariants;
        static List<InventoryItem> sSfpKept;
        static Sim sSfpSim;
        static int sSfpNext, sSfpThrows, sSfpDiffs, sSfpFailedMakes;
        static bool sSfpControl;
        static List<object> sSfpFound;

        static GameObject SfpFind(int i)
        {
            Lot home = sSfpSim.LotHome;
            GameObject any = null;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                bool hit;
                switch (i)
                {
                    case 0: hit = o is Fridge; break;
                    case 1: hit = o is Stove; break;
                    case 2: hit = o is Grill; break;
                    case 3: hit = o is Microwave; break;
                    case 4: hit = o is FoodProcessor; break;
                    case 5: hit = o is Counter; break;
                    case 6: hit = o.GetType().Name.IndexOf("Planter") >= 0; break;
                    default: hit = o is ScienceResearchStation; break;
                }
                if (!hit || o.HasBeenDestroyed || !o.InWorld || o.LotCurrent == null) continue;
                if (o.LotCurrent == home) return o;
                any = any ?? o;
            }
            return any;
        }

        // one menu as a click builds it; an exception is the answer of the first thing that threw
        static Exception SfpMenu(GameObject o, out int entries, out int pass)
        {
            entries = pass = 0;
            Exception first = null;
            List<InteractionObjectPair> list;
            try { list = o.GetAllInteractionsForActor(sSfpSim); }
            catch (ResetException) { throw; }
            catch (Exception e) { return e; }
            foreach (InteractionObjectPair p in list)
            {
                entries++;
                InteractionInstanceParameters ip = new InteractionInstanceParameters(p, sSfpSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None,
                    InteractionFlags.UserDirected, new GameObjectHit(GameObjectHitType.Object), null, false);
                GreyedOutTooltipCallback tip = null;
                try { if (IUtil.IsPass(p.InteractionDefinition.Test(ref ip, ref tip))) { pass++; p.InteractionDefinition.GetInteractionName(ref ip); } }
                catch (ResetException) { throw; }
                catch (Exception e) { first = first ?? e; }
            }
            return first;
        }

        static string SfpStack(Exception e)
        {
            string s = e.GetType().Name + ": " + e.Message;
            string[] st = (e.StackTrace ?? "").Split('\n');
            for (int i = 0; i < st.Length && i < 5; i++) s += " | " + st[i].Trim();
            return s;
        }

        static void SfpAdd(string name, bool all, SfpMake make) { SfpVariant v = new SfpVariant(); v.Name = name; v.AllTargets = all; v.Make = make; sSfpVariants.Add(v); }

        static void SfpPut(List<IGameObject> made, IGameObject o)
        {
            if (o == null || o is FailureObject) throw new InvalidOperationException("not made");
            made.Add(o);
            if (!sSfpSim.Inventory.TryToAdd(o)) throw new InvalidOperationException("the inventory refused it");
        }

        static void SfpHand(InventoryStack st) { sSfpSim.Inventory.InventoryItems[kSfpKey] = st; }

        static void SfpKind(string kind, bool seedable, Converter<object[], IGameObject> make)
        {
            foreach (bool seed in new bool[] { true, false })
            {
                if (seed && !seedable) continue;
                foreach (PlayerDisclosure d in new PlayerDisclosure[] { PlayerDisclosure.Exposed, PlayerDisclosure.Concealed })
                {
                    bool s = seed; PlayerDisclosure k = d;
                    string n = kind + (s ? " seed" : " produce") + (k == PlayerDisclosure.Concealed ? " unknown" : "");
                    SfpAdd(n + " x1", s, delegate (List<IGameObject> m) { SfpPut(m, make(new object[] { Quality.Neutral, s, k })); });
                    SfpAdd(n + " x5 less 2", false, delegate (List<IGameObject> m)
                    {
                        for (int i = 0; i < 5; i++) SfpPut(m, make(new object[] { Quality.Neutral, s, k }));
                        for (int i = 0; i < 2; i++) { IGameObject o = m[0]; m.RemoveAt(0); sSfpSim.Inventory.RemoveByForce(o); o.Destroy(); }
                    });
                }
                if (!seed) continue;
                foreach (Quality q in new Quality[] { Quality.Any, Quality.Horrifying, Quality.Perfect })
                {
                    Quality w = q;
                    SfpAdd(kind + " seed quality " + q, false, delegate (List<IGameObject> m) { SfpPut(m, make(new object[] { w, true, PlayerDisclosure.Exposed })); });
                }
            }
        }

        static void SfpList()
        {
            sSfpVariants = new List<SfpVariant>();
            // hand-made states first: they show that the probe sees a broken menu
            SfpAdd("control: an empty stack", true, delegate (List<IGameObject> m) { InventoryStack st = new InventoryStack(); st.List = new Sims3.Gameplay.Utilities.ListSorted<InventoryItem>(); SfpHand(st); });
            SfpAdd("control: a stack without a list", true, delegate (List<IGameObject> m) { SfpHand(new InventoryStack()); });
            SfpAdd("control: an entry without an object", true, delegate (List<IGameObject> m) { InventoryStack st = new InventoryStack(); st.AddItem(new InventoryItem(null, kSfpKey)); SfpHand(st); });
            foreach (IngredientData x in IngredientData.IngredientDataList)
            {
                IngredientData d = x;
                if (d == null || d.IsAbstract) continue;
                SfpKind(d.Key + (d.IsMushrooms ? " (mushroom)" : ""), !string.IsNullOrEmpty(d.PlantName) && PlantDefinition.GetPlantDefinition(d.PlantName) != null,
                    delegate (object[] a) { return Ingredient.Create(d, (Quality)a[0], (bool)a[1], d.IsMushrooms, (PlayerDisclosure)a[2]); });
            }
            foreach (PlantableNonIngredientData x in PlantableNonIngredientData.PlantableNonIngredientDataList)
            {
                PlantableNonIngredientData d = x;
                if (d != null) SfpKind(d.Key, true, delegate (object[] a) { return PlantableNonIngredient.Create(d, (Quality)a[0], (bool)a[1], (PlayerDisclosure)a[2]); });
            }
            foreach (PlantRarity x in Enum.GetValues(typeof(PlantRarity)))
            {
                PlantRarity rare = x;
                SfpAdd("mixed stack of unknown " + rare + " seeds", true, delegate (List<IGameObject> m) { SfpMixed(m, rare); });
                SfpAdd("mixed stack of " + rare + " seeds, identified in place", true, delegate (List<IGameObject> m)
                {
                    // what the Garden Station's Identify Seeds leaves: every seed known, still one stack
                    SfpMixed(m, rare);
                    foreach (IGameObject o in m) if (o.Plantable != null) o.Plantable.PlayerKnowledgeOfPlantableType = PlayerDisclosure.Exposed;
                });
                SfpAdd("mixed stack of " + rare + " seeds, identified, then one planted", true, delegate (List<IGameObject> m)
                {
                    SfpMixed(m, rare);
                    foreach (IGameObject o in m) if (o.Plantable != null) o.Plantable.PlayerKnowledgeOfPlantableType = PlayerDisclosure.Exposed;
                    IGameObject gone = m[m.Count - 1];
                    sSfpSim.Inventory.TryToRemove(gone);  // refused when the inventory cannot find it: it stays, destroyed
                    gone.Destroy();
                });
            }
            SfpAdd("a seed without plant data", true, delegate (List<IGameObject> m) { SfpMixed(m, PlantRarity.Special); foreach (IGameObject o in m) if (o.Plantable != null) o.Plantable.PlantDef = null; });
            SfpAdd("an ingredient without data", true, delegate (List<IGameObject> m)
            {
                Ingredient g = Ingredient.Create(IngredientData.NameToDataMap["Apple"]);
                SfpPut(m, g);
                g.Data = null;
            });
        }

        static void SfpMixed(List<IGameObject> m, PlantRarity rare)
        {
            for (int i = 0; i < 6; i++) { IGameObject o = PlantHelper.CreateRandomPlantable(rare, Quality.Neutral, true, PlayerDisclosure.Concealed); if (o != null) SfpPut(m, o); }
            if (m.Count == 0) throw new InvalidOperationException("no seed of this rarity");
        }

        static void SfpOne(SfpVariant v)
        {
            List<IGameObject> made = new List<IGameObject>();
            try
            {
                try { v.Make(made); }
                catch (ResetException) { throw; }
                catch (Exception e) { sSfpFailedMakes++; if (e.Message != "not made" && sSfpFound.Count < 300) sSfpFound.Add(v.Name + ": not made (" + SfpStack(e) + ")"); if (made.Count == 0) return; }
                for (int i = 0; i < sSfpTargets.Length; i++)
                {
                    if (sSfpTargets[i] == null || i > 0 && !v.AllTargets) continue;
                    int n, p;
                    Exception e = SfpMenu(sSfpTargets[i], out n, out p);
                    bool control = v.Name.StartsWith("control: ");
                    if (e != null)
                    {
                        if (v.Name == "control: an empty stack" && i == 0) sSfpControl = true;
                        if (!control) sSfpThrows++;
                    }
                    else if (n < sSfpEntries[i]) sSfpDiffs++;
                    else continue;
                    string line = v.Name + " / " + kSfpNames[i] + ": " + n + " of " + sSfpEntries[i] + " entries" + (e == null ? "" : ", " + SfpStack(e));
                    if (sSfpFound.Count < 300) sSfpFound.Add(line);
                    if (!control) SfpLog("seedfridge probe found: " + line);
                }
            }
            finally
            {
                sSfpSim.Inventory.InventoryItems.Remove(kSfpKey);
                foreach (IGameObject o in made) { if (o == null || o.HasBeenDestroyed) continue; sSfpSim.Inventory.RemoveByForce(o); o.Destroy(); }
                SfpSweep();
            }
        }

        // an item the inventory could not find by itself is still in its stack: take the whole stack out by hand
        static void SfpSweep()
        {
            foreach (uint k in new List<uint>(sSfpSim.Inventory.InventoryItems.Keys))
            {
                InventoryStack st = sSfpSim.Inventory.InventoryItems[k];
                if (st.List != null) foreach (InventoryItem it in new List<InventoryItem>(st.List)) if (it.Object != null && !it.Object.HasBeenDestroyed) it.Object.Destroy();
                sSfpSim.Inventory.InventoryItems.Remove(k);
            }
        }

        static void SfpLog(string line)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("MenuguardLog", kSfpAll);
                if (m != null) { m.Invoke(null, new object[] { line }); return; }  // static, our own, not hooked
            }
        }

        static void SfpUndo()
        {
            if (sSfpSim != null && sSfpKept != null && sSfpSim.Inventory != null) { SfpSweep(); sSfpSim.Inventory.RestoreInventoryFromList(sSfpKept); }
            sSfpKept = null; sSfpSim = null; sSfpVariants = null;
        }

        static object SeedFridgeProbe(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sSfpSim != null; SfpUndo(); return r; }
            if (op == "start")
            {
                SfpUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.Inventory == null) throw new McpException("seedfridge_probe: no active Sim");
                sSfpSim = sim;
                sSfpTargets = new GameObject[kSfpNames.Length];
                for (int i = 0; i < kSfpNames.Length; i++) sSfpTargets[i] = SfpFind(i);
                if (sSfpTargets[0] == null) { sSfpSim = null; throw new McpException("seedfridge_probe: no fridge in the world"); }
                sSfpKept = sim.Inventory.DestroyInventoryAndStoreInList() ?? new List<InventoryItem>();  // despite its name nothing is destroyed
                sSfpEntries = new int[kSfpNames.Length]; sSfpPass = new int[kSfpNames.Length];
                sSfpFound = new List<object>();
                sSfpNext = sSfpThrows = sSfpDiffs = sSfpFailedMakes = 0;
                sSfpControl = false;
                Dictionary<string, object> b = Util.Obj();
                for (int i = 0; i < kSfpNames.Length; i++)
                {
                    if (sSfpTargets[i] == null) { b[kSfpNames[i]] = "not in this world"; continue; }
                    Exception e = SfpMenu(sSfpTargets[i], out sSfpEntries[i], out sSfpPass[i]);
                    b[kSfpNames[i]] = sSfpTargets[i].GetType().Name + ": " + sSfpEntries[i] + " entries, " + sSfpPass[i] + " open" + (e == null ? "" : ", throws already: " + SfpStack(e));
                }
                SfpList();
                r["baseline"] = b; r["kept"] = sSfpKept.Count; r["variants"] = sSfpVariants.Count;
                return r;
            }
            if (sSfpVariants == null) throw new McpException("seedfridge_probe: run op start first");
            if (op == "run")
            {
                int t0 = System.Environment.TickCount, ms = (int)a.Long("ms", 1500);
                while (sSfpNext < sSfpVariants.Count && System.Environment.TickCount - t0 < ms) SfpOne(sSfpVariants[sSfpNext++]);
                r["done"] = sSfpNext >= sSfpVariants.Count; r["at"] = sSfpNext; r["of"] = sSfpVariants.Count; r["found"] = sSfpFound.Count;
                return r;
            }
            if (op != "read") throw new McpException("seedfridge_probe: op start|run|read|undo");
            string absent = "";
            for (int i = 0; i < kSfpNames.Length; i++) if (sSfpTargets[i] == null) absent += (absent.Length > 0 ? ", " : "") + kSfpNames[i];
            string line = "seedfridge probe: " + sSfpNext + " of " + sSfpVariants.Count + " variants, " + sSfpThrows + " menus threw, " + sSfpDiffs + " menus lost entries, " + sSfpFailedMakes
                + " not made, absent: " + (absent.Length > 0 ? absent : "none") + ", control throws " + sSfpControl + "; verdict: " + (sSfpControl && sSfpNext >= sSfpVariants.Count ? "ANSWERED" : "HOLLOW");
            SfpLog(line);
            r["line"] = line; r["findings"] = sSfpFound;
            return r;
        }
    }
}

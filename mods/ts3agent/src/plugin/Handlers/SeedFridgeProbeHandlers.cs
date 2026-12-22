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
    // First the case of the player reports: 1, 2, 20 and 53 unknown special seeds, with the quality and secrecy of a real seed
    // spawner, in one stack and in several, and EA's own click (GameObject.OnPick) on the fridge; then one object of every class
    // on the home lot. After that every other kind; the kinds of the Sims 3 Store come last (the read line says if any is here).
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
        class SfpVariant { public string Name; public bool AllTargets, Click; public SfpMake Make; }
        static Dictionary<GameObject, int> sSfpHome;
        static int sSfpStore, sSfpSlow, sSfpClicks;
        const uint kSfpKey = 0xFFFFFFF0u;
        static readonly BindingFlags kSfpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] kSfpNames = { "fridge", "stove", "grill", "microwave", "food processor", "counter", "planter", "science station" };
        static GameObject[] sSfpTargets;
        static int[] sSfpEntries, sSfpPass, sSfpClickBase;  // sSfpClickBase: menu lines of EA's click with the empty inventory
        static Dictionary<GameObject, Dictionary<string, int>> sSfpHomeNames;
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

        // EA's own click, without the Sim's head; -1 = the click threw, else the entries of the menu (0 = no menu)
        static int SfpClick(GameObject o, out Exception ex)
        {
            return SfpClickOf(delegate { o.OnPick((UIMouseEventArgs)UIMouseEventArgs.Create(), new GameObjectHit(GameObjectHitType.Object)); }, null, out ex);
        }

        // the same for any click; tags: gets the interactions the menu offers (lines that only open a submenu have none)
        static int SfpClickOf(WmgVoidFn click, List<InteractionObjectPair> tags, out Exception ex)
        {
            Type pie = typeof(GameObject).Assembly.GetType("Sims3.Gameplay.UI.PieMenu");
            FieldInfo head = pie.GetField("PieMenuSimHeadEnabled", kSfpAll), tree = pie.GetField("sMenuTree", kSfpAll);
            MethodInfo clear = pie.GetMethod("ClearInteractions", kSfpAll);
            object was = head.GetValue(null);
            ex = null;
            sSfpClicks++;
            clear.Invoke(null, null);  // static
            head.SetValue(null, false);
            try
            {
                click();
                int n = 0;
                Sims3.UI.Hud.MenuTree t = (Sims3.UI.Hud.MenuTree)tree.GetValue(null);
                if (t != null) foreach (Sims3.UI.Hud.MenuItem x in t)
                {
                    n++;
                    InteractionObjectPair p = x.mTag as InteractionObjectPair;
                    if (tags != null && p != null) tags.Add(p);
                }
                return n;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ex = e; return -1; }
            finally { clear.Invoke(null, null); head.SetValue(null, was); }
        }

        static void SfpHit(string line, bool control)
        {
            if (sSfpFound.Count < 300) sSfpFound.Add(line);
            if (!control) SfpLog("seedfridge probe found: " + line);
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
            // the case of the player reports first
            foreach (int x in new int[] { 1, 2, 20, 53 })
            {
                int n = x;
                SfpAdd("report: " + n + " unknown special seeds", true, delegate (List<IGameObject> m) { SfpSpecial(m, n, 0); });
                sSfpVariants[sSfpVariants.Count - 1].Click = true;
                if (n < 20) continue;
                SfpAdd("report: " + n + " unknown special seeds in stacks of 5", true, delegate (List<IGameObject> m) { SfpSpecial(m, n, 5); });
                sSfpVariants[sSfpVariants.Count - 1].Click = true;
            }
            SfpAdd("report: 53 special seeds, identified in place", true, delegate (List<IGameObject> m) { SfpSpecial(m, 53, 0); foreach (IGameObject o in m) if (o.Plantable != null) o.Plantable.PlayerKnowledgeOfPlantableType = PlayerDisclosure.Exposed; });
            sSfpVariants[sSfpVariants.Count - 1].Click = true;
            // controls, right after the reported case: they show that the probe sees a broken menu
            SfpAdd("control: an empty stack", true, delegate (List<IGameObject> m) { InventoryStack st = new InventoryStack(); st.List = new Sims3.Gameplay.Utilities.ListSorted<InventoryItem>(); SfpHand(st); });
            SfpAdd("control: a stack without a list", true, delegate (List<IGameObject> m) { SfpHand(new InventoryStack()); });
            SfpAdd("control: an entry without an object", true, delegate (List<IGameObject> m) { InventoryStack st = new InventoryStack(); st.AddItem(new InventoryItem(null, kSfpKey)); SfpHand(st); });
            Dictionary<string, bool> game = SfpGameKeys();
            List<IngredientData> kinds = new List<IngredientData>();
            foreach (IngredientData x in IngredientData.IngredientDataList) if (x != null && game.ContainsKey(x.Key ?? "")) kinds.Add(x);
            foreach (IngredientData x in IngredientData.IngredientDataList) if (x != null && !(x is IngredientData && game.ContainsKey(x.Key ?? "")) && !Sims3.Gameplay.Utilities.ItemTypes.IsOfType(x.Key, "Fish")) { kinds.Add(x); sSfpStore++; }
            foreach (IngredientData x in kinds)
            {
                IngredientData d = x;
                if (d.IsAbstract) continue;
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
            SfpAdd("hand-made: a seed whose plant is not in the plant table", true, delegate (List<IGameObject> m) { SfpBroken(m, "PlantName", "no such plant").Plantable.PlantDef = null; });
            SfpAdd("hand-made: a seed with a doubled record", true, delegate (List<IGameObject> m) { SfpBroken(m, null, null); SfpBroken(m, null, null); });
            SfpAdd("hand-made: a seed with a key no table knows", true, delegate (List<IGameObject> m) { SfpBroken(m, "Key", "no such ingredient"); });
            SfpAdd("hand-made: a seed whose ingredient record is missing", true, delegate (List<IGameObject> m) { SfpBroken(m, null, null).Data = null; });
            SfpAdd("hand-made: produce made while the plant was missing (no plant part)", true, delegate (List<IGameObject> m)
            {
                IngredientData d = (IngredientData)typeof(object).GetMethod("MemberwiseClone", kSfpAll).Invoke(IngredientData.NameToDataMap["Lifefruit"], null);
                typeof(IngredientData).GetField("PlantName").SetValue(d, "");
                SfpPut(m, Ingredient.Create(d, Quality.Neutral, true, PlayerDisclosure.Concealed));
            });
            SfpAdd("an ingredient without data", true, delegate (List<IGameObject> m)
            {
                Ingredient g = Ingredient.Create(IngredientData.NameToDataMap["Apple"]);
                SfpPut(m, g);
                g.Data = null;
            });
        }

        // the keys of the game's own ingredient table; any other plant is from the Store or a mod
        static Dictionary<string, bool> SfpGameKeys()
        {
            Dictionary<string, bool> r = new Dictionary<string, bool>();
            Sims3.Gameplay.Utilities.XmlDbData x = Sims3.Gameplay.Utilities.XmlDbData.ReadData("Ingredients");
            if (x != null && x.Tables.ContainsKey("Data")) foreach (Sims3.Gameplay.Utilities.XmlDbRow row in x.Tables["Data"].Rows) r[row.GetString("Ingredient_Key")] = true;
            return r;
        }

        delegate Quality SfpQualityFn(PlantRarity r);
        delegate PlayerDisclosure SfpKnownFn(PlantRarity r);
        // SeedSpawnerRarity.SpawnObject without the world: quality and secrecy from a spawner of this world, the seed from EA's PlantHelper
        static void SfpSpecial(List<IGameObject> m, int count, int perStack)
        {
            SeedSpawnerRarity sp = null;
            foreach (SeedSpawnerRarity x in Sims3.Gameplay.Queries.GetObjects<SeedSpawnerRarity>()) { sp = x; break; }
            SfpQualityFn q = sp == null ? null : (SfpQualityFn)Delegate.CreateDelegate(typeof(SfpQualityFn), sp, typeof(SeedSpawnerRarity).GetMethod("ChooseQuality", kSfpAll));  // bind-ok: EA's concrete method
            SfpKnownFn k = sp == null ? null : (SfpKnownFn)Delegate.CreateDelegate(typeof(SfpKnownFn), sp, typeof(SeedSpawnerRarity).GetMethod("GetPlayerDisclosure", kSfpAll));  // bind-ok: EA's concrete method
            uint stack = 0;
            for (int i = 0, tries = 0; i < count && tries < count * 3; tries++)
            {
                IGameObject o = PlantHelper.CreateRandomPlantable(PlantRarity.Special, q == null ? Quality.Neutral : q(PlantRarity.Special), true, false, k == null ? PlayerDisclosure.Concealed : k(PlantRarity.Special));
                if (o == null) continue;
                m.Add(o);
                bool ok = perStack <= 0 ? sSfpSim.Inventory.TryToAdd(o) : i % perStack == 0 ? (stack = sSfpSim.Inventory.CreateNewStack(o)) != 0 : sSfpSim.Inventory.TryToAddToStack(o, stack);
                if (!ok) throw new InvalidOperationException("the inventory refused seed " + i);
                i++;
            }
            if (m.Count == 0) throw new InvalidOperationException("no special seed was made");
        }

        // the seed's records are missing or doubled, as with a Store set that is installed only in part
        static Ingredient SfpBroken(List<IGameObject> m, string field, object value)
        {
            Ingredient g = Ingredient.Create(IngredientData.NameToDataMap["Lifefruit"], Quality.Neutral, true, PlayerDisclosure.Concealed);
            SfpPut(m, g);
            IngredientData d = (IngredientData)typeof(object).GetMethod("MemberwiseClone", kSfpAll).Invoke(g.Data, null);
            if (field != null) typeof(IngredientData).GetField(field).SetValue(d, value);
            g.Data = d;
            return g;
        }

        static void SfpMixed(List<IGameObject> m, PlantRarity rare)
        {
            for (int i = 0; i < 6; i++) { IGameObject o = PlantHelper.CreateRandomPlantable(rare, Quality.Neutral, true, PlayerDisclosure.Concealed); if (o != null) SfpPut(m, o); }
            if (m.Count == 0) throw new InvalidOperationException("no seed of this rarity");
        }

        static void SfpOne(SfpVariant v)
        {
            List<IGameObject> made = new List<IGameObject>();
            List<GameObject> again = new List<GameObject>();  // home objects whose menu was shorter
            try
            {
                try { v.Make(made); }
                catch (ResetException) { throw; }
                catch (Exception e) { sSfpFailedMakes++; if (e.Message != "not made" && sSfpFound.Count < 300) sSfpFound.Add(v.Name + ": not made (" + SfpStack(e) + ")"); if (made.Count == 0) return; }
                for (int i = 0; i < sSfpTargets.Length; i++)
                {
                    if (sSfpTargets[i] == null || i > 0 && !v.AllTargets) continue;
                    int n, p, t0 = System.Environment.TickCount;
                    Exception e = SfpMenu(sSfpTargets[i], out n, out p);
                    bool control = v.Name.StartsWith("control: ");
                    int took = System.Environment.TickCount - t0;
                    if (took > 1000) { sSfpSlow++; SfpHit(v.Name + " / " + kSfpNames[i] + ": the menu took " + took + " ms", control); }
                    if (v.Click)
                    {
                        Exception ce;
                        int c = SfpClick(sSfpTargets[i], out ce);
                        if (c <= 0 && (ce != null || sSfpClickBase[i] > 0)) { sSfpThrows++; SfpHit(v.Name + " / click on " + kSfpNames[i] + ": no menu" + (ce == null ? "" : ", " + SfpStack(ce)), false); }
                    }
                    if (e != null)
                    {
                        if (v.Name == "control: an empty stack" && i == 0) sSfpControl = true;
                        if (!control) sSfpThrows++;
                    }
                    else if (n < sSfpEntries[i]) sSfpDiffs++;
                    else continue;
                    string line = v.Name + " / " + kSfpNames[i] + ": " + n + " of " + sSfpEntries[i] + " entries" + (e == null ? "" : ", " + SfpStack(e));
                    SfpHit(line, control);
                }
                if (v.Click)
                    foreach (KeyValuePair<GameObject, int> h in sSfpHome)
                    {
                        if (h.Key.HasBeenDestroyed) continue;
                        int n, p;
                        Exception e = SfpMenu(h.Key, out n, out p);
                        if (e == null && n >= h.Value) continue;
                        if (e != null) sSfpThrows++; else sSfpDiffs++;
                        SfpHit(v.Name + " / " + h.Key.GetType().Name + ": " + n + " of " + h.Value + " entries" + (e == null ? ", missing: " + SssLess(sSfpHomeNames[h.Key], SssMenu(h.Key)) : ", " + SfpStack(e)), false);
                        if (e == null) again.Add(h.Key);
                    }
            }
            finally
            {
                sSfpSim.Inventory.InventoryItems.Remove(kSfpKey);
                foreach (IGameObject o in made) { if (o == null || o.HasBeenDestroyed) continue; sSfpSim.Inventory.RemoveByForce(o); o.Destroy(); }
                SfpSweep();
            }
            // the same menu with the empty inventory: as short as with the seeds = the seeds are not the reason
            foreach (GameObject o in again)
            {
                int n, p;
                if (o.HasBeenDestroyed || SfpMenu(o, out n, out p) != null) continue;
                SfpHit(v.Name + " / " + o.GetType().Name + " without the seeds: " + n + " of " + sSfpHome[o] + " entries" + (n < sSfpHome[o] ? ", so the seeds are not the reason" : ", so the seeds are the reason"), false);
                if (n >= sSfpHome[o]) continue;
                sSfpHome[o] = n;
                sSfpHomeNames[o] = SssMenu(o);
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

        static void SfpLog(string line) { SfpLog("MenuguardLog", line); }
        static void SfpLog(string method, string line)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(method, kSfpAll);
                if (m != null) { m.Invoke(null, new object[] { line }); return; }  // static, our own, not hooked
            }
        }

        static void SfpUndo()
        {
            if (sSfpSim != null && sSfpKept != null && sSfpSim.Inventory != null) { SfpSweep(); sSfpSim.Inventory.RestoreInventoryFromList(sSfpKept); }
            sSfpKept = null; sSfpSim = null; sSfpVariants = null; sSfpHome = null; sSfpHomeNames = null;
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
                sSfpEntries = new int[kSfpNames.Length]; sSfpPass = new int[kSfpNames.Length]; sSfpClickBase = new int[kSfpNames.Length];
                sSfpFound = new List<object>();
                sSfpNext = sSfpThrows = sSfpDiffs = sSfpFailedMakes = sSfpStore = sSfpSlow = sSfpClicks = 0;
                sSfpControl = false;
                Dictionary<string, object> b = Util.Obj();
                for (int i = 0; i < kSfpNames.Length; i++)
                {
                    if (sSfpTargets[i] == null) { b[kSfpNames[i]] = "not in this world"; continue; }
                    Exception cb, e = SfpMenu(sSfpTargets[i], out sSfpEntries[i], out sSfpPass[i]);
                    b[kSfpNames[i]] = sSfpTargets[i].GetType().Name + ": " + sSfpEntries[i] + " entries, " + sSfpPass[i] + " open, click " + (sSfpClickBase[i] = SfpClick(sSfpTargets[i], out cb)) + " lines" + (e == null ? "" : ", throws already: " + SfpStack(e));
                }
                // one object of each class on the home lot whose menu works with an empty inventory
                sSfpHome = new Dictionary<GameObject, int>(); sSfpHomeNames = new Dictionary<GameObject, Dictionary<string, int>>();
                Dictionary<Type, bool> seen = new Dictionary<Type, bool>();
                if (sim.LotHome != null)
                    foreach (GameObject o in sim.LotHome.GetObjects<GameObject>())
                    {
                        int n, p;
                        if (o == null || seen.ContainsKey(o.GetType()) || seen.Count >= 120) continue;
                        seen[o.GetType()] = true;
                        // built twice: what only the first menu has (as the two entries of a Sim in run r22-m1) is no loss
                        if (SfpMenu(o, out n, out p) != null || SfpMenu(o, out n, out p) != null) continue;
                        sSfpHome[o] = n;
                        sSfpHomeNames[o] = SssMenu(o);
                    }
                Exception ce;
                b["click on the fridge"] = SfpClick(sSfpTargets[0], out ce) + " menu lines" + (ce == null ? "" : ", " + SfpStack(ce));
                SfpList();
                r["home objects"] = sSfpHome.Count;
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
                + " not made, " + sSfpSlow + " slow, " + sSfpClicks + " clicks, Store or mod kinds " + sSfpStore + ", absent: " + (absent.Length > 0 ? absent : "none") + ", control throws " + sSfpControl + "; verdict: " + (sSfpControl && sSfpNext >= sSfpVariants.Count ? "ANSWERED" : "HOLLOW");
            SfpLog(line);
            r["line"] = line; r["findings"] = sSfpFound;
            return r;
        }
    }
}

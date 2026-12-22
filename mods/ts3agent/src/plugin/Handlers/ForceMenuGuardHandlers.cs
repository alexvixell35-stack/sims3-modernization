using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;

namespace Ts3Agent
{
    // Forced repros for docs/8000 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // menuguard: EA's own clicks on the fridge, the active Sim and a carried apple, each with one entry that fails (WmgMenus); off = every
    // click without a menu, on = every menu there with all other entries. The lists are put back at once.
    public static partial class Handlers
    {
        static void RegisterForceMenuGuard()
        {
            Dispatcher.Register("menuguard_force", delegate (Args a) { return WmgRun(a, 0); });
            Dispatcher.Register("mixedstackfind_force", delegate (Args a) { return WmgRun(a, 1); });
            Dispatcher.Register("emptystack_force", delegate (Args a) { return WmgRun(a, 2); });
            Dispatcher.Register("cookscanlive_force", delegate (Args a) { return WmgRun(a, 3); });
            Dispatcher.Register("dragrefused_force", delegate (Args a) { return WmgRun(a, 4); });  // ForceInvOneHomeHandlers.cs
            Dispatcher.Register("onelist_force", delegate (Args a) { return WmgRun(a, 5); });
            Dispatcher.Register("stacksplit_force", delegate (Args a) { return WmgRun(a, 6); });  // ForceStackSplitHandlers.cs
        }

        static readonly string[] kWmgSwitch = { "menuguard", "mixedstackfind", "emptystack", "cookscanlive", "dragrefused", "onelist", "stacksplit" };
        static readonly int[] kWmgWould = { 68000, 68003, 68006, 68009, 68012, 68015, 68100 };
        const BindingFlags kWmgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWmgBase;
        static bool sWmgSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WmgPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T WmgObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWmgMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWmgMade = new List<GameObject>();
        delegate void WmgVoidFn();
        static object WmgGet(object o, Type t, string f) { return t.GetField(f, kWmgAll).GetValue(o); }
        static void WmgSet(object o, Type t, string f, object v) { t.GetField(f, kWmgAll).SetValue(o, v); }
        static Delegate WmgFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWmgAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WmgMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWmgAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sWmgSim;
        static Sims3.Gameplay.Objects.Appliances.Fridge sWmgFridge;
        static bool sWmgBug;
        static string sWmgWhat;
        static bool WmgThrows(WmgVoidFn f)
        {
            try { f(); return false; }
            catch (ResetException) { throw; }
            catch (Exception) { return true; }
        }

        static object WmgRun(Args a, int part)
        {
            RequireLive();
            string sw = kWmgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WmgUndo(); sWmgSet = true; WmgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWmgSet; WmgUndo(); return r; }
            if (!sWmgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 68104) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWmgBase = (int[])c.Clone(); WmgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWmgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWmgWould[part];
            int would = c[ws] - sWmgBase[ws], fixd = c[ws + 1] - sWmgBase[ws + 1], err = c[ws + 2] - sWmgBase[ws + 2];
            bool bug;
            string detail = WmgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = part == 0 && on != true && sWmgNoMenu < sWmgTold ? "UNEXPECTED" : err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WmgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWmgSwitch[part];
            switch (sw)
            {
                case "menuguard":
                {
                    sWmgSim = Sim.ActiveActor;
                    if (sWmgSim == null || sWmgSim.Inventory == null) throw new McpException("menuguard_force: no active Sim");
                    foreach (Sims3.Gameplay.Objects.Appliances.Fridge f in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Appliances.Fridge>())
                        if (f.InWorld && f.LotCurrent != null && (sWmgFridge == null || f.LotCurrent == sWmgSim.LotHome)) sWmgFridge = f;
                    if (sWmgFridge == null) throw new McpException("menuguard_force: no fridge in the world");
                    break;
                }
                case "dragrefused":
                case "stacksplit":
                case "onelist": WohSetup(); break;
                case "emptystack":
                case "cookscanlive":
                {
                    sWmgSim = Sim.ActiveActor;
                    if (sWmgSim == null || sWmgSim.Inventory == null) throw new McpException(sw + "_force: no active Sim");
                    if (sw == "cookscanlive") WmgDeadTop(r);
                    break;
                }
                case "mixedstackfind":
                {
                    sWmgSim = Sim.ActiveActor;
                    if (sWmgSim == null || sWmgSim.Inventory == null) throw new McpException("mixedstackfind_force: no active Sim");
                    break;
                }
            }
        }

        static void WmgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kWmgSwitch[part];
            switch (sw)
            {
                case "dragrefused": WohDragTrigger(); break;
                case "onelist": WohListTrigger(); break;
                case "stacksplit": WspTrigger(); break;
                case "emptystack":
                {
                    // the two states by hand: a stack with an empty list, one without a list; then EA's ingredient scan, EA's add and EA's repair at load
                    Inventory inv = sWmgSim.Inventory;
                    WmgVoidFn repair = (WmgVoidFn)Delegate.CreateDelegate(typeof(WmgVoidFn), inv, typeof(Inventory).GetMethod("RemoveDeadItems", kWmgAll));  // bind-ok: EA's concrete method
                    InventoryStack a = new InventoryStack();
                    a.List = new Sims3.Gameplay.Utilities.ListSorted<InventoryItem>();
                    inv.InventoryItems[0xFFFFFFF0u] = a;
                    bool scan = WmgThrows(delegate { Recipe.GetCookableIngredients(inv); });
                    bool left = inv.InventoryItems.ContainsKey(0xFFFFFFF0u);
                    inv.InventoryItems.Remove(0xFFFFFFF0u);
                    inv.InventoryItems[0xFFFFFFF1u] = new InventoryStack();
                    bool load = WmgThrows(repair);
                    left |= inv.InventoryItems.ContainsKey(0xFFFFFFF1u);
                    inv.InventoryItems.Remove(0xFFFFFFF1u);
                    sWmgBug = scan || load || left;
                    sWmgWhat = "ingredient scan with an empty stack " + (scan ? "throws" : "ok") + ", load repair with a stack without a list " + (load ? "throws" : "ok") + ", stacks " + (left ? "still there" : "gone");
                    break;
                }
                case "cookscanlive":
                {
                    WmgDeadFirst(r);
                    List<Ingredient> got = Recipe.GetCookableIngredients(sWmgSim.Inventory);
                    int none = 0, dead = 0;
                    foreach (Ingredient g in got) if (g == null) none++; else if (g.HasBeenDestroyed) dead++;
                    if (none + dead == got.Count) throw new McpException("cookscanlive_force: the scan did not give the apple");
                    sWmgBug = none + dead > 0;
                    sWmgWhat = "ingredient scan gave " + got.Count + " entries, " + none + " empty, " + dead + " destroyed";
                    break;
                }
                case "menuguard": WmgMenus(); break;
                case "mixedstackfind":
                {
                    // two unknown special seeds in one stack: the first an Ingredient, the second not (EA's own stacking decides the order)
                    Type pet = typeof(Sims3.Gameplay.Objects.Appliances.Fridge).Assembly.GetType("Sims3.Gameplay.Objects.Appliances.MakeGourmetFoodForPet");
                    ItemTestFunction horse = (ItemTestFunction)Delegate.CreateDelegate(typeof(ItemTestFunction), pet.GetMethod("IsHorseFood", kWmgAll));  // bind-ok: EA's static method
                    Inventory inv = sWmgSim.Inventory;
                    bool found = false, threw = false;
                    string pair = "";
                    foreach (string fruit in new string[] { "Lifefruit", "Flame Fruit", "Steak", "Egg" })
                    {
                        IngredientData d;
                        if (found || !IngredientData.NameToDataMap.TryGetValue(fruit, out d)) continue;
                        foreach (PlantableNonIngredientData n in PlantableNonIngredientData.GetSeeds(PlantRarity.Special))
                        {
                            if (found) break;
                            IGameObject a = Ingredient.Create(d, Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Concealed), b = PlantableNonIngredient.Create(n, Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Concealed);
                            if (a != null && b != null)
                            {
                                uint key = inv.CreateNewStack(a);
                                if (key != 0 && inv.TryToAddToStack(b, key) && inv.InventoryItems[key].List.Count == 2 && inv.InventoryItems[key].List[0].Object is Ingredient)
                                {
                                    found = true;
                                    pair = fruit + " and " + n.Key;
                                    threw = WmgThrows(delegate { inv.Find<Ingredient>(horse); });
                                }
                            }
                            foreach (IGameObject o in new IGameObject[] { a, b }) if (o != null) { inv.RemoveByForce(o); o.Destroy(); }
                        }
                    }
                    if (!found) throw new McpException("mixedstackfind_force: no pair of special seeds with the Ingredient first");
                    sWmgBug = threw;
                    sWmgWhat = "looking for horse food in a stack of unknown " + pair + " seeds " + (threw ? "throws" : "ok");
                    break;
                }
            }
        }

        // An interaction as a script mod brings it: its class is not EA's. One of its methods throws (or hands out an empty entry), as Fault says.
        enum WmgFault { None, Test, Name, Add, Empty }
        class WmgModAct : ImmediateInteraction<Sim, GameObject> { protected override bool Run() { return true; } }
        [DoesntRequireTuning]
        class WmgModDef : ImmediateInteractionDefinition<Sim, GameObject, WmgModAct>
        {
            readonly WmgFault mFault;
            public WmgModDef() { }
            public WmgModDef(WmgFault fault) { mFault = fault; }
            void Fail(WmgFault at) { if (mFault == at) throw new InvalidOperationException("menuguard_force: a mod's entry fails in " + at); }
            protected override bool Test(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { Fail(WmgFault.Test); return true; }
            protected override string GetInteractionName(Sim a, GameObject target, InteractionObjectPair iop) { Fail(WmgFault.Name); return "menuguard test"; }
            protected override void AddInteractions(InteractionObjectPair iop, Sim a, GameObject target, List<InteractionObjectPair> results)
            {
                Fail(WmgFault.Add);
                results.Add(mFault == WmgFault.Empty ? null : iop);
            }
        }

        static string sWmgCases;
        static int sWmgNoMenu, sWmgShort, sWmgTold;  // sWmgNoMenu: clicks without a menu, sWmgShort: menus that lost or gained something

        // one click with a bad entry in front of the list (null: the caller has broken something else)
        static void WmgCase(string name, WmgVoidFn click, int want, List<InteractionObjectPair> list, InteractionObjectPair bad)
        {
            List<InteractionObjectPair> tags = new List<InteractionObjectPair>();
            Exception ex;
            if (list != null) list.Insert(0, bad);
            try { SfpClickOf(click, tags, out ex); }
            finally { if (list != null) list.RemoveAt(0); }  // not Remove: EA's Equals reads the definition, which one entry lacks (run r22-m7)
            bool dead = ex != null || tags.Count == 0;
            if (dead) sWmgNoMenu++; else if (tags.Count != want) sWmgShort++;
            sWmgTold++;
            sWmgCases += (sWmgCases.Length > 0 ? ", " : "") + name + " " + (dead ? "no menu" + (ex == null ? "" : " (" + ex.GetType().Name + ")") : tags.Count + " of " + want);
        }

        // what the click offers now; a healthy entry of the mod must be in it
        static int WmgBase(string what, WmgVoidFn click, List<InteractionObjectPair> list, GameObject o)
        {
            List<InteractionObjectPair> tags = new List<InteractionObjectPair>(), more = new List<InteractionObjectPair>();
            Exception ex;
            SfpClickOf(click, tags, out ex);
            if (ex != null) throw new McpException("menuguard_force: the menu of the " + what + " fails already: " + SfpStack(ex));
            list.Insert(0, new InteractionObjectPair(new WmgModDef(WmgFault.None), o));
            try { SfpClickOf(click, more, out ex); }
            finally { list.RemoveAt(0); }
            if (ex != null || more.Count != tags.Count + 1) throw new McpException("menuguard_force: a healthy entry does not show on the " + what + " (" + tags.Count + ", then " + more.Count + ")" + (ex == null ? "" : ": " + SfpStack(ex)));
            return tags.Count;
        }

        // EA's own clicks (OnPick, OnPickFromInventory) on the fridge, on the active Sim and on an apple he carries, each with one bad entry
        static void WmgMenus()
        {
            Sim me = sWmgSim;
            Sims3.Gameplay.Objects.Appliances.Fridge fridge = sWmgFridge;
            sWmgCases = ""; sWmgNoMenu = sWmgShort = sWmgTold = 0;
            WmgVoidFn onFridge = delegate { fridge.OnPick((Sims3.UI.UIMouseEventArgs)Sims3.UI.UIMouseEventArgs.Create(), new GameObjectHit(GameObjectHitType.Object)); };
            WmgVoidFn onMe = delegate { me.OnPick((Sims3.UI.UIMouseEventArgs)Sims3.UI.UIMouseEventArgs.Create(), new GameObjectHit(GameObjectHitType.Object)); };
            WmgFault[] faults = { WmgFault.Test, WmgFault.Name, WmgFault.Add, WmgFault.Empty };
            int want = WmgBase("fridge", onFridge, fridge.Interactions, fridge);
            InventoryStack st = new InventoryStack();
            st.List = new Sims3.Gameplay.Utilities.ListSorted<InventoryItem>();
            me.Inventory.InventoryItems[0xFFFFFFF0u] = st;
            try { WmgCase("fridge, empty stack in the inventory:", onFridge, want, null, null); }
            finally { me.Inventory.InventoryItems.Remove(0xFFFFFFF0u); }
            WmgCase("fridge, entry without a definition:", onFridge, want, fridge.Interactions, new InteractionObjectPair(null, fridge));
            foreach (WmgFault f in faults) WmgCase("fridge, mod " + f + ":", onFridge, want, fridge.Interactions, new InteractionObjectPair(new WmgModDef(f), fridge));
            want = WmgBase("active Sim", onMe, me.Interactions, me);
            WmgCase("Sim, own entry without a definition:", onMe, want, me.SoloInteractions, new InteractionObjectPair(null, me));
            foreach (WmgFault f in faults) WmgCase("Sim, mod " + f + ":", onMe, want, me.Interactions, new InteractionObjectPair(new WmgModDef(f), me));
            GameObject apple = Ingredient.Create(IngredientData.NameToDataMap["Apple"], Sims3.Gameplay.Objects.Quality.Neutral, false, PlayerDisclosure.Exposed) as GameObject;
            if (apple == null) throw new McpException("menuguard_force: no apple");
            try
            {
                if (me.Inventory.CreateNewStack(apple) == 0) throw new McpException("menuguard_force: the inventory refused the apple");
                WmgVoidFn onApple = delegate { apple.OnPickFromInventory((Sims3.UI.UIMouseEventArgs)Sims3.UI.UIMouseEventArgs.Create(), false); };
                List<InteractionObjectPair> own = apple.ItemComp.InteractionsInventory;
                own.Add(new InteractionObjectPair(new WmgModDef(WmgFault.None), apple));  // so that there always is a menu
                want = WmgBase("apple", onApple, own, apple);
                foreach (WmgFault f in faults) WmgCase("carried apple, mod " + f + ":", onApple, want, own, new InteractionObjectPair(new WmgModDef(f), apple));
            }
            finally { me.Inventory.RemoveByForce(apple); apple.Destroy(); }
            sWmgBug = sWmgNoMenu + sWmgShort > 0;
            sWmgWhat = sWmgNoMenu + " of " + sWmgTold + " clicks without a menu, " + sWmgShort + " menus with other entries missing (" + sWmgCases + ")";
        }

        static readonly List<IGameObject> sWmgSeeds = new List<IGameObject>();

        static IGameObject sWmgDead;
        static uint sWmgKey;

        // an apple in a stack of its own, and unknown special seeds in one stack, all identified in place, then one Ingredient below the
        // first item destroyed: EA's removal by object does not find it, so it stays. In run r22-m3 it was made the first item at once; the
        // game disposes of an object only after the step, looks for it once more and then found it: no dead entry. So op trigger goes on.
        static void WmgDeadTop(Dictionary<string, object> r)
        {
            Inventory inv = sWmgSim.Inventory;
            IGameObject apple = Ingredient.Create(IngredientData.NameToDataMap["Apple"], Sims3.Gameplay.Objects.Quality.Neutral, false, PlayerDisclosure.Exposed);
            if (apple == null || inv.CreateNewStack(apple) == 0) throw new McpException("cookscanlive_force: no apple");
            sWmgSeeds.Add(apple);
            uint key = 0;
            foreach (string fruit in new string[] { "Lifefruit", "Steak", "Egg" })
            {
                IngredientData d;
                if (!IngredientData.NameToDataMap.TryGetValue(fruit, out d)) continue;
                IGameObject o = Ingredient.Create(d, Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Concealed);
                if (o == null) continue;
                if (key == 0) key = inv.CreateNewStack(o); else if (!inv.TryToAddToStack(o, key)) { o.Destroy(); continue; }
                sWmgSeeds.Add(o);
            }
            foreach (PlantableNonIngredientData n in PlantableNonIngredientData.GetSeeds(PlantRarity.Special))
            {
                IGameObject o = PlantableNonIngredient.Create(n, Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Concealed);
                if (o != null) { if (inv.TryToAddToStack(o, key)) sWmgSeeds.Add(o); else o.Destroy(); }
            }
            InventoryStack st;
            if (key == 0 || !inv.InventoryItems.TryGetValue(key, out st) || st.List.Count < 2) throw new McpException("cookscanlive_force: no stack of special seeds");
            foreach (IGameObject o in sWmgSeeds) if (o != apple) o.Plantable.PlayerKnowledgeOfPlantableType = PlayerDisclosure.Exposed;
            IGameObject dead = null;
            foreach (InventoryItem i in st.List) if (i.Object != st.List[0].Object && i.Object is Ingredient) dead = i.Object;
            if (dead == null) throw new McpException("cookscanlive_force: no second Ingredient in the stack");
            dead.Destroy();
            sWmgDead = dead; sWmgKey = key;
            r["items"] = st.List.Count;
        }

        // the game has disposed of the destroyed seed by now; the items above it are taken out until it is the first one
        static void WmgDeadFirst(Dictionary<string, object> r)
        {
            Inventory inv = sWmgSim.Inventory;
            InventoryStack st;
            if (sWmgDead == null || !inv.InventoryItems.TryGetValue(sWmgKey, out st)) throw new McpException("cookscanlive_force: the stack is gone");
            if (!sWmgDead.HasBeenDestroyed) throw new McpException("cookscanlive_force: the destroyed seed is still there");
            bool stayed = false;
            foreach (InventoryItem i in st.List) stayed |= i.Object == sWmgDead;
            r["destroyed seed still listed"] = stayed;  // false: another switch (invfindref) found it; then it is put back by hand
            if (!stayed) st.AddItem(new InventoryItem(sWmgDead, sWmgKey));
            while (st.List.Count > 1 && st.List[0].Object != sWmgDead) { IGameObject top = st.List[0].Object; if (!inv.TryToRemove(top)) break; top.Destroy(); }
            if (st.List[0].Object != sWmgDead) throw new McpException("cookscanlive_force: the destroyed seed is not the first item");
            r["items"] = st.List.Count;
        }

        static string WmgRead(int part, out bool bug)
        {
            if (kWmgSwitch[part] == "dragrefused") return WohDragRead(out bug);
            if (kWmgSwitch[part] == "stacksplit") return WspRead(out bug);
            bug = sWmgBug;
            return sWmgWhat;
        }

        static void WmgUndo()
        {
            if (sWmgSim != null && !sWmgSim.HasBeenDestroyed && sWmgSim.Inventory != null && sWmgSeeds.Count > 0)
            {
                // by hand: EA's removal does not find all of them
                List<IGameObject> got = new List<IGameObject>();
                Predicate<IGameObject> mine = delegate (IGameObject o) { return sWmgSeeds.Contains(o); };
                SssTake(sWmgSim.Inventory, mine, got);
                if (sWmgSim.Household != null && sWmgSim.Household.SharedFridgeInventory != null) SssTake(sWmgSim.Household.SharedFridgeInventory.Inventory, mine, got);
                foreach (IGameObject o in sWmgSeeds) if (!o.HasBeenDestroyed) o.Destroy();
            }
            sWmgDead = null; sWmgKey = 0;
            sWmgSeeds.Clear();
            sWmgSim = null; sWmgFridge = null; sWmgWhat = null;
            sWmgSet = false; sWmgBase = null;
        }
    }
}

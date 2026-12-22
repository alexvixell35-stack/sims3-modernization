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
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // menuguard (docs/8000, ON by default, crash guard): one entry or one item that throws does not take down a whole object menu.
    // [verified, decompiled] a click runs GetAllInteractionsForActor -> BuildInteractions -> ValidateInteractionList ->
    // PieMenu.TestAndBringUpPieMenu; none of them has a try, so one exception ends the click and no menu opens. All meals of a
    // fridge are one definition, and it reads the whole inventory first.
    // Every hook runs EA's method first and hands its answer on unchanged. Only when that threw is the same work done once more,
    // entry by entry (item by item in the ingredient scan), without the ones that throw. An item is never changed or removed.
    // ResetException and ThreadAbortException always go on. Each kind of failure is written to ts3native.log once.
    // A click that still throws (an object with its own click code) is logged with its stack and goes on as in EA: without the
    // log it ends in silence, because the task that handles clicks lets the exception out (docs/8000).
    // Two more places where one entry ended a click: a Sim's menu is sorted by path and name before it is tested
    // (InteractionObjectPair.CompareTo), and the menus of a Sim's own entries and of inventory items have loops of their own.
    //
    // mixedstackfind (docs/8000, ON by default, EA bug fix): unknown seeds of one rarity share a stack, whatever they are:
    // "Unknown Special Seed" holds Life Fruit and Flame Fruit (Ingredient) next to Money Tree and Death Flower (not). EA's typed
    // searches look at the type of the first item only and hand every item of the stack to the test, which then reads null.
    // FindAll tests each item. Fix: when a search threw, or found an item of another type, it runs again testing each item.
    // Counters: [68003] would, [68004] fixed, [68005] errors.
    //
    // Counters of menuguard: [68000] would (switch turned off at runtime: a failure went on as in EA), [68001] fixed (entries or items left
    // out), [68002] errors (the second try failed too).
    public static partial class Fixes
    {
        const int kMgd = 68000, kMsf = 68003, kMgdLogKinds = 40;
        const BindingFlags kMgdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void MgdInitFn(MenuTree tree, ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tip, bool enabled);
        static readonly Type sMgdPie = typeof(GameObject).Assembly.GetType("Sims3.Gameplay.UI.PieMenu");
        static readonly FieldInfo sMgdList = typeof(GameObject).GetField("mInteractions", kMgdAll);
        static readonly Dictionary<string, bool> sMgdSeen = new Dictionary<string, bool>();
        static MgdInitFn sMgdInit;

        static void ApplyMenuGuard()
        {
            if (ShortcutOn("mixedstackfind"))
            {
                Patch(typeof(Inventory), "FindItem", new Type[] { typeof(Type), typeof(ItemTestFunction), typeof(object), typeof(bool) }, typeof(MsfFindHook), "FindHook", "FindOrig");
                Patch(typeof(Inventory), "FindItemListNotInUse", new Type[] { typeof(Type), typeof(ItemTestFunction), typeof(object), typeof(int) }, typeof(MsfListHook), "ListHook", "ListOrig");
                Patch(typeof(Inventory), "ContainsType", new Type[] { typeof(Type), typeof(bool), typeof(int), typeof(ItemTestFunction), typeof(object) }, typeof(MsfHasHook), "HasHook", "HasOrig");
            }
            ApplyStackGuard();  // StackGuard.cs: emptystack, cookscanlive
            if (ShortcutOn("menuguard") || ShortcutOn("emptystack") || ShortcutOn("cookscanlive"))
                Patch(typeof(Inventory), "GetCookableIngredients", Type.EmptyTypes, typeof(MgdScanHook), "ScanHook", "ScanOrig");
            if (!ShortcutOn("menuguard")) return;
            Patch(typeof(Sims3.Gameplay.Tasks.PickObjectTask), "ProcessClick", new Type[] { typeof(ScenePickArgs), typeof(bool) }, typeof(MgdClickHook), "ClickHook", "ClickOrig");
            Type pairs = typeof(List<InteractionObjectPair>);
            Patch(typeof(GameObject), "GetAllInteractionsForActor", new Type[] { typeof(IActor) }, typeof(MgdAllHook), "AllHook", "AllOrig");
            Patch(typeof(GameObject), "BuildInteractions", new Type[] { typeof(IActor), pairs }, typeof(MgdBuildHook), "BuildHook", "BuildOrig");
            Patch(typeof(GameObject), "BuildInteractions", new Type[] { typeof(IActor), pairs, typeof(InteractionDefinition[]) }, typeof(MgdDefsHook), "DefsHook", "DefsOrig");
            Patch(typeof(GameObject), "ValidateInteractionList", new Type[] { typeof(Sim), pairs }, typeof(MgdValidHook), "ValidHook", "ValidOrig");
            Patch(typeof(GameObject), "GetAllInventoryInteractionsForActor", new Type[] { typeof(IActor) }, typeof(MgdItemHook), "ItemHook", "ItemOrig");
            Patch(typeof(Sim), "GetAllInteractionsForActor", new Type[] { typeof(IActor) }, typeof(MgdSimHook), "SimHook", "SimOrig");
            Patch(typeof(InteractionObjectPair), "CompareTo", new Type[] { typeof(InteractionObjectPair) }, typeof(MgdOrderHook), "OrderHook", "OrderOrig");
            MethodInfo init = sMgdPie == null ? null : sMgdPie.GetMethod("InitInteractionMenuItems", kMgdAll);
            if (init == null) AppliedLog().Add("menuguard: PieMenu.InitInteractionMenuItems not found, menu tests not guarded");
            else
            {
                sMgdInit = (MgdInitFn)Delegate.CreateDelegate(typeof(MgdInitFn), init);
                Patch(sMgdPie, "TestAndBringUpPieMenu", new Type[] { typeof(IGameObject), typeof(UIMouseEventArgs), typeof(GameObjectHit), pairs, typeof(InteractionMenuTypes), typeof(string),
                    typeof(bool), typeof(GreyedOutTooltipCallback) }, typeof(MgdPieHook), "PieHook", "PieOrig");
            }
            Patch(typeof(Recipe), "CalculateCost", new Type[] { typeof(List<Ingredient>), typeof(List<Ingredient>), typeof(List<Ingredient>).MakeByRefType(), typeof(List<Ingredient>).MakeByRefType(),
                typeof(List<IngredientData>).MakeByRefType() }, typeof(MgdCostHook), "CostHook", "CostOrig");
        }

        // pure (rows in MenuGuardChecks.cs): must this exception go on? (the game's mscorlib has no ThreadAbortException type)
        internal static bool MgdMustThrow(Exception e) { return e is ResetException || e.GetType().Name == "ThreadAbortException" || e is StackOverflowException || e is OutOfMemoryException; }

        // after EA's method threw: may the guard do the work again?
        static bool MgdOn(Exception e)
        {
            if (MgdMustThrow(e)) return false;
            if (ShortcutOn("menuguard")) return true;
            PatchCounters()[kMgd]++;
            return false;
        }

        // one entry or item left out
        static void MgdDrop(string where, object owner, object part, Exception e)
        {
            PatchCounters()[kMgd + 1]++;
            try
            {
                string own = owner == null ? "?" : owner.GetType().FullName, it = MgdKind(part), key = where + "|" + own + "|" + it + "|" + e.GetType().Name;
                if (sMgdSeen.ContainsKey(key) || sMgdSeen.Count >= kMgdLogKinds) return;
                sMgdSeen[key] = true;
                DiagLine("menuguard: " + where + " of " + own + " without " + it + ": " + e.GetType().Name + ": " + e.Message);
                string[] st = (e.StackTrace ?? "").Split('\n');
                for (int i = 0; i < st.Length && i < 6; i++) if (st[i].Trim().Length > 0) DiagLine("menuguard:   " + st[i].Trim());
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMgd + 2]++; }
        }

        // what the log says about an entry or an item
        static string MgdKind(object o)
        {
            if (o == null) return "nothing";
            string s = o as string;
            if (s != null) return s;
            InteractionObjectPair p = o as InteractionObjectPair;
            if (p != null) o = p.InteractionDefinition;
            InventoryItem ii = o as InventoryItem;
            if (ii != null) o = ii.Object;
            if (o == null) return "an entry with no object";
            string k = o.GetType().FullName;
            Ingredient g = o as Ingredient;
            PlantableNonIngredient n = o as PlantableNonIngredient;
            GameObject obj = o as GameObject;
            if (g != null) k += " '" + g.IngredientKey + "'" + (g.Data == null ? " no data" : "");
            if (n != null) k += " '" + n.Key + "'";
            if (obj == null) return k;
            if (obj.HasBeenDestroyed) return k + " destroyed";
            if (obj.Plantable == null) return k + (g != null || n != null ? " no plant part" : "");
            return k + (obj.Plantable.IsSeed ? " seed" : " produce") + (obj.Plantable.PlantDef == null ? " no plant data" : " " + obj.Plantable.PlantDef.PlantName + " " + obj.Plantable.PlantDef.Rarity)
                + " " + obj.Plantable.PlayerKnowledgeOfPlantableType;
        }

        // EA's BuildInteractions, each entry on its own; what an entry added before it threw stays
        static void MgdEach(object owner, IActor s, IEnumerable<InteractionObjectPair> pairs, List<InteractionObjectPair> into)
        {
            foreach (InteractionObjectPair p in pairs)
            {
                try { if (s != null || p.InteractionDefinition is IActorlessDefinition) p.AddInteractions(s, into); }
                catch (Exception e)
                {
                    if (MgdMustThrow(e)) throw;
                    MgdDrop("menu", owner, p, e);
                }
            }
        }

        // the entries whose AddInteractions works; null = all of them do
        static List<InteractionObjectPair> MgdWorking(object owner, IActor s, List<InteractionObjectPair> pairs)
        {
            if (pairs == null) return null;
            List<InteractionObjectPair> good = new List<InteractionObjectPair>(), scratch = new List<InteractionObjectPair>();
            foreach (InteractionObjectPair p in pairs)
            {
                try { p.AddInteractions(s, scratch); good.Add(p); }
                catch (Exception e) { if (MgdMustThrow(e)) throw; MgdDrop("menu", owner, p, e); }
            }
            return good.Count == pairs.Count ? null : good;
        }

        // the menu of an item in an inventory: EA's method again, on a list without the entries that throw
        public class MgdItemHook
        {
            public List<InteractionObjectPair> ItemHook(IActor s)
            {
                try { return ItemOrig(s); }
                catch (Exception e)
                {
                    if (!MgdOn(e)) throw;
                    ItemComponent item = ((GameObject)(object)this).ItemComp;
                    List<InteractionObjectPair> all = item == null ? null : item.InteractionsInventory, good = MgdWorking(this, s, all);
                    if (good == null) throw;
                    item.InteractionsInventory = good;
                    try { return ItemOrig(s); }
                    finally { item.InteractionsInventory = all; }
                }
            }
            public List<InteractionObjectPair> ItemOrig(IActor s) { return null; }
        }

        // a click on the active Sim: his own entries (SoloInteractions) are added in a loop of their own. AddSoloInteraction stores
        // "def as InteractionDefinition", so an object of the wrong type becomes an entry without a definition
        public class MgdSimHook
        {
            public List<InteractionObjectPair> SimHook(IActor actor)
            {
                try { return SimOrig(actor); }
                catch (Exception e)
                {
                    if (!MgdOn(e)) throw;
                    Sim sim = (Sim)(object)this;
                    List<InteractionObjectPair> all = sim.SoloInteractions, good = actor == sim ? MgdWorking(sim, actor, all) : null;
                    if (good == null) throw;
                    sim.SoloInteractions = good;
                    try { return SimOrig(actor); }
                    finally { sim.SoloInteractions = all; }
                }
            }
            public List<InteractionObjectPair> SimOrig(IActor actor) { return null; }
        }

        // no path or no name: such an entry goes to the end of the order, and the menu test leaves it out
        static bool MgdUnnamed(InteractionObjectPair p)
        {
            if (p == null) return true;
            try
            {
                bool none = p.InteractionDefinition.GetPath(false).Length < 0;
                Sim s = Sim.ActiveActor;
                if (s == null) return none;
                InteractionInstanceParameters ip = new InteractionInstanceParameters(p, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                p.InteractionDefinition.GetInteractionName(ref ip);
                return none;
            }
            catch (Exception e) { if (MgdMustThrow(e)) throw; MgdDrop("menu order", p.Target, p, e); return true; }
        }

        static int MgdOrder(InteractionObjectPair a, InteractionObjectPair b)
        {
            bool x = MgdUnnamed(a), y = MgdUnnamed(b);
            return x == y ? 0 : x ? 1 : -1;
        }

        public class MgdOrderHook
        {
            public int OrderHook(InteractionObjectPair other)
            {
                try { return OrderOrig(other); }
                catch (Exception e)
                {
                    if (!MgdOn(e)) throw;
                    return MgdOrder((InteractionObjectPair)(object)this, other);
                }
            }
            public int OrderOrig(InteractionObjectPair other) { return 0; }
        }

        static void MgdLogClick(ScenePickArgs args, Exception e)
        {
            PatchCounters()[kMgd + 2]++;
            int had = PatchCounters()[kMgd + 1];
            try { MgdDrop("a click", GameObject.GetObject<IGameObject>(new ObjectGuid(args.mObjectId)), "a menu", e); }
            catch (ResetException) { throw; }
            catch (Exception) { }
            PatchCounters()[kMgd + 1] = had;  // nothing was saved here
        }

        // logs only: names the object and the place of an exception that the other hooks could not keep out of the click
        public class MgdClickHook
        {
            public IGameObject ClickHook(ScenePickArgs args, bool targetOnly)
            {
                try { return ClickOrig(args, targetOnly); }
                catch (Exception e)
                {
                    if (!MgdMustThrow(e)) MgdLogClick(args, e);
                    throw;  // no try or loop of its own before this: the game's Mono would lose the exception (hook-target-check RETHROW)
                }
            }
            public IGameObject ClickOrig(ScenePickArgs args, bool targetOnly) { return null; }
        }

        public class MgdAllHook
        {
            public List<InteractionObjectPair> AllHook(IActor s)
            {
                try { return AllOrig(s); }
                catch (Exception e)
                {
                    if (!MgdOn(e)) throw;
                    GameObject o = (GameObject)(object)this;
                    List<InteractionObjectPair> list = new List<InteractionObjectPair>(), own = (List<InteractionObjectPair>)sMgdList.GetValue(o);
                    if (own != null) MgdEach(o, s, own, list);
                    if (s == null) return list;
                    try { s.AddSelfObjectInteractions(o, list); }
                    catch (Exception e2) { if (MgdMustThrow(e2)) throw; MgdDrop("menu", o, "the Sim's own entries", e2); }
                    try { Sim sim = s as Sim; if (sim != null && sim.OpportunityManager != null) sim.OpportunityManager.GetAllInteractionsForTargetAndActor(sim, o, list); }
                    catch (Exception e2) { if (MgdMustThrow(e2)) throw; MgdDrop("menu", o, "the opportunity entries", e2); }
                    return list;
                }
            }
            public List<InteractionObjectPair> AllOrig(IActor s) { return null; }
        }

        public class MgdBuildHook
        {
            public List<InteractionObjectPair> BuildHook(IActor s, List<InteractionObjectPair> interactions)
            {
                try { return BuildOrig(s, interactions); }
                catch (Exception e)
                {
                    if (interactions == null || !MgdOn(e)) throw;
                    List<InteractionObjectPair> list = new List<InteractionObjectPair>();
                    MgdEach(this, s, interactions, list);
                    return list;
                }
            }
            public List<InteractionObjectPair> BuildOrig(IActor s, List<InteractionObjectPair> interactions) { return null; }
        }

        public class MgdDefsHook
        {
            public List<InteractionObjectPair> DefsHook(IActor s, List<InteractionObjectPair> interactions, params InteractionDefinition[] definitions)
            {
                int had = interactions == null ? 0 : interactions.Count;
                try { return DefsOrig(s, interactions, definitions); }
                catch (Exception e)
                {
                    if (interactions == null || definitions == null || !MgdOn(e)) throw;
                    if (interactions.Count > had) interactions.RemoveRange(had, interactions.Count - had);
                    List<InteractionObjectPair> pairs = new List<InteractionObjectPair>();
                    foreach (InteractionDefinition d in definitions)
                    {
                        try { pairs.Add(new InteractionObjectPair(d, (GameObject)(object)this)); }
                        catch (Exception e2) { if (MgdMustThrow(e2)) throw; MgdDrop("menu", this, d == null ? null : d.GetType().FullName, e2); }
                    }
                    MgdEach(this, s, pairs, interactions);
                    return interactions;
                }
            }
            public List<InteractionObjectPair> DefsOrig(IActor s, List<InteractionObjectPair> interactions, params InteractionDefinition[] definitions) { return null; }
        }

        public class MgdValidHook
        {
            public static void ValidHook(Sim s, List<InteractionObjectPair> interactions)
            {
                try { ValidOrig(s, interactions); }
                catch (Exception e)
                {
                    if (interactions == null || !MgdOn(e)) throw;
                    for (int i = interactions.Count - 1; i >= 0; i--)
                    {
                        InteractionObjectPair p = interactions[i];
                        try { if (p.CheckIfInteractionValid()) continue; }
                        catch (Exception e2) { if (MgdMustThrow(e2)) throw; MgdDrop("version test", p == null ? null : p.Target, p, e2); }
                        interactions.RemoveAt(i);
                    }
                }
            }
            public static void ValidOrig(Sim s, List<InteractionObjectPair> interactions) { }
        }

        // the test and the menu lines of one entry, on a tree of its own; null = it went well
        static Exception MgdProbe(InteractionObjectPair p, GameObjectHit hit, bool stack)
        {
            try
            {
                InteractionInstanceParameters ip = new InteractionInstanceParameters(p, Sim.ActiveActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None,
                    InteractionFlags.UserDirected, hit, null, stack);
                GreyedOutTooltipCallback tip = null;
                bool ok = IUtil.IsPass(p.InteractionDefinition.Test(ref ip, ref tip));
                if (ok || tip != null) sMgdInit(new MenuTree(), ref ip, ref tip, ok);
                return null;
            }
            catch (Exception e) { if (MgdMustThrow(e)) throw; return e; }
        }

        // the entries whose test and menu lines work
        static List<InteractionObjectPair> MgdGood(IGameObject o, GameObjectHit hit, List<InteractionObjectPair> interactions, bool stack)
        {
            List<InteractionObjectPair> good = new List<InteractionObjectPair>();
            foreach (InteractionObjectPair p in interactions)
            {
                Exception bad = MgdProbe(p, hit, stack);
                if (bad == null) good.Add(p); else MgdDrop("menu test", o, p, bad);
            }
            return good;
        }

        public class MgdPieHook
        {
            public static void PieHook(IGameObject o, UIMouseEventArgs args, GameObjectHit hit, List<InteractionObjectPair> interactions, InteractionMenuTypes type, string noKey, bool stack, GreyedOutTooltipCallback forced)
            {
                try { PieOrig(o, args, hit, interactions, type, noKey, stack, forced); }
                catch (Exception e)
                {
                    if (interactions == null || !MgdOn(e)) throw;
                    List<InteractionObjectPair> good = MgdGood(o, hit, interactions, stack);
                    // no entry is at fault (the window itself failed): nothing to leave out
                    if (good.Count == interactions.Count) { PatchCounters()[kMgd + 2]++; throw; }
                    PieOrig(o, args, hit, good, type, noKey, stack, forced);
                }
            }
            public static void PieOrig(IGameObject o, UIMouseEventArgs args, GameObjectHit hit, List<InteractionObjectPair> interactions, InteractionMenuTypes type, string noKey, bool stack, GreyedOutTooltipCallback forced) { }
        }

        // EA's ingredient scan, stack by stack, without the ones that throw
        static List<Ingredient> MgdScan(Inventory inv)
        {
            List<Ingredient> list = new List<Ingredient>();
            foreach (InventoryStack st in inv.InventoryItems.Values)
            {
                // EA's scan of one stack: by its first item, at most three that are free
                object at = StgEmpty(st) ? (object)"an empty stack" : null;
                try
                {
                    at = at ?? st.List[0];
                    Ingredient top = st.List[0].Object as Ingredient;
                    if (top == null || PlantHelper.IsSeed(top)) continue;
                    for (int i = 0, n = 0; n < 3 && i < st.List.Count; i++)
                    {
                        at = st.List[i];
                        if (st.List[i].InUse) continue;
                        list.Add(st.List[i].Object as Ingredient);
                        n++;
                    }
                }
                catch (Exception e2) { if (MgdMustThrow(e2)) throw; MgdDrop("ingredient scan", inv.Owner, at, e2); }
            }
            return list;
        }

        // shared by menuguard, emptystack and cookscanlive (StackGuard.cs)
        public class MgdScanHook
        {
            public List<Ingredient> ScanHook()
            {
                Inventory inv = (Inventory)(object)this;
                List<Ingredient> list;
                try { list = ScanOrig(); }
                catch (Exception e)
                {
                    if (MgdMustThrow(e)) throw;
                    bool swept = StgSweep(inv, "ingredient scan") > 0 && ShortcutOn("emptystack");
                    if (!swept && !MgdOn(e)) throw;
                    list = swept && !ShortcutOn("menuguard") ? ScanOrig() : MgdScan(inv);
                }
                return CslLive(inv, list);
            }
            public List<Ingredient> ScanOrig() { return null; }
        }

        static List<Ingredient> MgdUsable(List<Ingredient> all, List<IngredientData> wanted)
        {
            List<Ingredient> good = new List<Ingredient>();
            foreach (Ingredient g in all)
            {
                try { foreach (IngredientData d in wanted) if (d != null) d.IsIngredientMeOrAChildOfMe(g, null); good.Add(g); }
                catch (Exception e) { if (MgdMustThrow(e)) throw; MgdDrop("recipe price", g, g, e); }
            }
            return good;
        }

        static void MgdTrim(List<Ingredient> l, int n) { if (l != null && l.Count > n) l.RemoveRange(n, l.Count - n); }

        public class MgdCostHook
        {
            public int CostHook(List<Ingredient> sim, List<Ingredient> lot, ref List<Ingredient> fromSim, ref List<Ingredient> fromLot, out List<IngredientData> rest)
            {
                int a = fromSim == null ? 0 : fromSim.Count, b = fromLot == null ? 0 : fromLot.Count;
                try { return CostOrig(sim, lot, ref fromSim, ref fromLot, out rest); }
                catch (Exception e)
                {
                    if (!MgdOn(e)) throw;
                    Recipe r = (Recipe)(object)this;
                    MgdTrim(fromSim, a); MgdTrim(fromLot, b);
                    try
                    {
                        List<Ingredient> sim2 = MgdUsable(sim, r.IngredientsAll), lot2 = MgdUsable(lot, r.IngredientsAll);
                        if (sim2.Count + lot2.Count < sim.Count + lot.Count) return CostOrig(sim2, lot2, ref fromSim, ref fromLot, out rest);
                    }
                    catch (Exception e2) { if (MgdMustThrow(e2)) throw; e = e2; }
                    // the recipe itself is broken: EA's own answer for a dish that cannot be made
                    MgdTrim(fromSim, a); MgdTrim(fromLot, b);
                    MgdDrop("recipe price", r, "recipe '" + r.Key + "'", e);
                    rest = new List<IngredientData>();
                    return int.MinValue;
                }
            }
            public int CostOrig(List<Ingredient> sim, List<Ingredient> lot, ref List<Ingredient> fromSim, ref List<Ingredient> fromLot, out List<IngredientData> rest) { rest = null; return 0; }
        }

        // ---- mixedstackfind ----
        static bool MsfOn(Exception e)
        {
            if (e != null && MgdMustThrow(e)) return false;
            bool on = ShortcutOn("mixedstackfind");
            PatchCounters()[on ? kMsf + 1 : kMsf]++;
            return on;
        }

        // pure (rows in MenuGuardChecks.cs)
        internal static bool MsfIs(Type want, object o) { return o != null && want.IsAssignableFrom(o.GetType()); }

        // EA's search with the type test of FindAll: each item, not only the first of its stack
        static List<InventoryItem> MsfSearch(Inventory inv, Type want, ItemTestFunction test, object data, bool free, int max)
        {
            List<InventoryItem> got = new List<InventoryItem>();
            foreach (InventoryStack st in inv.InventoryItems.Values)
            {
                if (st == null || st.List == null) continue;
                foreach (InventoryItem i in st.List)
                {
                    if (i == null || !MsfIs(want, i.Object) || free && i.InUse || test != null && !test(i.Object, data)) continue;
                    got.Add(i);
                    if (got.Count >= max) return got;
                }
            }
            return got;
        }

        public class MsfFindHook
        {
            public InventoryItem FindHook(Type want, ItemTestFunction test, object data, bool free)
            {
                InventoryItem r;
                try { r = FindOrig(want, test, data, free); }
                catch (Exception e)
                {
                    if (!MsfOn(e)) throw;
                    List<InventoryItem> l = MsfSearch((Inventory)(object)this, want, test, data, free, 1);
                    return l.Count > 0 ? l[0] : null;
                }
                if (r == null || want == null || MsfIs(want, r.Object) || !MsfOn(null)) return r;
                List<InventoryItem> again = MsfSearch((Inventory)(object)this, want, test, data, free, 1);
                return again.Count > 0 ? again[0] : null;
            }
            public InventoryItem FindOrig(Type want, ItemTestFunction test, object data, bool free) { return null; }
        }

        public class MsfListHook
        {
            public List<InventoryItem> ListHook(Type want, ItemTestFunction test, object data, int max)
            {
                List<InventoryItem> r;
                try { r = ListOrig(want, test, data, max); }
                catch (Exception e)
                {
                    if (!MsfOn(e)) throw;
                    return MsfSearch((Inventory)(object)this, want, test, data, true, max);
                }
                if (r == null || want == null) return r;
                foreach (InventoryItem i in r) if (!MsfIs(want, i.Object)) return MsfOn(null) ? MsfSearch((Inventory)(object)this, want, test, data, true, max) : r;
                return r;
            }
            public List<InventoryItem> ListOrig(Type want, ItemTestFunction test, object data, int max) { return null; }
        }

        public class MsfHasHook
        {
            public bool HasHook(Type want, bool free, int number, ItemTestFunction test, object data)
            {
                try { return HasOrig(want, free, number, test, data); }
                catch (Exception e)
                {
                    if (!MsfOn(e)) throw;
                    return number <= 0 || MsfSearch((Inventory)(object)this, want, test, data, free, number).Count >= number;
                }
            }
            public bool HasOrig(Type want, bool free, int number, ItemTestFunction test, object data) { return false; }
        }
    }
}

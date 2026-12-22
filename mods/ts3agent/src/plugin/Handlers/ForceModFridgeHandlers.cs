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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // modfridge_force {op}: docs/8000 "A mod that reads the ingredient scan". A fridge entry written for this test reads Key of everything that EA's
    // Recipe.GetCookableIngredients hands out, without asking for empty entries, as a mod may; then EA's own clicks on the fridge (OnPick).
    //   setup:   the active Sim gets identified special seeds in one stack, one Ingredient among them destroyed below the first (EA then does not
    //            find it, so it stays listed). The game disposes of it after this step, so op trigger is a step of its own.
    //   trigger: clicks with (controls) unknown seeds of several kinds in one stack, and the same ones identified; then (states that hand out an
    //            empty entry) the destroyed seed first with a Money Tree or Death Flower seed behind it, and a fruit with an entry whose object is
    //            gone behind it. The second one is made by hand: EA's repair at load takes it out. EA's own fire pit list is asked in each state too.
    //   read:    BROKEN = both states give no menu; FIXED = every menu is there with all entries; PARTLY = between; UNEXPECTED = a control failed.
    //   undo:    all items made here are taken out by hand.
    public static partial class Handlers
    {
        static void RegisterForceModFridge() { Dispatcher.Register("modfridge_force", MffRun); }

        [DoesntRequireTuning]
        class MffReadDef : ImmediateInteractionDefinition<Sim, GameObject, WmgModAct>
        {
            protected override bool Test(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                int named = 0;
                foreach (Ingredient i in Recipe.GetCookableIngredients(a.Inventory)) if (i.Key != "") named++;
                return named >= 0;
            }
            protected override string GetInteractionName(Sim a, GameObject target, InteractionObjectPair iop) { return "modfridge test"; }
        }

        delegate List<Ingredient> MffRoastFn(Inventory inventory);
        static readonly List<IGameObject> sMffMade = new List<IGameObject>();
        static readonly FieldInfo sMffOrder = typeof(Sims3.Gameplay.Utilities.ListSorted<InventoryItem>).GetField("mList", kWmgAll);
        static Sim sMffSim;
        static Sims3.Gameplay.Objects.Appliances.Fridge sMffFridge;
        static MffRoastFn sMffRoast;
        static IGameObject sMffDead;
        static uint sMffKey, sMffHandKey;
        static int sMffBroken, sMffShort, sMffControls;
        static bool sMffDone;
        static string sMffText;

        // special seeds of several kinds in one stack, unknown, as picked up
        static uint MffSeeds()
        {
            Inventory inv = sMffSim.Inventory;
            uint key = 0;
            foreach (string fruit in new string[] { "Lifefruit", "Flame Fruit", "Steak", "Egg" })
            {
                IngredientData d;
                if (IngredientData.NameToDataMap.TryGetValue(fruit, out d)) MffAdd(Ingredient.Create(d, Quality.Perfect, true, PlayerDisclosure.Concealed), ref key);
            }
            foreach (PlantableNonIngredientData n in PlantableNonIngredientData.GetSeeds(PlantRarity.Special)) MffAdd(PlantableNonIngredient.Create(n, Quality.Neutral, true, PlayerDisclosure.Concealed), ref key);
            if (key == 0 || inv.InventoryItems[key].List.Count < 3) throw new McpException("modfridge_force: no stack of special seeds");
            return key;
        }

        static void MffAdd(IGameObject o, ref uint key)
        {
            if (o == null) return;
            sMffMade.Add(o);
            if (key == 0) key = sMffSim.Inventory.CreateNewStack(o);
            else if (!sMffSim.Inventory.TryToAddToStack(o, key)) o.Destroy();  // the undo skips it
        }

        static void MffKnow(uint key)
        {
            foreach (InventoryItem i in sMffSim.Inventory.InventoryItems[key].List) if (i.Object != null && i.Object.Plantable != null) i.Object.Plantable.PlayerKnowledgeOfPlantableType = PlayerDisclosure.Exposed;
        }

        static void MffTake(Predicate<IGameObject> which)
        {
            List<IGameObject> got = new List<IGameObject>();
            if (sMffSim != null && !sMffSim.HasBeenDestroyed && sMffSim.Inventory != null) SssTake(sMffSim.Inventory, which, got);
            foreach (IGameObject o in sMffMade) if (which(o) && !o.HasBeenDestroyed) o.Destroy();
        }

        static void MffSetup()
        {
            sMffSim = Sim.ActiveActor;
            if (sMffSim == null || sMffSim.Inventory == null) throw new McpException("modfridge_force: no active Sim");
            if (sMffOrder == null) throw new McpException("modfridge_force: ListSorted.mList not found");
            foreach (Sims3.Gameplay.Objects.Appliances.Fridge f in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Appliances.Fridge>())
                if (f.InWorld && f.LotCurrent != null && (sMffFridge == null || f.LotCurrent == sMffSim.LotHome)) sMffFridge = f;
            if (sMffFridge == null) throw new McpException("modfridge_force: no fridge in the world");
            Type roast = typeof(Sims3.Gameplay.Objects.Environment.FirePit.Roast);
            object def = roast.GetField("Singleton", kWmgAll).GetValue(null);
            MethodInfo m = def.GetType().GetMethod("GetRoastableIngredients", kWmgAll);
            if (m != null) sMffRoast = (MffRoastFn)Delegate.CreateDelegate(typeof(MffRoastFn), def, m);  // bind-ok: EA's concrete method
            sMffKey = MffSeeds();
            MffKnow(sMffKey);
            Sims3.Gameplay.Utilities.ListSorted<InventoryItem> l = sMffSim.Inventory.InventoryItems[sMffKey].List;
            for (int i = 1; i < l.Count && sMffDead == null; i++) if (l[i].Object is Ingredient && l[i].Object.GetType() != l[0].Object.GetType()) sMffDead = l[i].Object;
            if (sMffDead == null) throw new McpException("modfridge_force: no second kind of Ingredient below the first seed");
            sMffDead.Destroy();
        }

        // one click with the mod-like entry in the fridge's list; bad: a state that hands out an empty entry
        static void MffClick(string name, int want, bool bad)
        {
            List<InteractionObjectPair> tags = new List<InteractionObjectPair>();
            Exception ex;
            int empty = 0, dead = 0, all = 0;
            string roast = "";
            foreach (Ingredient g in Recipe.GetCookableIngredients(sMffSim.Inventory)) { all++; if (g == null) empty++; else if (g.HasBeenDestroyed) dead++; }
            if (sMffRoast != null) roast = WmgThrows(delegate { sMffRoast(sMffSim.Inventory); }) ? ", EA's fire pit list throws" : ", EA's fire pit list ok";
            SfpClickOf(delegate { sMffFridge.OnPick((Sims3.UI.UIMouseEventArgs)Sims3.UI.UIMouseEventArgs.Create(), new GameObjectHit(GameObjectHitType.Object)); }, tags, out ex);
            bool none = ex != null || tags.Count == 0;
            if (none || tags.Count != want) { if (!bad) sMffControls++; else if (none) sMffBroken++; else sMffShort++; }
            sMffText += (sMffText.Length > 0 ? "; " : "") + name + ": " + (none ? "no menu" + (ex == null ? "" : " (" + ex.GetType().Name + ")") : tags.Count + " of " + want) + ", scan " + all + " with " + empty + " empty and " + dead + " destroyed" + roast;
        }

        static void MffTrigger(Dictionary<string, object> r)
        {
            Inventory inv = sMffSim.Inventory;
            if (sMffDead == null || !inv.InventoryItems.ContainsKey(sMffKey)) throw new McpException("modfridge_force: the stack is gone");
            if (!sMffDead.HasBeenDestroyed) throw new McpException("modfridge_force: the destroyed seed is still there, not yet disposed of");
            sMffText = ""; sMffBroken = sMffShort = sMffControls = 0;
            List<InteractionObjectPair> list = sMffFridge.Interactions, tags = new List<InteractionObjectPair>();
            list.Insert(0, new InteractionObjectPair(new MffReadDef(), sMffFridge));
            try
            {
                Exception ex;
                SfpClickOf(delegate { sMffFridge.OnPick((Sims3.UI.UIMouseEventArgs)Sims3.UI.UIMouseEventArgs.Create(), new GameObjectHit(GameObjectHitType.Object)); }, tags, out ex);
                int want = tags.Count;
                bool shown = false;
                foreach (InteractionObjectPair p in tags) shown |= p.InteractionDefinition is MffReadDef;
                if (ex != null || !shown) throw new McpException("modfridge_force: the test entry does not show on a healthy fridge" + (ex == null ? "" : ": " + SfpStack(ex)));

                int from = sMffMade.Count;
                uint fresh = MffSeeds();
                MffClick("control, unknown seeds of several kinds", want, false);
                MffKnow(fresh);
                MffClick("control, the same identified in one stack", want, false);
                List<IGameObject> own = sMffMade.GetRange(from, sMffMade.Count - from);
                MffTake(delegate (IGameObject o) { return own.Contains(o); });

                // the seeds above the destroyed one go, as when they are planted or sold; then a Money Tree or Death Flower seed must be among the next two
                InventoryStack st = inv.InventoryItems[sMffKey];
                bool listed = false;
                foreach (InventoryItem i in st.List) listed |= i.Object == sMffDead;
                r["destroyed seed still listed"] = listed;  // false: another switch or fix took it out; then it is put back by hand
                if (!listed) st.AddItem(new InventoryItem(sMffDead, sMffKey));
                List<InventoryItem> order = (List<InventoryItem>)sMffOrder.GetValue(st.List);
                int at = -1, other = -1;
                for (int i = 0; i < order.Count; i++) { if (order[i].Object == sMffDead) at = i; else if (!(order[i].Object is Ingredient)) other = i; }
                if (other < 0) throw new McpException("modfridge_force: no Money Tree or Death Flower seed in the stack");
                InventoryItem gone = order[at], tree = order[other];
                r["order set by hand"] = !(at < other && other - at <= 2);
                List<InventoryItem> rest = new List<InventoryItem>(order);
                rest.Remove(gone); rest.Remove(tree);
                order.Clear(); order.Add(gone); order.Add(tree);
                st.List.Count = order.Count;
                foreach (InventoryItem i in rest) { i.Object.Destroy(); }
                MffClick("destroyed seed first, a seed that is no Ingredient behind", want, true);
                MffTake(delegate (IGameObject o) { return o == sMffDead || o == tree.Object; });

                IGameObject apple = Ingredient.Create(IngredientData.NameToDataMap["Apple"], Quality.Neutral, false, PlayerDisclosure.Exposed);
                sMffMade.Add(apple);
                sMffHandKey = inv.CreateNewStack(apple);
                Sims3.Gameplay.Utilities.ListSorted<InventoryItem> hand = inv.InventoryItems[sMffHandKey].List;
                ((List<InventoryItem>)sMffOrder.GetValue(hand)).Add(new InventoryItem(null, sMffHandKey));
                hand.Count++;
                try { MffClick("fruit first, an entry without its object behind (by hand)", want, true); }
                finally { hand.RemoveAt(hand.Count - 1); }
                sMffDone = true;
            }
            finally { list.RemoveAt(0); }
        }

        static object MffRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { MffUndo(); MffSetup(); return r; }
            if (op == "undo") { r["undone"] = sMffSim != null; MffUndo(); return r; }
            if (sMffSim == null) throw new McpException("modfridge_force: run op setup first");
            if (op == "trigger") { MffTrigger(r); return r; }
            if (op != "read") throw new McpException("modfridge_force: op setup|trigger|read|undo");
            if (!sMffDone) throw new McpException("modfridge_force: run op trigger before read");
            string on = "", off = "";
            foreach (string sw in kWmgSwitch) { if (ModOn(sw) == true) on += (on.Length > 0 ? "+" : "") + sw; else off += (off.Length > 0 ? "+" : "") + sw; }
            string verdict = sMffControls > 0 ? "UNEXPECTED" : sMffBroken == 2 ? "BROKEN" : sMffBroken + sMffShort == 0 ? "FIXED" : "PARTLY";
            string line = "modfridge force (on: " + (on.Length > 0 ? on : "none") + "; off: " + (off.Length > 0 ? off : "none") + "): " + sMffText + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line;
            return r;
        }

        static void MffUndo()
        {
            MffTake(delegate (IGameObject o) { return sMffMade.Contains(o); });
            sMffMade.Clear();
            sMffSim = null; sMffFridge = null; sMffDead = null; sMffRoast = null; sMffKey = sMffHandKey = 0; sMffText = null; sMffDone = false;
        }
    }
}

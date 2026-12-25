using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // The set-up of stacksplit_force (docs/8000); ops and verdict: WmgRun in ForceMenuGuardHandlers.cs. As a player with the Garden Station:
    //   setup    the menus before the seeds
    //   trigger  unknown special seeds of all plants that are no ingredient and of two that are, in one stack; EA's own DoIdentifySeeds; how many can EA still find?
    //            A second Sim's stack is broken by hand as an old save has it, then EA's load repair runs on it.
    //            Clicks. Then two seeds are sold as the window does it: one that EA cannot find, and those above it.
    //   read     (one step later) destroyed entries, the ingredient scan, clicks, and the test the Store's teppanyaki grill makes in its menu
    public static partial class Handlers
    {
        static int sWspLost, sWspOldLost, sWspGone;
        static string sWspWhat;
        static readonly List<IGameObject> sWspSold = new List<IGameObject>();

        // GardenStation.IdentifySeeds.DoIdentifySeeds for this Sim, without the station: it reads only the Sim's inventory
        static void WspIdentify(Sim sim)
        {
            Type t = typeof(GardenStation).GetNestedType("IdentifySeeds", kWmgAll);
            InteractionInstance inst = (InteractionInstance)Activator.CreateInstance(t, true);
            inst.InstanceActor = sim;
            ((InteractionInstance<Sim, GardenStation>)inst).Actor = sim;
            ((WmgVoidFn)WmgFn(typeof(WmgVoidFn), inst, t, "DoIdentifySeeds"))();
        }

        static List<IGameObject> WspStack(Inventory inv)
        {
            List<IGameObject> l = new List<IGameObject>();
            foreach (string fruit in new string[] { "Lifefruit", "Flame Fruit" }) l.Add(WohSeed(fruit, Quality.Neutral));
            foreach (PlantableNonIngredientData n in PlantableNonIngredientData.GetSeeds(PlantRarity.Special))
            {
                IGameObject o = PlantableNonIngredient.Create(n, Quality.Neutral, true, PlayerDisclosure.Concealed);
                if (o != null) { sWmgSeeds.Add(o); l.Add(o); }
            }
            uint key = inv.CreateNewStack(l[0]);
            for (int i = 1; i < l.Count; i++) if (!inv.TryToAddToStack(l[i], key)) throw new McpException("stacksplit_force: special seeds did not stack");
            return l;
        }

        // living ones that EA does not find although they are in the inventory; gone counts those that are in no inventory at all
        static int WspLost(Inventory inv, List<IGameObject> l)
        {
            int n = 0;
            foreach (IGameObject o in l)
            {
                if (o.HasBeenDestroyed || sWspSold.Contains(o)) continue;
                if (WohListed(inv, o) != 1) sWspGone++;
                else if (inv.GetStackNumber(o) == 0) n++;
            }
            return n;
        }

        static void WspTrigger()
        {
            sWspSold.Clear();
            sWspGone = 0;
            Inventory inv = sWmgSim.Inventory, old = WohFridge();
            List<IGameObject> l = WspStack(inv);
            // seedidrestack (docs/2174) repairs the same stack after the same EA method: off for the call
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            bool had = false, was = false;
            if (sw != null) { had = sw.TryGetValue("seedidrestack", out was); sw["seedidrestack"] = false; Util.SwitchesChanged(); }
            try { WspIdentify(sWmgSim); }
            finally { if (had) sw["seedidrestack"] = was; else if (sw != null) sw.Remove("seedidrestack"); Util.SwitchesChanged(); }
            sWspLost = WspLost(inv, l);
            // an old save: the seeds of a stack in another inventory became known without leaving it
            List<IGameObject> l2 = new List<IGameObject>();
            uint key = 0;
            foreach (string fruit in new string[] { "Lifefruit", "Flame Fruit", "Steak" })
            {
                IGameObject o = WohSeed(fruit, Quality.Neutral);
                if (key == 0) key = old.CreateNewStack(o); else old.TryToAddToStack(o, key);
                l2.Add(o);
            }
            foreach (IGameObject o in l2) o.Plantable.PlayerKnowledgeOfPlantableType = PlayerDisclosure.Exposed;
            ((WmgVoidFn)WmgFn(typeof(WmgVoidFn), old, typeof(Inventory), "MakeChildrenParentConsistent"))();
            sWspOldLost = WspLost(old, l2);
            WohLook();
            // sold in the window: the answer of the removal is ignored, the item is destroyed (InventoryPanel.OnDragToSellWinDragDrop)
            IGameObject lost = null;
            foreach (IGameObject o in l) if (o is Ingredient && inv.GetStackNumber(o) == 0) lost = o;
            if (lost == null) lost = l[1];
            WspSell(inv, lost);
            sWspWhat = SssName(lost);
        }

        static void WspSell(Inventory inv, IGameObject o)
        {
            SssModel(inv).TryRemoveObjectFromInventory(o.ObjectId, false);
            sWspSold.Add(o);
            o.Destroy();
        }

        // one step later: the seeds above the destroyed one are sold too, then the scan and the menus
        static string WspRead(out bool bug)
        {
            Inventory inv = sWmgSim.Inventory;
            IGameObject lost = sWspSold.Count > 0 ? sWspSold[0] : null;
            foreach (InventoryStack st in new List<InventoryStack>(inv.InventoryItems.Values))
            {
                bool has = false;
                if (st != null && st.List != null) foreach (InventoryItem i in st.List) has |= i.Object == lost;
                while (has && st.List.Count > 1 && st.List[0].Object != lost) { int n = st.List.Count; WspSell(inv, st.List[0].Object); if (st.List.Count == n) break; }
            }
            int dead = 0, none = 0;
            foreach (InventoryStack st in inv.InventoryItems.Values) if (st != null && st.List != null) foreach (InventoryItem i in st.List) if (i.Object == null || i.Object.HasBeenDestroyed) dead++;
            foreach (Ingredient g in Recipe.GetCookableIngredients(inv)) if (g == null || g.HasBeenDestroyed) none++;
            WohLook();
            string grill = WspGrill();
            bug = sWspLost + sWspOldLost + sWspGone + dead + none > 0 || grill == "throws";
            return "seeds identified: " + sWspLost + " that EA cannot find; after the load repair of an old save: " + sWspOldLost + "; in no inventory " + sWspGone + "; after selling " + sWspWhat + ": DEAD " + dead
                + ", dead entries in the ingredient scan " + none + ", test in the Store grill's menu " + grill + "; " + WohMenus();
        }

        // TeppanyakiGrill.FindAllIngredients, which its AddInteractions and its Test call for each dish; no grill is needed in the world
        static string WspGrill()
        {
            try
            {
                object grill = Activator.CreateInstance(typeof(TeppanyakiGrill), true);
                WspFindFn find = (WspFindFn)WmgFn(typeof(WspFindFn), grill, typeof(TeppanyakiGrill), "FindAllIngredients");
                int n = 0;
                foreach (Recipe r in Recipe.Recipes) if (r.IngredientsAll.Count > 0) { find(sWmgSim, r); n++; }
                return n > 0 ? "ok" : "not tried";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SfpLog("stacksplit force: the Store grill's test threw: " + SfpStack(e)); return e is NullReferenceException ? "throws" : "not tried"; }
        }
        delegate bool WspFindFn(Sim sim, Recipe recipe);
    }
}

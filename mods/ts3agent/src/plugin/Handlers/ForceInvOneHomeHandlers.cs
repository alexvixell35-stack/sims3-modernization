using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // The set-ups of dragrefused_force and onelist_force (docs/8000); ops and verdict: WmgRun in ForceMenuGuardHandlers.cs.
    // dragrefused_force goes the way of a player to each broken state, in the calls of InventoryPanel's drag end:
    //   PARENT  a stack is dragged to the open fridge, a Sim reserves one item of it meanwhile, the stack is dropped
    //   DOUBLE  the same once more, after one more seed went onto the stack
    //   DEAD    one of the seeds is sold from the fridge; LOST = the living ones under it (seen one step later, in op read)
    //   HAND    a part of a stack is dropped (EA's own DoPartialDrop) with one of its items reserved: the hand stays full, seeds are gone
    // After each state the fridge and the other objects of the probe are clicked with EA's OnPick.
    public static partial class Handlers
    {
        static int[] sWohClick;     // menu lines before the seeds, by SfpFind number
        static int sWohClicks, sWohNoMenu, sWohParent, sWohTwice, sWohHand, sWohGone;
        static string sWohPart;

        static Inventory WohFridge() { return sWmgSim.Household.SharedFridgeInventory.Inventory; }
        static string WohMenus() { return sWohClicks + " clicks, " + sWohNoMenu + " without a menu"; }

        static void WohLook()
        {
            for (int i = 0; i < sWohClick.Length; i++)
            {
                GameObject o = sWohClick[i] <= 0 ? null : SfpFind(i);  // only what had a menu before
                if (o == null) continue;
                Exception e;
                sWohClicks++;
                if (SfpClick(o, out e) > 0) continue;
                sWohNoMenu++;
                SfpLog("dragrefused force: click on the " + kSfpNames[i] + ": no menu" + (e == null ? "" : ", " + SfpStack(e)));
            }
        }

        static IGameObject WohSeed(string fruit, Quality q)
        {
            IGameObject o = Ingredient.Create(IngredientData.NameToDataMap[fruit], q, true, PlayerDisclosure.Concealed);
            if (o == null) throw new McpException("no seed of " + fruit);
            sWmgSeeds.Add(o);
            return o;
        }

        // unknown special seeds of three plants in one new stack
        static uint WohStack(Inventory inv, int n)
        {
            string[] fruit = { "Lifefruit", "Flame Fruit", "Steak" };
            uint key = 0;
            for (int i = 0; i < n; i++)
            {
                IGameObject o = WohSeed(fruit[i % 3], Quality.Neutral);
                if (key == 0) key = inv.CreateNewStack(o);
                else if (!inv.TryToAddToStack(o, key)) throw new McpException("special seeds did not stack");
            }
            return key;
        }

        static IInventoryItemStack WohUi(Inventory inv, uint key)
        {
            foreach (IInventoryItemStack s in SssModel(inv).InventoryItems) if (s.StackId == key) return s;
            throw new McpException("the inventory window has no such stack");
        }

        static int WohListed(Inventory inv, IGameObject o)
        {
            int n = 0;
            foreach (InventoryStack st in inv.InventoryItems.Values) if (st != null && st.List != null) foreach (InventoryItem i in st.List) if (i != null && i.Object == o) n++;
            return n;
        }

        // InventoryPanel.OnItemGridDragEnd with a stack; the reservation is what a Sim's next interaction does (Inventory.SetInUse)
        static void WohDrag(Inventory from, uint key, Inventory to)
        {
            IInventoryItemStack st = WohUi(from, key);
            List<ObjectGuid> hand = st.StackObjects;
            IGameObject reserved = GameObject.GetObject<IGameObject>(hand[hand.Count - 1]);
            from.SetInUse(reserved);
            bool ok = SssModel(from).TryRemoveStackFromInventory(st);
            ok &= SssModel(to).TryInsertNewStackAt(hand, 0, false);
            from.SetNotInUse(reserved);
        }

        static void WohCount(Inventory sim, Inventory fridge)
        {
            foreach (IGameObject o in sWmgSeeds)
            {
                int a = WohListed(sim, o), b = WohListed(fridge, o);
                if (a > 0 && b > 0) sWohParent++;
                if (a > 1 || b > 1) sWohTwice++;
            }
        }

        // DoPartialDrop of the real inventory window: two of four held seeds, the second one reserved
        static void WohHand(Inventory sim, Inventory fridge)
        {
            try { WohHandDo(sim, fridge); }
            catch (ResetException) { throw; }
            catch (Exception e) { sWohPart = "part of a stack: threw " + SfpStack(e); SfpLog("dragrefused force: " + sWohPart); }
        }

        // the inventory window is drawn again, as after every change of the inventory; with a dead first item in it
        static string WohRedraw()
        {
            Type t = typeof(IInventory).Assembly.GetType("Sims3.UI.Hud.InventoryPanel");
            object panel = t.GetField("sInstance", kWmgAll).GetValue(null);
            if (panel == null) return "no window";
            try { ((WohDrawFn)WmgFn(typeof(WohDrawFn), panel, t, "RepopulateInventory"))(SssModel(sWmgSim.Inventory)); return "ok"; }
            catch (ResetException) { throw; }
            catch (Exception e) { SfpLog("dragrefused force: the inventory window threw: " + SfpStack(e)); return "throws " + e.GetType().Name; }
        }
        delegate void WohDrawFn(IInventory inventory);

        static void WohHandDo(Inventory sim, Inventory fridge)
        {
            Type t = typeof(IInventory).Assembly.GetType("Sims3.UI.Hud.InventoryPanel");
            object panel = t.GetField("sInstance", kWmgAll).GetValue(null);
            SceneMgrWindow scene = UIManager.GetSceneWindow();
            if (panel == null || scene == null) { sWohPart = "part of a stack not tried (no inventory window)"; return; }
            uint key = WohStack(sim, 4);
            IInventoryItemStack st = WohUi(sim, key);
            List<ObjectGuid> all = st.StackObjects;
            if (!scene.TryAttachToHandTool(all)) { sWohPart = "part of a stack not tried (the hand did not take it)"; return; }
            FieldInfo f = t.GetField("mDragInfo", kWmgAll);
            object info = Activator.CreateInstance(f.FieldType, true);
            IGameObject reserved = GameObject.GetObject<IGameObject>(all[1]);
            try
            {
                WmgSet(info, f.FieldType, "mDragOriginatingInventory", SssModel(sim));
                WmgSet(info, f.FieldType, "mDragOriginStack", st);
                WmgSet(info, f.FieldType, "mbDragOriginIsStack", true);
                WmgSet(info, f.FieldType, "mDragDestinationInventory", SssModel(fridge));
                WmgSet(info, f.FieldType, "mbDragDestinationInsert", true);
                f.SetValue(panel, info);
                t.GetMethod("UnregisterInventoryEvents", kWmgAll).Invoke(panel, new object[] { SssModel(sim) });  // not hooked; EA's drag end does this first
                sim.SetInUse(reserved);
                Delegate drop = WmgFn(typeof(WohDropFn), panel, t, "DoPartialDrop");
                ((WohDropFn)drop)(2, SssModel(sim), (ItemGrid)WmgGet(panel, t, "mPrimaryItemGrid"));
                sWohHand = scene.DraggedObjectsCount;
                foreach (ObjectGuid g in all) { IGameObject o = GameObject.GetObject<IGameObject>(g); if (o == null || !o.InInventory) sWohGone++; }
                sWohPart = "2 of 4 dropped: " + sWohHand + " left in the hand, " + sWohGone + " in no inventory";
            }
            finally
            {
                f.SetValue(panel, null);
                scene.ConsumeDraggedObjects(null, true);
                typeof(SceneMgrWindow).GetMethod("UnregisterLiveDragEvents", kWmgAll).Invoke(scene, null);  // not hooked
                sim.SetNotInUse(reserved);
            }
        }
        delegate void WohDropFn(int count, IInventory inventory, ItemGrid grid);

        static void WohSetup()
        {
            sWmgSim = Sim.ActiveActor;
            if (sWmgSim == null || sWmgSim.Inventory == null || sWmgSim.LotHome == null || sWmgSim.Household.SharedFridgeInventory == null) throw new McpException("no active Sim with a home and a fridge inventory");
            sSfpSim = sWmgSim;
            sWohClick = new int[8];
            sWohClicks = sWohNoMenu = sWohParent = sWohTwice = sWohHand = sWohGone = 0;
            sWohPart = "";
            for (int i = 0; i < 8; i++) { Exception e; GameObject o = SfpFind(i); sWohClick[i] = o == null ? 0 : SfpClick(o, out e); }
            // A Sim who cannot reach the fridge gets no menu from it. The clicks are only an extra (WohLook leaves such an object out):
            // the drags and the verdict read the inventories.
            if (sWohClick[0] <= 0) SfpLog("dragrefused force: the fridge has no menu even without the seeds, so it is not clicked");
        }

        static void WohDragTrigger()
        {
            Inventory sim = sWmgSim.Inventory, fridge = WohFridge();
            uint key = WohStack(sim, 5);
            WohDrag(sim, key, fridge);
            WohCount(sim, fridge);
            WohLook();
            // one more seed, better than the others: it becomes the first of the stack, and EA looks at the first one only
            IGameObject more = WohSeed("Lifefruit", Quality.Perfect);
            if (!sim.TryToAddToStack(more, key)) throw new McpException("dragrefused_force: the sixth seed did not stack");
            WohDrag(sim, key, fridge);
            WohCount(sim, fridge);
            WohLook();
            WohHand(sim, fridge);
            // sold from the fridge window: TryRemoveObjectFromInventory, then Destroy. Last in this step: EA's window asks the catalogue product of
            // each stack's first item (HudModel.GetIsShareableFromObjectGuid, no null test), and an item destroyed in the same step has none any
            // more but is still found (run r22-m4). In play the item is disposed of before the window is drawn again; op read checks that.
            IGameObject sold = sim.InventoryItems[key].List[0].Object;
            if (SssModel(fridge).TryRemoveObjectFromInventory(sold.ObjectId)) sold.Destroy();
            sWmgBug = true;  // op read decides
        }

        static string WohDragRead(out bool bug)
        {
            int dead = 0, lost = 0, scan = 0;
            foreach (InventoryStack st in sWmgSim.Inventory.InventoryItems.Values)
            {
                if (st == null || st.List == null || st.List.Count == 0) continue;
                IGameObject top = st.List[0].Object;
                foreach (InventoryItem i in st.List)
                    if (i.Object == null || i.Object.HasBeenDestroyed) dead++;
                    else if (top == null || top.HasBeenDestroyed) lost++;
            }
            WohLook();
            foreach (Ingredient g in Recipe.GetCookableIngredients(sWmgSim.Inventory)) if (g == null || g.HasBeenDestroyed) scan++;
            bug = sWohParent + sWohTwice + dead + lost + sWohHand + sWohGone > 0;
            return "PARENT " + sWohParent + ", DOUBLE " + sWohTwice + ", then in the Sim's own inventory DEAD " + dead + ", LOST " + lost + ", dead entries in the ingredient scan " + scan + "; " + sWohPart + "; window drawn again: " + WohRedraw() + "; " + WohMenus();
        }

        // three doubled seeds; then EA's repair at load on both inventories
        static void WohListTrigger()
        {
            Inventory sim = sWmgSim.Inventory, fridge = WohFridge();
            IGameObject a = WohSeed("Lifefruit", Quality.Neutral), b = WohSeed("Flame Fruit", Quality.Neutral), c = WohSeed("Steak", Quality.Neutral);
            // 1. added to the fridge without being taken out of the Sim's inventory
            sim.CreateNewStack(a);
            fridge.TryToAdd(a);
            // 2. as a refused drag leaves it: in both, the item names the fridge. 3. twice in the Sim's inventory
            sim.CreateNewStack(b); WohEntry(fridge, b, 0xFFFFFFF2u); b.ItemComp.InventoryParent = fridge;
            sim.CreateNewStack(c); WohEntry(sim, c, 0xFFFFFFF3u);
            foreach (Inventory inv in new Inventory[] { sim, fridge }) ((WmgVoidFn)WmgFn(typeof(WmgVoidFn), inv, typeof(Inventory), "MakeChildrenParentConsistent"))();
            int bad = 0;
            string s = "";
            foreach (IGameObject o in new IGameObject[] { a, b, c })
            {
                int here = WohListed(sim, o), there = WohListed(fridge, o);
                bool ok = here + there == 1 && !o.HasBeenDestroyed && o.InInventory && o.ItemComp.InventoryParent == (here == 1 ? sim : fridge);
                if (!ok) bad++;
                s += (s.Length > 0 ? ", " : "") + "Sim " + here + " fridge " + there + (ok ? "" : " wrong");
            }
            sWmgBug = bad > 0;
            sWmgWhat = "after EA's load repair the entries of three doubled seeds are: " + s;
        }

        static void WohEntry(Inventory inv, IGameObject o, uint key)
        {
            InventoryStack st = new InventoryStack();
            st.AddItem(new InventoryItem(o, key));
            inv.InventoryItems[key] = st;
        }

        // Takes the entries of these items, and every destroyed one, out of an inventory by hand, whatever state it is in; the living go to got.
        // The stack leaves the inventory before its list is empty and the item forgets its inventory: EA's Destroy looks for the item in
        // InventoryParent and reads the first item of every stack there (the exception in run r22-m2 came from this step's own cleaning).
        static void SssTake(Inventory inv, Predicate<IGameObject> mine, List<IGameObject> got)
        {
            foreach (uint key in new List<uint>(inv.InventoryItems.Keys))
            {
                InventoryStack st = inv.InventoryItems[key];
                List<IGameObject> live = new List<IGameObject>();
                int left = 0;
                bool cut = st == null || st.List == null || st.List.Count == 0;
                if (!cut)
                    foreach (InventoryItem i in st.List)
                    {
                        IGameObject o = i == null ? null : i.Object;
                        if (o == null || o.HasBeenDestroyed) cut = true;
                        else if (mine(o)) { cut = true; live.Add(o); }
                        else left++;
                    }
                if (!cut) continue;
                if (left == 0) inv.InventoryItems.Remove(key);
                else for (int n = st.List.Count - 1; n >= 0; n--)
                {
                    IGameObject o = st.List[n] == null ? null : st.List[n].Object;
                    if (o == null || o.HasBeenDestroyed || mine(o)) st.List.RemoveAt(n);
                }
                foreach (IGameObject o in live)
                {
                    if (!got.Contains(o)) got.Add(o);
                    if (o.ItemComp == null) continue;
                    if (o.ItemComp.InventoryParent != null) inv.UpdateBuffCounters(o.ItemComp.InventoryBuffs, o.ItemComp.Reaction, -1, o);
                    o.ItemComp.InventoryParent = null;
                }
                if (inv.EventCallback != null) inv.EventCallback(key, left == 0 ? InventoryEvent.kStackDeleted : InventoryEvent.kStackRemovedFrom, null);
            }
        }
    }
}

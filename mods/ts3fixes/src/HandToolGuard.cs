using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // handtoolguard (kHandToolGuard, docs/2083). Report 2026-12-26: a canopic jar put on a shelf out of the family inventory stays listed there,
    // greyed out, and from then on clicks on inventory items do nothing.
    //
    // World.OnHandTool*Callback are listener chains. LotManager's listener comes first and runs the held object's own code (about 320
    // overrides of GameObject.OnHandTool*); SceneMgrWindow's comes later and takes the object off its "in hand" list. When the object's
    // code throws, the later listeners never run: the list keeps the object, Buy mode never ends the drag (so the item is not taken out
    // of the inventory), and InventoryPanel ignores clicks for as long as that list is not empty.
    //
    // The relic's own mistake: placing (or lifting) a relic where a whole set stands calls CollectableRelic.StopBroadcasterInRoom, which
    // reads BroadcastingObject.LotCurrent of every entry of a saved static list. Lot clean-up (Lot.mReactions, each disposed) sets that
    // object to null and leaves the entry; HasBroadcasterInRoom checks for it, StopBroadcasterInRoom does not.
    //
    // Fix: dead entries leave the relic list before EA's loop, and an exception of a held object's code ends in LotManager's listener, so
    // the listeners after it always run. The same cut-off exists in two more places, guarded the same way: an item's own code when it goes
    // into or out of an inventory (ItemComponent.TriggerOn..InventoryEvent: Inventory then tells no window about the change, and Buy
    // mode, which unhooks its own update listener around that call, never hooks it up again) and an object's code when something is
    // dropped on it. A stack that is being dragged is marked "in use" (grey, not clickable), and that mark is saved with the inventory: a
    // cut-off drag left stacks grey for good. Only a drag marks a whole stack, so after a load, when nothing is dragged, every such mark
    // is a leftover and goes. Switch off: EA's behaviour. Counters: [2175] exceptions stopped, [2176] dead relic entries dropped.
    public static partial class Fixes
    {
        const int kHtg = 2175;
        static readonly int kSwHandGuard = SwSlot("handtoolguard");
        static readonly FieldInfo sHtgRelics = typeof(CollectableRelic).GetField("sCollectionReactionBroadcasters", kStaticAll);

        static void ApplyHandToolGuard()
        {
            Type[] args = new Type[] { typeof(object), typeof(World.HandToolEventArgs) };
            Patch(typeof(LotManager), "OnHandToolWallAdjacencyChanged", args, typeof(HtgHook), "WallAdjacencyChangedHook", "WallAdjacencyChangedOrig");
            Patch(typeof(LotManager), "OnHandToolMovement", args, typeof(HtgHook), "MovementHook", "MovementOrig");
            Patch(typeof(LotManager), "OnHandToolInvalidMovement", args, typeof(HtgHook), "InvalidMovementHook", "InvalidMovementOrig");
            Patch(typeof(LotManager), "OnHandToolPickup", args, typeof(HtgHook), "PickupHook", "PickupOrig");
            Patch(typeof(LotManager), "OnHandToolUnslotted", args, typeof(HtgHook), "UnslottedHook", "UnslottedOrig");
            Patch(typeof(LotManager), "OnHandToolEdit", args, typeof(HtgHook), "EditHook", "EditOrig");
            Patch(typeof(LotManager), "OnHandToolMovementInSlot", args, typeof(HtgHook), "MovementInSlotHook", "MovementInSlotOrig");
            Patch(typeof(LotManager), "OnHandToolPlacementInSlot", args, typeof(HtgHook), "PlacementInSlotHook", "PlacementInSlotOrig");
            Patch(typeof(LotManager), "OnHandToolRotated", args, typeof(HtgHook), "RotatedHook", "RotatedOrig");
            Patch(typeof(LotManager), "OnHandToolSold", args, typeof(HtgHook), "SoldHook", "SoldOrig");
            Patch(typeof(LotManager), "OnHandToolPlacementValidityChanged", args, typeof(HtgHook), "PlacementValidityChangedHook", "PlacementValidityChangedOrig");
            Patch(typeof(LotManager), "OnHandToolPlacementModeChanged", args, typeof(HtgHook), "PlacementModeChangedHook", "PlacementModeChangedOrig");
            Patch(typeof(ItemComponent), "TriggerOnAddToInventoryEvent", new Type[] { typeof(Inventory) }, typeof(HtgItemHook), "AddHook", "AddOrig");
            Patch(typeof(ItemComponent), "TriggerOnRemoveFromInventoryEvent", new Type[] { typeof(Inventory), typeof(bool) }, typeof(HtgItemHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(LiveDragHelperModel), "HandToolDropOnObject", new Type[] { typeof(ObjectGuid) }, typeof(HtgDropHook), "DropHook", "DropOrig");
            World.OnWorldLoadFinishedEventHandler -= HtgWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += HtgWorldLoaded;
            if (sHtgRelics == null) { AppliedLog().Add("handtoolguard: CollectableRelic.sCollectionReactionBroadcasters not found"); return; }
            Patch(typeof(CollectableRelic), "StopBroadcasterInRoom", new Type[] { typeof(Lot), typeof(int) }, typeof(HtgHook), "RelicHook", "RelicOrig");
        }

        static void HtgWorldLoaded(object sender, EventArgs e)
        {
            try { if (SwOn(kSwHandGuard)) HtgFreeAll(); }
            catch (Exception x) { DiagLine("handtoolguard: stuck stacks: " + x); }
        }

        // Takes the leftover drag mark off every stack in the inventories of all Sims and families. Returns how many.
        // shortcut: chests and other objects with an inventory are not searched; add them when a stuck stack is reported there.
        static int HtgFreeAll()
        {
            int n = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null) continue;
                if (h.SharedFamilyInventory != null) n += HtgFree(h.SharedFamilyInventory.Inventory);
                foreach (Sim s in h.AllActors) if (s != null) n += HtgFree(s.Inventory);
            }
            if (n > 0) DiagLine("handtoolguard: " + n + " inventory stacks were stuck in a drag of an earlier session, freed");
            return n;
        }

        static int HtgFree(Inventory inv)
        {
            int n = 0;
            if (inv != null && inv.InventoryItems != null)
                foreach (InventoryStack k in inv.InventoryItems.Values) if (k != null && k.InUse) { k.InUse = false; n++; }
            return n;
        }

        // Removes the entries whose broadcaster was disposed elsewhere. Returns how many.
        static int HtgDropDead(IList l)
        {
            int n = 0;
            for (int i = l == null ? -1 : l.Count - 1; i >= 0; i--)
            {
                ReactionBroadcaster b = l[i] as ReactionBroadcaster;
                if (b != null && b.BroadcastingObject != null) continue;
                l.RemoveAt(i);
                n++;
            }
            return n;
        }

        // true: the exception stops here.
        static bool HtgStop(Exception e, string step, object o)
        {
            if (!SwOn(kSwHandGuard)) return false;
            if (PatchCounters()[kHtg]++ < 20)
            {
                DiagLine("handtoolguard: " + step + " of " + (o == null ? "an unknown object" : o.GetType().FullName) + " threw, the rest of the step runs: " + e);
            }
            return true;
        }

        public class HtgHook
        {
            public static void RelicHook(Lot lot, int roomId)
            {
                if (SwOn(kSwHandGuard)) PatchCounters()[kHtg + 1] += HtgDropDead(sHtgRelics.GetValue(null) as IList);
                RelicOrig(lot, roomId);
            }
            public static void RelicOrig(Lot lot, int roomId) { }  // receives CollectableRelic.StopBroadcasterInRoom

            public static void WallAdjacencyChangedHook(object sender, World.HandToolEventArgs args)
            {
                try { WallAdjacencyChangedOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "WallAdjacencyChanged", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void WallAdjacencyChangedOrig(object sender, World.HandToolEventArgs args) { }

            public static void MovementHook(object sender, World.HandToolEventArgs args)
            {
                try { MovementOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "Movement", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void MovementOrig(object sender, World.HandToolEventArgs args) { }

            public static void InvalidMovementHook(object sender, World.HandToolEventArgs args)
            {
                try { InvalidMovementOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "InvalidMovement", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void InvalidMovementOrig(object sender, World.HandToolEventArgs args) { }

            public static void PickupHook(object sender, World.HandToolEventArgs args)
            {
                try { PickupOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "Pickup", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void PickupOrig(object sender, World.HandToolEventArgs args) { }

            public static void UnslottedHook(object sender, World.HandToolEventArgs args)
            {
                try { UnslottedOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "Unslotted", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void UnslottedOrig(object sender, World.HandToolEventArgs args) { }

            public static void EditHook(object sender, World.HandToolEventArgs args)
            {
                try { EditOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "Edit", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void EditOrig(object sender, World.HandToolEventArgs args) { }

            public static void MovementInSlotHook(object sender, World.HandToolEventArgs args)
            {
                try { MovementInSlotOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "MovementInSlot", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void MovementInSlotOrig(object sender, World.HandToolEventArgs args) { }

            public static void PlacementInSlotHook(object sender, World.HandToolEventArgs args)
            {
                try { PlacementInSlotOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "PlacementInSlot", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void PlacementInSlotOrig(object sender, World.HandToolEventArgs args) { }

            public static void RotatedHook(object sender, World.HandToolEventArgs args)
            {
                try { RotatedOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "Rotated", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void RotatedOrig(object sender, World.HandToolEventArgs args) { }

            public static void SoldHook(object sender, World.HandToolEventArgs args)
            {
                try { SoldOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "Sold", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void SoldOrig(object sender, World.HandToolEventArgs args) { }

            public static void PlacementValidityChangedHook(object sender, World.HandToolEventArgs args)
            {
                try { PlacementValidityChangedOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "PlacementValidityChanged", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void PlacementValidityChangedOrig(object sender, World.HandToolEventArgs args) { }

            public static void PlacementModeChangedHook(object sender, World.HandToolEventArgs args)
            {
                try { PlacementModeChangedOrig(sender, args); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "PlacementModeChanged", args == null ? null : GameObject.GetObject(args.ObjectId))) throw; }
            }
            public static void PlacementModeChangedOrig(object sender, World.HandToolEventArgs args) { }
        }

        public abstract class HtgItemHook : ItemComponent
        {
            public void AddHook(Inventory inventory)
            {
                try { AddOrig(inventory); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "into an inventory", Owner)) throw; }
            }
            public void AddOrig(Inventory inventory) { }

            public void RemoveHook(Inventory inventory, bool bFromDispose)
            {
                try { RemoveOrig(inventory, bFromDispose); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "out of an inventory", Owner)) throw; }
            }
            public void RemoveOrig(Inventory inventory, bool bFromDispose) { }
        }

        public class HtgDropHook
        {
            public void DropHook(ObjectGuid objGuid)
            {
                try { DropOrig(objGuid); }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception e) { if (!HtgStop(e, "something dropped on it", GameObject.GetObject(objGuid))) throw; }
            }
            public void DropOrig(ObjectGuid objGuid) { }
        }
    }
}

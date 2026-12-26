// check for the mutants: --check "node tools/selftest/containergiveback/run.ts"
// mutant: ["a throw after the add destroys the item","if (threw) done = CgbHolds(family, obj);",""]
// mutant: ["no second try after a throw","attempt < 2","attempt < 1"]
// mutant: ["a failed remove leaves the item in two inventories","if (CgbHolds(inv, obj)) continue;",""]
// mutant: ["an item moved elsewhere is added again","!obj.HasBeenDestroyed && !obj.InInventory; attempt++","!obj.HasBeenDestroyed; attempt++"]
// mutant: ["an item moved elsewhere is destroyed","!obj.HasBeenDestroyed && !obj.InInventory)","!obj.HasBeenDestroyed)"]
// mutant: ["an item a listener took out is added again","if (!CgbFind(inv, obj, out stack, out held)) continue;","CgbFind(inv, obj, out stack, out held);"]
// mutant: ["only crafted toys leave a chest","what == kCgbAll || ",""]
// mutant: ["remove searches with StacksWith","if (sCgbRemove != null)","if (false)"]
// mutant: ["no fallback after a throwing remove","if (!CgbHolds(inv, obj)) return;","return;"]
// mutant: ["a null stack list throws","if (stack.List != null) foreach","foreach"]
// mutant: ["a container with nothing given back counts","if (moved > 0) c[kCgbFixed]++;","c[kCgbFixed]++;"]
// mutant: ["a Destroy throw ends the loop","try { obj.Destroy(); }\n                    catch (ResetException e) { reset = e; }\n                    catch (Exception) { c[kCgbErrors]++; }","obj.Destroy();"]
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // containergiveback (tuning kContainerGiveBack, ON by default; docs/2185). An improvement, not an EA bug fix, and a clear one.
    //
    // [verified, decompiled] Selling or deleting a storage object in buy mode destroys what the player stored in it:
    // GameObject.Dispose disposes its components, InventoryComponent.Dispose calls Inventory.Dispose, which is DestroyItems.
    // EA gives the contents back to the family inventory for five containers (Bookshelf, MetalMineralPotionDisplayCase,
    // TerrariumDisplayCase, GardenStation in their Dispose, FishTank in OnHandToolDeleted), each under
    // LotManager.sIsBuildBuyModeOn and "owner lot is the selected Sim's home". It does not for the ones below.
    // Rule with the switch on, at InventoryComponent.Dispose, in buy mode, for a container on a lot the active household
    // owns (its home, or a lot its RealEstateManager owns in full): the stored items go to the active household's family
    // inventory one by one (CgbMove), then EA's dispose runs on what is left.
    //   TreasureChest                  everything, when the chest has no treasure info key (a bought chest; a tomb chest
    //                                  spawns its treasure from that key and is left to EA);
    //   NectarRack                     everything, unless the rack is Buyable / Tasteable or still holds generated stock
    //                                  (EA's NectarRack.HasTreasure test, rebuilt from the public TreasureComponent members);
    //   InsectTerrariumDisplayCabinet  everything (it starts empty; only put-away terrariums are in it);
    //   ToyBox                         only crafted toys (CraftedToyBoxToy, made at the inventing workbench). A toy box fills
    //                                  itself with free toys when it is bought (PopulateInventoryWithToys), so giving those
    //                                  back would hand out free toys on every buy-and-sell.
    //   Sandbox                        everything (it starts empty; only what a child buried is in it, whoever buried it).
    // Not covered: PetToyCrate (it stocks itself with the same kinds of pet toys a player can add, so stored toys cannot be
    // told from the free stock), EA's own five on a second home (they destroy their items in their own Dispose before this
    // hook runs), mailboxes. No notice: three of EA's five paths show none, and the Bookshelf text could not be read offline.
    // The hook goes in only when the switch is on at load.
    //
    // Counters: [28824] would (an eligible container with items, runtime switch off: EA's result kept), [28825] containers
    // whose contents were given back, [28826] items that arrived in the family inventory, [28827] errors (EA's result kept).
    // 28828-28829 spare. Check: ContainerGiveBackChecks.cs.
    public static partial class Fixes
    {
        const int kCgbWould = 28824, kCgbFixed = 28825, kCgbItems = 28826, kCgbErrors = 28827;
        internal const int kCgbNone = 0, kCgbAll = 1, kCgbCrafted = 2;
        static FieldInfo sCgbChestKey;
        static bool sCgbChestKeyTried;

        static void ApplyContainerGiveBack()
        {
            if (!ShortcutOn("containergiveback")) return;
            Patch(typeof(InventoryComponent), "Dispose", Type.EmptyTypes, typeof(CgbHook), "DisposeHook", "DisposeOrig");
        }

        // Pure (also used by the check): what is given back for a container kind and its state.
        //   chest: has a treasure info key; rack: Buyable or Tasteable, or generated stock left.
        internal static int CgbWhat(bool isChest, bool chestHasKey, bool isRack, bool rackShopOrStock, bool isCabinet, bool isToyBox, bool isSandbox)
        {
            if (isChest) return chestHasKey ? kCgbNone : kCgbAll;
            if (isRack) return rackShopOrStock ? kCgbNone : kCgbAll;
            if (isCabinet || isSandbox) return kCgbAll;
            if (isToyBox) return kCgbCrafted;
            return kCgbNone;
        }

        // Pure: does the give-back apply at all?
        internal static bool CgbApplies(bool buyMode, bool ownedLot, bool familyInventory, int what, int items)
        {
            return buyMode && ownedLot && familyInventory && what != kCgbNone && items > 0;
        }

        // null when the field cannot be read (then the chest is left to EA).
        static string CgbChestKey(TreasureChest chest, out bool known)
        {
            if (!sCgbChestKeyTried)
            {
                sCgbChestKeyTried = true;
                sCgbChestKey = typeof(TreasureChest).GetField("mTreasureChestInfoKey", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            }
            known = sCgbChestKey != null;
            return known ? sCgbChestKey.GetValue(chest) as string : null;
        }

        // EA's NectarRack.HasTreasure (protected), from the public TreasureComponent members it reads.
        static bool CgbRackStock(NectarRack rack)
        {
            TreasureComponent tc = rack.TreasureComponent;
            if (tc == null) return false;
            if (!tc.HasStandardTreasure() || tc.NumberOfTreasuresGivenThisVisit >= 1) return tc.HasAdventureTreasure();
            return true;
        }

        internal static int CgbWhatFor(IGameObject owner)
        {
            TreasureChest chest = owner as TreasureChest;
            bool keyKnown = true, hasKey = false;
            if (chest != null) hasKey = !string.IsNullOrEmpty(CgbChestKey(chest, out keyKnown)) || !keyKnown;
            NectarRack rack = owner as NectarRack;
            bool rackOut = rack != null && (rack.Buyable || rack.Tasteable || CgbRackStock(rack));
            return CgbWhat(chest != null, hasKey, rack != null, rackOut, owner is InsectTerrariumDisplayCabinet, owner is ToyBox, owner is Sandbox);
        }

        // The lot belongs to the active household: its home, or a property it owns in full.
        internal static bool CgbOwnedLot(Lot lot, Household active)
        {
            if (lot == null || active == null || lot.IsWorldLot) return false;
            if (lot == active.LotHome) return true;
            RealEstateManager rem = active.RealEstateManager;
            if (rem == null) return false;
            PropertyData p = rem.FindProperty(lot);
            return p != null && p.IsFullOwner;
        }

        internal static int CgbItemCount(Sims3.Gameplay.Inventory inv, int what)
        {
            if (what == kCgbAll) return inv.NumItemsStored;
            if (what == kCgbCrafted) return inv.FindAll<CraftedToyBoxToy>(false).Count;
            return 0;
        }

        // Is this container's dispose one the rule covers right now? Sets what and the family inventory.
        internal static bool CgbCase(Sims3.Gameplay.Inventory inv, out int what, out Sims3.Gameplay.Inventory family)
        {
            what = kCgbNone; family = null;
            if (inv == null || !LotManager.sIsBuildBuyModeOn) return false;
            GameObject owner = inv.Owner as GameObject;
            if (owner == null) return false;
            what = CgbWhatFor(owner);
            if (what == kCgbNone) return false;
            Household active = Household.ActiveHousehold;
            if (active == null || active.SharedFamilyInventory == null) return false;
            family = active.SharedFamilyInventory.Inventory;
            Lot lot = owner.GetOwnerLot() ?? owner.LotCurrent;
            return CgbApplies(true, CgbOwnedLot(lot, active), family != null && family != inv, what, CgbItemCount(inv, what));
        }

        // Is the object in this inventory's own lists? Inventory.Contains reads the parent and flag, which EA's add sets later.
        internal static bool CgbHolds(Sims3.Gameplay.Inventory inv, IGameObject obj)
        {
            InventoryStack stack; InventoryItem item;
            return CgbFind(inv, obj, out stack, out item);
        }

        static bool CgbFind(Sims3.Gameplay.Inventory inv, IGameObject obj, out InventoryStack stack, out InventoryItem item)
        {
            foreach (InventoryStack s in inv.InventoryItems.Values)
                if (s.List != null)
                    foreach (InventoryItem i in s.List)
                        if (i.Object == obj) { stack = s; item = i; return true; }
            stack = null; item = null;
            return false;
        }

        // The remove of EA's MoveObjectsTo loop: on the item's own stack, private. RemoveByForce searches for the stack with
        // StacksWith, which can throw or say no and leave the item behind; it is only the fallback, for a method that is not
        // there or whose call threw with the item still held.
        static readonly MethodInfo sCgbRemove = typeof(Sims3.Gameplay.Inventory).GetMethod("RemoveInternal", BindingFlags.Instance | BindingFlags.NonPublic,   // swapinvoke-ok: the hooked one (StackGuard.cs) is the overload with a fourth argument
            null, new Type[] { typeof(InventoryItem), typeof(bool), typeof(InventoryStack) }, null);

        static void CgbRemove(Sims3.Gameplay.Inventory inv, InventoryStack stack, InventoryItem item, int[] c)
        {
            IGameObject obj = item.Object;
            if (sCgbRemove != null)
            {
                try { sCgbRemove.Invoke(inv, new object[] { item, false, stack }); return; }
                catch (TargetInvocationException e) { if (e.InnerException is ResetException) throw e.InnerException; c[kCgbErrors]++; }
                catch (Exception) { c[kCgbErrors]++; }
                if (!CgbHolds(inv, obj)) return; // unlisted before the throw, or a listener moved it
            }
            inv.RemoveByForce(obj);
        }

        // Returns the items that arrived in the family inventory. One item at a time instead of EA's MoveObjectsTo: a throw
        // there leaves the item in neither inventory and the rest to be destroyed. In-use items move too, as with EA.
        static int CgbMove(Sims3.Gameplay.Inventory inv, int what, Sims3.Gameplay.Inventory family, int[] c)
        {
            List<IGameObject> items = new List<IGameObject>();
            foreach (InventoryStack stack in inv.InventoryItems.Values)
                if (stack.List != null) foreach (InventoryItem item in stack.List)
                    if (item.Object != null && !item.Object.HasBeenDestroyed && (what == kCgbAll || item.Object is CraftedToyBoxToy)) items.Add(item.Object);
            int moved = 0;
            ResetException reset = null;
            foreach (IGameObject obj in items)
            {
                InventoryStack stack; InventoryItem held;
                if (!CgbFind(inv, obj, out stack, out held)) continue; // a listener took it out: not ours to add
                try { CgbRemove(inv, stack, held, c); }
                catch (ResetException e) { reset = e; }
                catch (Exception) { c[kCgbErrors]++; }
                if (CgbHolds(inv, obj)) continue; // never in two inventories: stays for EA's dispose
                // EA's add lists the item before anything that calls listeners, so after a throw it is often in already.
                // Only a throw gets the second try, in a new stack: no StacksWith on the items already there.
                // InInventory on an item the family lists do not hold: a listener put it in another inventory, leave it there.
                bool done = false, threw = true;
                for (int attempt = 0; attempt < 2 && threw && !done && !obj.HasBeenDestroyed && !obj.InInventory; attempt++)
                {
                    threw = false;
                    try { done = attempt == 0 ? family.TryToAdd(obj) : family.CreateNewStack(obj) != 0; }
                    catch (ResetException e) { reset = e; threw = true; }
                    catch (Exception) { c[kCgbErrors]++; threw = true; }
                    if (threw) done = CgbHolds(family, obj);
                }
                if (done) moved++;
                else if (!obj.HasBeenDestroyed && !obj.InInventory)
                {
                    // refused, or both adds threw: EA destroys what is refused; kept, it would stay in the save without a parent
                    try { obj.Destroy(); }
                    catch (ResetException e) { reset = e; }
                    catch (Exception) { c[kCgbErrors]++; }
                }
            }
            if (moved > 0) c[kCgbFixed]++;
            c[kCgbItems] += moved;
            if (reset != null) throw reset; // only after every item has been handled
            return moved;
        }

        public class CgbHook
        {
            public void DisposeHook()
            {
                try
                {
                    if (LotManager.sIsBuildBuyModeOn)
                    {
                        int[] c = PatchCounters();
                        try
                        {
                            int what;
                            Sims3.Gameplay.Inventory family, inv = ((InventoryComponent)(object)this).Inventory;
                            if (CgbCase(inv, out what, out family))
                            {
                                if (!ShortcutOn("containergiveback")) c[kCgbWould]++; // switch flipped off after load: EA's result kept
                                else CgbMove(inv, what, family, c);
                            }
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { c[kCgbErrors]++; }
                    }
                }
                finally { DisposeOrig(); } // also after a reset: the container is going away
            }
            public void DisposeOrig() { } // the original
        }
    }
}

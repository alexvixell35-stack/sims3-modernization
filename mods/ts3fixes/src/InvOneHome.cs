using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // dragrefused (docs/8000, ON by default, EA bug fix): a drop in the inventory window moves only what really left its inventory.
    // [verified, decompiled] InventoryPanel.OnItemGridDragEnd, ShiftDragHelper, OnExpandedItemGridDragEnd and BuyController's drag end
    // do `flag &= TryRemoveStackFromInventory(...)` and then insert the held items into the other inventory whatever the answer was.
    // The removal is refused when a Sim has reserved an item of the stack since the drag began. Every item of the stack is then listed
    // in both inventories; the next refused drag lists them twice in the target; and once one is used up or sold, only one of the
    // lists loses it: the other keeps a destroyed item, and the items under it can no longer be found.
    // InventoryPanel.DoPartialDrop (a part of a stack) has the opposite fault: at the first refusal it stops without inserting and without
    // letting go: the items taken out so far are in no inventory, and the hand stays full, so that clicks in the world open no menu.
    // Fix: the three inserts of a list (InventoryModel) leave out what another inventory still holds; nothing left = refused, as EA answers
    // when there is no room. DoPartialDrop gets the free items first and never more than there are. The reserved item stays where it is.
    // Counters: [68012] would, [68013] fixed (drops), [68014] errors.
    //
    // onelist (docs/8000, ON by default, EA bug fix): an item is listed in one inventory, once.
    // [verified, decompiled] Inventory.AddInternal looks for the item in the target stack only and overwrites ItemComp.InventoryParent, so an
    // item that was not taken out first stays listed in its old place. EA's repair at load (MakeChildrenParentConsistent) takes such an item
    // out and puts it back into the same inventory, for each inventory in turn: a doubled item survives every save.
    // Fix: an add takes the item out of its old place first (EA's own TryToRemove). At load, before EA's repair, one entry of each item stays:
    // the one in the inventory the item itself names, or the one a Sim has reserved. Only entries are dropped, never an item.
    // A reserved entry is left alone when an item is added (planting destroys a seed whose reservation it cannot find).
    // Counters: [68015] would, [68016] fixed (entries), [68017] errors, [68018] of the fixed ones at load, [68019] left because reserved.
    public static partial class Fixes
    {
        const int kDrf = 68012, kOnl = 68015, kOnlLoad = 68018, kOnlHeld = 68019, kOnlLogLines = 40;
        const BindingFlags kDrfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sDrfPanel = typeof(IInventory).Assembly.GetType("Sims3.UI.Hud.InventoryPanel");  // internal
        static readonly FieldInfo sDrfInfo = sDrfPanel == null ? null : sDrfPanel.GetField("mDragInfo", kDrfAll);
        static readonly FieldInfo sDrfFrom = sDrfInfo == null ? null : sDrfInfo.FieldType.GetField("mDragOriginatingInventory", kDrfAll);
        static int sOnlLogged;

        static void ApplyInvOneHome()
        {
            if (ShortcutOn("dragrefused"))
            {
                Patch(typeof(InventoryModel), "TryInsertNewStackAt", new Type[] { typeof(List<ObjectGuid>), typeof(int), typeof(bool) }, typeof(DrfInsertHook), "InsertHook", "InsertOrig");
                Patch(typeof(InventoryModel), "TryAddNewStackToInventory", new Type[] { typeof(List<ObjectGuid>) }, typeof(DrfAddHook), "AddHook", "AddOrig");
                Patch(typeof(InventoryModel), "TryAddObjectsToStack", new Type[] { typeof(List<ObjectGuid>), typeof(IInventoryItemStack) }, typeof(DrfStackHook), "StackHook", "StackOrig");
                if (sDrfFrom == null) AppliedLog().Add("dragrefused: InventoryPanel.mDragInfo not found, drops of a part of a stack not covered");
                else Patch(sDrfPanel, "DoPartialDrop", new Type[] { typeof(int), typeof(IInventory), typeof(ItemGrid) }, typeof(DrfPartHook), "PartHook", "PartOrig");
            }
            ApplyStackSplit();  // StackSplit.cs
            if (ShortcutOn("onelist") || ShortcutOn("stacksplit"))
                Patch(typeof(Inventory), "MakeChildrenParentConsistent", Type.EmptyTypes, typeof(OnlLoadHook), "FixHook", "FixOrig");
            // the add itself: StgAddHook in StackGuard.cs
        }

        static void OnlLog(string s) { if (sOnlLogged < kOnlLogLines) { sOnlLogged++; DiagLine(s); } }
        static string OnlName(Inventory inv) { return inv.Owner == null ? "nobody" : inv.Owner.GetType().Name; }

        // pure (rows in MenuGuardChecks.cs): the entry of this item, by reference
        internal static InventoryItem OnlFind(Inventory inv, IGameObject o, out InventoryStack at)
        {
            at = null;
            if (inv == null || o == null) return null;
            foreach (InventoryStack st in inv.InventoryItems.Values)
            {
                if (StgEmpty(st)) continue;
                foreach (InventoryItem i in st.List) if (i != null && object.ReferenceEquals(i.Object, o)) { at = st; return i; }
            }
            return null;
        }

        // ---- dragrefused ----
        // the items that no other inventory holds any more; the same list when that is all of them
        static List<ObjectGuid> DrfFree(Inventory to, List<ObjectGuid> ids)
        {
            try
            {
                List<ObjectGuid> free = null;
                for (int n = 0; n < ids.Count; n++)
                {
                    IGameObject o = GameObject.GetObject<IGameObject>(ids[n]);
                    ItemComponent ic = o == null ? null : o.ItemComp;
                    InventoryStack at;
                    bool held = ic != null && ic.InventoryParent != null && ic.InventoryParent != to && OnlFind(ic.InventoryParent, o, out at) != null;
                    if (held && free == null) free = ids.GetRange(0, n);
                    else if (!held && free != null) free.Add(ids[n]);
                }
                if (free == null) return ids;
                bool on = ShortcutOn("dragrefused");
                PatchCounters()[on ? kDrf + 1 : kDrf]++;
                OnlLog("dragrefused: " + (ids.Count - free.Count) + " of " + ids.Count + " dropped items are still in another inventory, target " + OnlName(to) + (on ? ", not inserted" : ", inserted as in EA (switch off)"));
                return on ? free : ids;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDrf + 2]++; return ids; }
        }

        public class DrfInsertHook
        {
            public bool InsertHook(List<ObjectGuid> ids, int index, bool combine)
            {
                List<ObjectGuid> free = DrfFree(((InventoryModel)(object)this).Inventory, ids);
                return free.Count == 0 && ids.Count > 0 ? false : InsertOrig(free, index, combine);
            }
            public bool InsertOrig(List<ObjectGuid> ids, int index, bool combine) { return false; }
        }

        public class DrfAddHook
        {
            public bool AddHook(List<ObjectGuid> ids) { return AddOrig(DrfFree(((InventoryModel)(object)this).Inventory, ids)); }  // EA answers an empty list with false
            public bool AddOrig(List<ObjectGuid> ids) { return false; }
        }

        public class DrfStackHook
        {
            public bool StackHook(List<ObjectGuid> ids, IInventoryItemStack stack) { return StackOrig(DrfFree(((InventoryModel)(object)this).Inventory, ids), stack); }  // as above
            public bool StackOrig(List<ObjectGuid> ids, IInventoryItemStack stack) { return false; }
        }

        // a part of a stack: the free items to the front of the hand; returns how many of the wanted ones there are
        static int DrfPart(object panel, int count)
        {
            try
            {
                SceneMgrWindow scene = UIManager.GetSceneWindow();
                object info = sDrfInfo.GetValue(panel);
                IInventory from = info == null ? null : (IInventory)sDrfFrom.GetValue(info);
                if (scene == null || from == null) return count;
                List<ObjectGuid> hand = scene.DraggedObjects, free = new List<ObjectGuid>(), busy = new List<ObjectGuid>();
                bool hit = false;
                for (int i = 0; i < hand.Count; i++)
                {
                    bool b = from.IsItemInUse(hand[i]);
                    hit |= b && i < count;
                    if (b) busy.Add(hand[i]); else free.Add(hand[i]);
                }
                if (!hit) return count;
                bool on = ShortcutOn("dragrefused");
                PatchCounters()[on ? kDrf + 1 : kDrf]++;
                OnlLog("dragrefused: " + count + " of " + hand.Count + " held items dropped, " + busy.Count + " reserved by a Sim" + (on ? ", the free ones are taken" : ", as in EA (switch off)"));
                if (!on) return count;
                ObjectGuid top = hand[0];
                hand.Clear();
                hand.AddRange(free);
                hand.AddRange(busy);
                // only the first held item was put into the world; EA takes back the one that is first when it lets go
                if (hand[0] != top) Responder.Instance.LiveDragHelperModel.RemoveObjectFromWorld(top);
                return Math.Min(count, free.Count);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDrf + 2]++; return count; }
        }

        public class DrfPartHook
        {
            public void PartHook(int count, IInventory inventory, ItemGrid grid) { PartOrig(DrfPart(this, count), inventory, grid); }
            public void PartOrig(int count, IInventory inventory, ItemGrid grid) { }
        }

        // ---- onelist ----
        // takes one entry out of its stack, not the item: as RemoveInternal, without marking the item as outside of an inventory
        static void OnlDrop(Inventory inv, InventoryStack st, InventoryItem i, IGameObject o)
        {
            uint key = i.StackNumber;
            foreach (KeyValuePair<uint, InventoryStack> kv in inv.InventoryItems) if (object.ReferenceEquals(kv.Value, st)) { key = kv.Key; break; }
            st.List.Remove(i);
            bool last = st.List.Count == 0;
            if (last) inv.InventoryItems.Remove(key);
            ItemComponent ic = o.ItemComp;
            InventoryStack at;
            if (ic != null && OnlFind(inv, o, out at) == null) inv.UpdateBuffCounters(ic.InventoryBuffs, ic.Reaction, -1, o);
            if (inv.EventCallback != null) inv.EventCallback(key, last ? InventoryEvent.kStackDeleted : InventoryEvent.kStackRemovedFrom, o);
        }

        // before an add: out of the old place. Returns the inventory it was taken from, null when there was nothing to do
        static Inventory OnlBefore(Inventory inv, IGameObject o, InventoryStack target)
        {
            try
            {
                ItemComponent ic = o == null ? null : o.ItemComp;
                Inventory was = ic == null ? null : ic.InventoryParent;
                if (was == null) return null;
                if (!StgEmpty(target)) foreach (InventoryItem i in target.List) if (object.ReferenceEquals(i.Object, o)) return null;  // EA hands that entry out
                InventoryStack at;
                InventoryItem old = OnlFind(was, o, out at);
                if (old == null) return null;
                int[] c = PatchCounters();
                if (!ShortcutOn("onelist")) { c[kOnl]++; return null; }
                if (old.InUse || at.InUse) { c[kOnlHeld]++; return null; }
                // the same inventory: EA's removal would trip over the target stack, which has no list yet
                if (was != inv) was.TryToRemove(o);
                old = OnlFind(was, o, out at);
                if (old != null) { OnlDrop(was, at, old, o); ic.TriggerOnRemoveFromInventoryEvent(was, false); }
                c[kOnl + 1]++;
                OnlLog("onelist: " + o.GetType().Name + " was added to the inventory of " + OnlName(inv) + " while listed in " + (was == inv ? "another stack there" : "that of " + OnlName(was)) + ", taken out there");
                return was;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOnl + 2]++; return null; }
        }

        // the add threw: the item goes back, or it would be in no inventory
        static void OnlBack(Inventory was, IGameObject o)
        {
            try
            {
                InventoryStack at;
                if (was != null && !o.HasBeenDestroyed && (o.ItemComp == null || o.ItemComp.InventoryParent == null || OnlFind(o.ItemComp.InventoryParent, o, out at) == null)) was.TryToAddTemporary(o);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOnl + 2]++; }
        }

        // an inventory that is still the one of a living owner
        static bool OnlAlive(Inventory inv) { return inv.Owner != null && Sims3.SimIFace.Objects.IsValid(inv.Owner.ObjectId) && inv.Owner.Inventory == inv; }

        static void OnlRepair(Inventory inv)
        {
            try
            {
                bool on = ShortcutOn("onelist");
                int twice = 0, away = 0;
                List<KeyValuePair<InventoryStack, InventoryItem>> all = new List<KeyValuePair<InventoryStack, InventoryItem>>();
                foreach (InventoryStack st in inv.InventoryItems.Values)
                    if (!StgEmpty(st)) foreach (InventoryItem i in st.List) if (i != null && i.Object != null) all.Add(new KeyValuePair<InventoryStack, InventoryItem>(st, i));
                Dictionary<IGameObject, int> first = new Dictionary<IGameObject, int>();
                for (int n = 0; n < all.Count; n++)
                {
                    IGameObject o = all[n].Value.Object;
                    int had;
                    if (!first.TryGetValue(o, out had)) { first[o] = n; continue; }
                    twice++;
                    int drop = n;
                    if (all[n].Value.InUse && !all[had].Value.InUse) { drop = had; first[o] = n; }  // the reserved entry stays
                    if (on) OnlDrop(inv, all[drop].Key, all[drop].Value, o);
                }
                foreach (KeyValuePair<IGameObject, int> f in first)
                {
                    ItemComponent ic = f.Key.ItemComp;
                    Inventory home = ic == null ? null : ic.InventoryParent;
                    InventoryStack at;
                    // not listed where it says: EA's repair puts it back here
                    InventoryItem there = home == null || home == inv || !OnlAlive(home) ? null : OnlFind(home, f.Key, out at);
                    InventoryItem here = all[f.Value].Value;
                    if (there == null || there.InUse && here.InUse) continue;
                    away++;
                    if (!on) continue;
                    if (here.InUse)
                    {
                        there = OnlFind(home, f.Key, out at);
                        OnlDrop(home, at, there, f.Key);
                        ic.InventoryParent = inv;
                    }
                    else OnlDrop(inv, all[f.Value].Key, here, f.Key);
                }
                if (twice + away == 0) return;
                int[] c = PatchCounters();
                c[on ? kOnl + 1 : kOnl] += twice + away;
                if (on) c[kOnlLoad] += twice + away;
                OnlLog("onelist: load, inventory of " + OnlName(inv) + ": " + twice + " entries of items listed twice, " + away + " of items that another inventory holds" + (on ? ", dropped; every item is kept" : ", left (switch off)"));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOnl + 2]++; }
        }

        public class OnlLoadHook
        {
            public void FixHook()
            {
                OnlRepair((Inventory)(object)this);
                FixOrig();
                SplInv((Inventory)(object)this, true);  // StackSplit.cs
            }
            public void FixOrig() { }
        }
    }
}

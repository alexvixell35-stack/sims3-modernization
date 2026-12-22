using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // stacksplit (docs/8000, ON by default, EA bug fix): an item that no longer belongs to its stack moves to the right one.
    // [verified, decompiled] unknown seeds of one rarity share a stack whatever their plant is; known seeds share it with the same plant only.
    // The Garden Station (GardenStation.IdentifySeeds.DoIdentifySeeds, the only place where EA changes seeds that lie in an inventory) makes
    // every seed of the Sim known and leaves each in its stack. EA looks for an object only in stacks whose first item stacks with it, so
    // every seed of another plant than the first one is lost to it: it cannot be reserved or taken out by object. Planting keeps it (DoPlant ignores the
    // refused removal), selling it leaves a destroyed entry. Once such an entry is the first of its stack, the ingredient scan takes the stack for
    // food and hands out nulls for its Money Trees and Death Flowers; the grill and the oven of the Store throw on them while their menu is built.
    // Fix: after EA's identification, and at each load after EA's repair, every living item that its first item does not stack with (EA's own
    // test) leaves the stack and is added again as EA adds any item; a reservation stays. No item is destroyed. After an
    // identification destroyed entries of such a stack go first; at load EA has dropped them already.
    // Any kind of item is covered. seedidrestack (#1400) does the first half for the Garden Station; whichever runs second finds nothing to do.
    // Counters: [68100] would (stacks), [68101] fixed (items moved), [68102] errors, [68103] of the fixed ones at load, [68104] destroyed entries dropped.
    public static partial class Fixes
    {
        const int kSpl = 68100, kSplLoad = 68103, kSplDead = 68104;
        static readonly Type sSplIdentify = typeof(GardenStation).GetNestedType("IdentifySeeds", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyStackSplit()
        {
            if (!ShortcutOn("stacksplit")) return;
            if (sSplIdentify == null) AppliedLog().Add("stacksplit: GardenStation.IdentifySeeds not found, only saves are repaired");
            else Patch(sSplIdentify, "DoIdentifySeeds", Type.EmptyTypes, typeof(SplIdHook), "IdHook", "IdOrig");
            // the load half: OnlLoadHook in InvOneHome.cs
        }

        // pure (rows in MenuGuardChecks.cs): a living item under a first item that does not stack with it
        internal static bool SplOdd(IGameObject top, IGameObject o)
        {
            return top != null && o != null && !object.ReferenceEquals(top, o) && !o.HasBeenDestroyed && (top.HasBeenDestroyed || !top.StacksWith(o));
        }

        static void SplInv(Inventory inv, bool load)
        {
            try
            {
                if (inv.Owner == null || inv.Owner is IHasObjectInventoryInteractions) return;  // EA keeps each item on its own there
                bool on = ShortcutOn("stacksplit");
                int[] c = PatchCounters();
                int stacks = 0, moved = 0, dead = 0;
                foreach (InventoryStack st in new List<InventoryStack>(inv.InventoryItems.Values))
                {
                    if (StgEmpty(st) || st.List.Count < 2 || st.List[0] == null || !SplAnyOdd(st)) continue;
                    stacks++;
                    if (!on) continue;
                    if (!load) dead += SplBury(st);
                    IGameObject top = st.List[0].Object;
                    foreach (InventoryItem i in new List<InventoryItem>(st.List)) if (i != null && SplOdd(top, i.Object) && SplMove(inv, st, i)) moved++;
                }
                if (stacks == 0) return;
                c[on ? kSpl + 1 : kSpl] += on ? moved : stacks;
                if (on && load) c[kSplLoad] += moved;
                c[kSplDead] += dead;
                OnlLog("stacksplit: " + (load ? "load" : "seeds identified") + ", inventory of " + OnlName(inv) + ": " + stacks + " stack(s) of items that do not belong together"
                    + (on ? ", " + moved + " items moved, " + dead + " destroyed entries dropped" : ", left (switch off)"));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSpl + 2]++; }
        }

        static bool SplAnyOdd(InventoryStack st)
        {
            foreach (InventoryItem i in st.List) if (i != null && SplOdd(st.List[0].Object, i.Object)) return true;
            return false;
        }

        // the destroyed entries of a stack that has a living item
        static int SplBury(InventoryStack st)
        {
            int n = 0;
            for (int i = st.List.Count - 1; i >= 0; i--) if (st.List[i] == null || CslDead(st.List[i].Object)) { st.List.RemoveAt(i); n++; }
            return n;
        }

        static bool SplMove(Inventory inv, InventoryStack st, InventoryItem i)
        {
            IGameObject o = i.Object;
            if (!inv.ValidForThisInventory(o)) { PatchCounters()[kSpl + 2]++; return false; }
            OnlDrop(inv, st, i, o);
            if (o.ItemComp != null) o.ItemComp.TriggerOnRemoveFromInventoryEvent(inv, false);  // as EA; the add fires its counterpart
            bool ok = false;
            try { ok = inv.TryToAddTemporary(o); }  // without the test that destroys an NPC's items
            finally
            {
                // never in no inventory: back to where it was
                InventoryStack at;
                if (!ok && OnlFind(inv, o, out at) == null) { st.AddItem(i); PatchCounters()[kSpl + 2]++; }
            }
            if (ok && i.InUse) inv.SetInUse(o);
            return ok;
        }

        public class SplIdHook
        {
            public void IdHook()
            {
                IdOrig();
                Sim a = ((InteractionInstance<Sim, GardenStation>)(object)this).Actor;
                if (a != null && a.Inventory != null) SplInv(a.Inventory, false);
            }
            public void IdOrig() { }
        }
    }
}

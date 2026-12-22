using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // invfindref (tuning kInvFindRef, ON by default; docs/3703).
    //
    // [verified, decompiled Sims3GameplaySystems Inventory.FindItem(IGameObject) / FindItemStack(IGameObject, out InventoryStack)]
    // both look for an object only inside stacks whose top item "stacks with" it (CanStack -> StacksWith). An object that sits in
    // a stack whose top no longer stacks with it (its stack key changed in place: Identify Seeds, docs/2174; any StacksWith that
    // depends on state changed while the item is stored) is not found: TryToRemove, SetInUse, SetNotInUse, GetStackNumber,
    // Contains and the stack lookups all miss it, and callers that ignore the result leave it behind.
    //
    // Fix: swaps of both private finders. EA's lookup runs first; when it misses, the stacks are scanned for the object by
    // reference (no StacksWith call). An object that is in the inventory is always found; one that is not still answers null/0.
    // Complements seedidrestack (docs/2174, branch fix/seedidrestack), which re-stacks seeds after Identify Seeds: that fix
    // repairs the one known cause, this one makes every by-object lookup robust whatever left the stack mixed. Either can ship
    // alone; together seedidrestack keeps stacks right and this one rarely does more than the EA lookup.
    //
    // Counters: [35824] would (EA missed an object a reference scan finds, switch off at runtime), [35825] fixed (found by the
    // reference scan), [35826] errors (EA's answer kept), [35827] EA misses checked. Check: InvFindRefChecks.cs.
    public static partial class Fixes
    {
        const int kIfrWould = 35824, kIfrFixed = 35825, kIfrErrors = 35826, kIfrChecked = 35827;

        static void ApplyInvFindRef()
        {
            if (!ShortcutOn("invfindref")) return;
            Patch(typeof(Inventory), "FindItem", new Type[] { typeof(IGameObject) }, typeof(IfrHook), "ItemHook", "ItemOrig");
            Patch(typeof(Inventory), "FindItemStack", new Type[] { typeof(IGameObject), typeof(InventoryStack).MakeByRefType() }, typeof(IfrHook), "StackHook", "StackOrig");
        }

        // Pure: the stack and item holding obj by reference, or null.
        internal static InventoryItem IfrScan(Inventory inv, IGameObject obj, out InventoryStack stack)
        {
            stack = null;
            if (inv == null || obj == null || inv.InventoryItems == null) return null;
            foreach (InventoryStack s in inv.InventoryItems.Values)
            {
                if (s == null || s.List == null) continue;
                foreach (InventoryItem it in s.List)
                    if (it != null && object.ReferenceEquals(it.Object, obj)) { stack = s; return it; }
            }
            return null;
        }

        // A miss of EA's lookup: count and, with the switch on, answer from the reference scan.
        static InventoryItem IfrMiss(Inventory inv, IGameObject obj, out InventoryStack stack)
        {
            stack = null;
            if (obj == null) return null;
            int[] c = PatchCounters();
            c[kIfrChecked]++;
            InventoryItem it;
            try { it = IfrScan(inv, obj, out stack); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kIfrErrors]++; stack = null; return null; }
            if (it == null) return null;
            if (!ShortcutOn("invfindref")) { c[kIfrWould]++; stack = null; return null; }
            c[kIfrFixed]++;
            return it;
        }

        public class IfrHook
        {
            public InventoryItem ItemHook(IGameObject obj)
            {
                InventoryItem r = ItemOrig(obj);
                if (r != null) return r;
                InventoryStack s;
                return IfrMiss((Inventory)(object)this, obj, out s);
            }
            public InventoryItem ItemOrig(IGameObject obj) { return null; }  // the original

            public uint StackHook(IGameObject obj, out InventoryStack stack)
            {
                uint n = StackOrig(obj, out stack);
                if (n != 0) return n;
                InventoryItem it = IfrMiss((Inventory)(object)this, obj, out stack);
                if (it == null) { stack = null; return 0u; }
                return it.StackNumber;
            }
            public uint StackOrig(IGameObject obj, out InventoryStack stack) { stack = null; return 0u; }  // the original
        }
    }
}

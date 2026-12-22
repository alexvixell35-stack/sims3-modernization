using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // emptystack (docs/8000, ON by default, EA bug fix): an inventory stack without items is taken out of the inventory.
    // [verified, decompiled] most inventory code reads List[0] of every stack, so one empty stack stops searching, adding and
    // removing items as well as every cooking menu. EA has a repair for it (Inventory.RemoveDeadItems, run at each load by
    // UpdateInventoryDataStructure), but a stack whose list is missing makes the repair itself throw, and the inventories after
    // it are not repaired either. EA's one way into that state: AddInternal makes the stack, then destroys the item (a sold or
    // given item is purged from an NPC), and an exception in Destroy leaves the new stack behind without a list.
    // Hooks: AddInternal (takes such a stack back out, the exception goes on), RemoveInternal (a stack that lost its last item is
    // out, whatever key it was under), RemoveDeadItems (sweep first; one broken inventory does not end the others' repair),
    // and the ingredient scan in MenuGuard.cs when it throws. Every removal is logged with the call that led to it, because no
    // way to an empty stack in play is proven yet. Only stacks without items are removed: nothing is lost.
    // Counters: [68006] would (empty stacks seen, switch turned off at runtime), [68007] fixed (removed), [68008] errors.
    //
    // cookscanlive (docs/8000, ON by default, EA bug fix): the ingredient scan looks at the first item of a stack only, then
    // hands out up to three items of it with a cast. In a stack of seeds of several plants (identified in place, or one of them
    // destroyed while it could not be found) that gives entries of null and destroyed objects: the store grill and oven stop on
    // the first, a meal can use up the second. Fix: when the answer holds such an entry, the scan runs again with each item tested.
    // Counters: [68009] would, [68010] fixed (scans done again), [68011] errors.
    public static partial class Fixes
    {
        const int kStg = 68006, kCsl = 68009, kStgLogLines = 40;
        static int sStgLogged;

        static void ApplyStackGuard()
        {
            ApplyInvOneHome();  // InvOneHome.cs: dragrefused, onelist
            if (!ShortcutOn("emptystack") && !ShortcutOn("onelist")) return;
            Patch(typeof(Inventory), "AddInternal", new Type[] { typeof(IGameObject), typeof(uint), typeof(InventoryStack), typeof(bool) }, typeof(StgAddHook), "AddHook", "AddOrig");
            if (!ShortcutOn("emptystack")) return;
            Patch(typeof(Inventory), "RemoveInternal", new Type[] { typeof(InventoryItem), typeof(bool), typeof(InventoryStack), typeof(bool) }, typeof(StgRemoveHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(Inventory), "RemoveDeadItems", Type.EmptyTypes, typeof(StgLoadHook), "LoadHook", "LoadOrig");
        }

        // pure (rows in MenuGuardChecks.cs)
        internal static bool StgEmpty(InventoryStack st) { return st == null || st.List == null || st.List.Count == 0; }

        // Takes every stack without items out of the inventory (switch off: only counts them). Returns how many there were.
        // only: just this stack (by reference)
        static int StgSweep(Inventory inv, string where) { return StgSweep(inv, where, null); }
        static int StgSweep(Inventory inv, string where, InventoryStack only)
        {
            int n = 0;
            try
            {
                List<uint> keys = null;
                foreach (KeyValuePair<uint, InventoryStack> kv in inv.InventoryItems)
                    if (StgEmpty(kv.Value) && (only == null || object.ReferenceEquals(kv.Value, only))) { if (keys == null) keys = new List<uint>(); keys.Add(kv.Key); }
                if (keys == null) return 0;
                n = keys.Count;
                bool on = ShortcutOn("emptystack");
                PatchCounters()[on ? kStg + 1 : kStg] += n;
                StgLog(inv, where, keys, on);
                if (!on) return n;
                foreach (uint k in keys) inv.InventoryItems.Remove(k);
                // as EA after a removal: the inventory window drops its entry of that stack
                if (inv.EventCallback != null) foreach (uint k in keys) inv.EventCallback(k, InventoryEvent.kStackDeleted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStg + 2]++; }
            return n;
        }

        static void StgLog(Inventory inv, string where, List<uint> keys, bool on)
        {
            if (sStgLogged >= kStgLogLines) return;
            sStgLogged++;
            string s = "emptystack: " + where + ": " + keys.Count + " stack(s) without items in the inventory of " + (inv.Owner == null ? "nobody" : inv.Owner.GetType().FullName)
                + ", first key " + keys[0] + (on ? ", taken out" : ", left (switch off)") + "; called by";
            System.Diagnostics.StackTrace st = new System.Diagnostics.StackTrace(2, false);
            for (int i = 0; i < st.FrameCount && i < 12; i++)
            {
                System.Reflection.MethodBase m = st.GetFrame(i).GetMethod();
                if (m != null) s += " < " + (m.DeclaringType == null ? "" : m.DeclaringType.Name + ".") + m.Name;
            }
            DiagLine(s);
        }

        public class StgAddHook
        {
            public InventoryItem AddHook(IGameObject o, uint stackNumber, InventoryStack stack, bool testPurge)
            {
                Inventory was = OnlBefore((Inventory)(object)this, o, stack);  // onelist, InvOneHome.cs
                try { return AddOrig(o, stackNumber, stack, testPurge); }
                catch (Exception)
                {
                    if (StgEmpty(stack)) StgSweep((Inventory)(object)this, "an add that threw", stack);
                    if (was != null) OnlBack(was, o);
                    throw;
                }
            }
            public InventoryItem AddOrig(IGameObject o, uint stackNumber, InventoryStack stack, bool testPurge) { return null; }
        }

        public class StgRemoveHook
        {
            public void RemoveHook(InventoryItem item, bool fromDispose, InventoryStack stack, bool addToScene)
            {
                RemoveOrig(item, fromDispose, stack, addToScene);
                if (StgEmpty(stack)) StgSweep((Inventory)(object)this, "a removal", stack);
            }
            public void RemoveOrig(InventoryItem item, bool fromDispose, InventoryStack stack, bool addToScene) { }
        }

        public class StgLoadHook
        {
            public void LoadHook()
            {
                Inventory inv = (Inventory)(object)this;
                StgSweep(inv, "load");
                try { LoadOrig(); }
                catch (Exception e)
                {
                    if (MgdMustThrow(e) || !ShortcutOn("emptystack")) throw;
                    PatchCounters()[kStg + 2]++;
                    DiagLine("emptystack: EA's load repair of an inventory threw " + e.GetType().Name + ": " + e.Message + "; the others go on");
                    StgSweep(inv, "a load repair that threw");
                }
            }
            public void LoadOrig() { }
        }

        // ---- cookscanlive ----
        // pure (rows in MenuGuardChecks.cs)
        internal static bool CslDead(IGameObject o) { return o == null || o.HasBeenDestroyed; }

        static List<Ingredient> CslLive(Inventory inv, List<Ingredient> list)
        {
            try
            {
                if (list == null) return list;
                bool dead = false;
                foreach (Ingredient g in list) if (CslDead(g)) { dead = true; break; }
                if (!dead) return list;
                bool on = ShortcutOn("cookscanlive");
                PatchCounters()[on ? kCsl + 1 : kCsl]++;
                return on ? CslScan(inv) : list;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCsl + 2]++; return list; }
        }

        // EA's scan with its two tests on each item: an ingredient, and no seed; still at most three free ones per stack
        static List<Ingredient> CslScan(Inventory inv)
        {
            List<Ingredient> list = new List<Ingredient>();
            foreach (InventoryStack st in inv.InventoryItems.Values)
            {
                if (StgEmpty(st)) continue;
                int n = 0;
                foreach (InventoryItem i in st.List)
                {
                    Ingredient g = i == null || i.InUse ? null : i.Object as Ingredient;
                    if (CslDead(g) || PlantHelper.IsSeed(g)) continue;
                    list.Add(g);
                    if (++n == 3) break;
                }
            }
            return list;
        }
    }
}

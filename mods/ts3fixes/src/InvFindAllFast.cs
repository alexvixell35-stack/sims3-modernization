using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // invfindallfast + invfindallitem (tunings kInvFindAllFast / kInvFindAllItem, both ON by default; docs/3702).
    //
    // [verified, decompiled Sims3GameplaySystems Inventory.FindAll<T>(bool, ItemTestFunction, object)] FindAll hands a closure to
    // ApplyFuncToAllItems, which calls it for every item of every stack. With checkInUse the closure calls GetStackInUse(stack)
    // for every free item first, and GetStackInUse does a dictionary lookup and walks the whole stack: k*k item visits per stack
    // of k, before the "is T" test, in every stack of every type. A fridge of 20 stacks of 15 costs ~4,500 visits to find a few
    // plates; 252 call sites, 144 with checkInUse, several in autonomous Tests (Fridge_EatLeftovers, Bookshelf_Read, Cane,
    // Mailbox ReturnStolenItem, Lemonade stand, ...). EA's own FindItem / ContainsType / AmountIn skip a stack whose top item is
    // not the type asked for.
    // [verified, same method + GetStackInUse] GetStackInUse is true when the stack flag or ANY item of the stack is in use, so one
    // in-use copy hides every free copy of the stack from all 144 checkInUse callers (sell pickers, Lemonade, ToyBox, PetToyCrate,
    // EatLeftovers...). EA's own per-item finders (FindItem(type), ContainsTypeNotInUse, FindItemListNotInUse,
    // RemoveUpToNumberOfType) test the item, not the stack.
    //
    // Fix: one swap of Inventory.ApplyFuncToAllItems (non-generic; FindAll<T> itself is generic and is not swapped). When the
    // delegate is FindAll's closure, its captured values (checkInUse, test, data, result list, T) are read and the walk is done
    // here: invfindallfast skips a stack whose top item is not a T (EA's FindItem rule) and works out the stack's in-use state
    // once per stack; invfindallitem tests each item plus the stack flag, as EA's per-item finders do. Same list type, same
    // stack and item order. Every other ApplyFuncToAllItems caller (FindAllOfType, Worth, DestroyItems, ...) runs EA's body.
    // Result differences: invfindallfast misses an item of type T sitting in a stack whose top item is not a T (stacks hold
    // items that "stack with" the top, the same class in practice); invfindallitem returns the free copies of a stack with one
    // copy in use.
    //
    // Counters: [35816] would (FindAll walks EA did, both switches off at runtime), [35817] fixed (walks done here),
    // [35818] item visits saved (estimate: EA's k*k in-use scans and skipped stacks' items), [35819] errors (EA's walk ran),
    // [35820] item would (free copies hidden by a sibling in use, invfindallitem off), [35821] item fixed (such copies returned).
    // Check: InvFindAllFastChecks.cs.
    public static partial class Fixes
    {
        const int kIfaWould = 35816, kIfaFixed = 35817, kIfaSaved = 35818, kIfaErrors = 35819, kIfaItemWould = 35820, kIfaItemFixed = 35821;

        static Type sIfaClosure;  // the generic definition of FindAll's closure class
        static readonly Dictionary<Type, IfaShape> sIfaShapes = new Dictionary<Type, IfaShape>();

        class IfaShape
        {
            public FieldInfo CheckInUse, Test, Data, Ret;
            public Type T;
        }

        static void ApplyInvFindAllFast()
        {
            if (!ShortcutOn("invfindallfast") && !ShortcutOn("invfindallitem")) return;
            foreach (Type n in typeof(Inventory).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
            {
                if (!n.IsGenericTypeDefinition) continue;
                const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                if (n.GetField("checkInUse", f) != null && n.GetField("retList", f) != null && n.GetField("testFunction", f) != null && n.GetField("customData", f) != null) { sIfaClosure = n; break; }
            }
            Type fn = typeof(Inventory).GetNestedType("ItemFunction", BindingFlags.NonPublic | BindingFlags.Public);
            if (sIfaClosure == null || fn == null) { AppliedLog().Add("invfindallfast: not found: Inventory FindAll closure / ItemFunction"); return; }
            Patch(typeof(Inventory), "ApplyFuncToAllItems", new Type[] { fn, typeof(bool) }, typeof(IfaHook), "ApplyHook", "ApplyOrig");
        }

        static IfaShape IfaShapeOf(Type closed)
        {
            IfaShape s;
            if (sIfaShapes.TryGetValue(closed, out s)) return s;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            s = new IfaShape();
            s.CheckInUse = closed.GetField("checkInUse", f); s.Test = closed.GetField("testFunction", f);
            s.Data = closed.GetField("customData", f); s.Ret = closed.GetField("retList", f);
            Type[] ga = closed.GetGenericArguments();
            s.T = ga.Length == 1 ? ga[0] : null;
            if (s.CheckInUse == null || s.Test == null || s.Data == null || s.Ret == null || s.T == null) s = null;
            sIfaShapes[closed] = s;
            return s;
        }

        // Pure (also used by the check): is an item left out of FindAll's answer? stackFlag = the stack's own InUse flag,
        // anyInUse = some item of the stack is in use (EA's GetStackInUse is stackFlag || anyInUse).
        internal static bool IfaSkip(bool checkInUse, bool itemInUse, bool stackFlag, bool anyInUse, bool perItem)
        {
            if (!checkInUse) return false;
            if (itemInUse || stackFlag) return true;
            return !perItem && anyInUse;
        }

        // The walk for one FindAll call. fast: skip stacks whose top is not a T; perItem: invfindallitem's rule.
        internal static void IfaWalk(Inventory inv, Type t, bool checkInUse, ItemTestFunction test, object data, IList ret, bool fast, bool perItem, int[] c)
        {
            foreach (InventoryStack s in inv.InventoryItems.Values)
            {
                if (s == null || s.List == null || s.List.Count == 0) continue;
                int k = s.List.Count;
                IGameObject top = s.List[0] == null ? null : s.List[0].Object;
                Type topType = top == null ? null : top.GetType();
                bool topIsT = topType != null && t.IsAssignableFrom(topType);
                if (fast && !topIsT) { c[kIfaSaved] += checkInUse ? k * k : k; continue; }
                bool anyInUse = false;
                if (checkInUse && !s.InUse) foreach (InventoryItem it in s.List) if (it != null && it.InUse) { anyInUse = true; break; }
                if (checkInUse && fast) c[kIfaSaved] += k * k - k;
                if (checkInUse && s.InUse) continue;
                foreach (InventoryItem it in s.List)
                {
                    IGameObject o = it == null ? null : it.Object;
                    if (o == null) continue;
                    if (IfaSkip(checkInUse, it.InUse, false, anyInUse, perItem)) { if (!it.InUse && IsT(t, o, topType, topIsT)) c[kIfaItemWould]++; continue; }
                    if (!IsT(t, o, topType, topIsT)) continue;
                    if (test != null && !test(o, data)) continue;
                    ret.Add(o);
                    if (anyInUse && perItem) c[kIfaItemFixed]++;
                }
            }
        }

        static bool IsT(Type t, IGameObject o, Type topType, bool topIsT)
        {
            Type ot = o.GetType();
            return ot == topType ? topIsT : t.IsAssignableFrom(ot);
        }

        public class IfaHook
        {
            public void ApplyHook(Delegate func, bool stackItemsCanChange)
            {
                object tgt = func == null ? null : func.Target;
                Type tt = tgt == null ? null : tgt.GetType();
                if (stackItemsCanChange || tt == null || !tt.IsGenericType || tt.GetGenericTypeDefinition() != sIfaClosure) { ApplyOrig(func, stackItemsCanChange); return; }
                int[] c = PatchCounters();
                bool fast = ShortcutOn("invfindallfast"), perItem = ShortcutOn("invfindallitem");
                IfaShape sh = null;
                bool checkInUse = false;
                ItemTestFunction test = null;
                object data = null;
                IList ret = null;
                try
                {
                    sh = IfaShapeOf(tt);
                    if (sh != null)
                    {
                        checkInUse = (bool)sh.CheckInUse.GetValue(tgt);
                        test = sh.Test.GetValue(tgt) as ItemTestFunction;
                        data = sh.Data.GetValue(tgt);
                        ret = sh.Ret.GetValue(tgt) as IList;
                    }
                }
                catch (Exception) { sh = null; }
                if (sh == null || ret == null) { c[kIfaErrors]++; ApplyOrig(func, stackItemsCanChange); return; }
                Inventory inv = (Inventory)(object)this;
                if (!fast && !perItem)
                {
                    c[kIfaWould]++;
                    if (checkInUse)  // count the free copies EA hides (no other effect)
                        foreach (InventoryStack s in inv.InventoryItems.Values)
                        {
                            if (s == null || s.List == null || s.InUse) continue;
                            int free = 0; bool any = false;
                            foreach (InventoryItem it in s.List) if (it != null) { if (it.InUse) any = true; else if (it.Object != null && sh.T.IsAssignableFrom(it.Object.GetType())) free++; }
                            if (any) c[kIfaItemWould] += free;
                        }
                    ApplyOrig(func, stackItemsCanChange);
                    return;
                }
                c[kIfaFixed]++;
                IfaWalk(inv, sh.T, checkInUse, test, data, ret, fast, perItem, c);  // a test function's exception reaches the caller, as in EA
            }
            public void ApplyOrig(Delegate func, bool stackItemsCanChange) { }  // the original
        }
    }
}

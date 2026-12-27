using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.DynamicChallenges;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // evindex (tuning kEvIndex, ON by default, faster event dispatch with the same listeners called; docs/3404).
    //
    // [verified, decompiled EventTracker.ProcessEvent, EventListener.DoesEventApply, GameObject.Dispose] ProcessEvent walks
    // the listener list of the event's actor key, then the global list (key 0), and calls DoesEventApply (virtual) on every
    // listener. The base test is `e.Id == mEventId && (mTargetObject == null || e.TargetObject == mTargetObject)`; only
    // ChallengeListener overrides it. GameObject.Dispose sends kEventObjectDisposed with a null actor, so every
    // object-disposed listener sits in one global list and each disposal tests all of them, although most have a target
    // (one per active-career job, academic career, opportunity with a target object, parked car, wedding arch, makeover,
    // TV data disc) and match only their own object. A lot unload disposes ~10^4 objects.
    // Fix: a swap of ProcessEvent (installed only when the switch is on at load). For an event whose actor or global list
    // has at least kEiMin listeners, the hook keeps, per list, an index rebuilt when the list changes (List._version and
    // Count): positions of listeners whose applicability is the base test with a target, by target, and the positions of
    // all others (no target, an overriding DoesEventApply, an id that is not the bucket's). It then walks only the
    // positions of the event's target plus the others, merged in list order, so the listeners called and their order are
    // EA's. Everything else is EA's walk written out: the list is pushed on mActiveList for the walk, a listener answering
    // Remove gets CompletionEvent and EA's private RemoveListener(List, EventListener) (so evremoveskip / evthrowkeep, which
    // swap that method, see the same calls), a throw is caught and removed the same way, then the queued adds and removals
    // for lists no longer active, the empty-list clean-up, the wish-manager drain, LifeEventManager.SendLifeEvent and the
    // dynamic-challenge harness call. Each listener is read from the list at its position when it is reached, so a
    // listener replaced in place during the walk (evremoveskip's no-op listener) is seen as it is now.
    // Events with only small lists (nearly all) run EA's body unchanged.
    // Different from EA (allowed: performance beyond EA, user 2026-12-22): none in which listeners run or their order;
    // DoesEventApply is no longer called on listeners whose target is another object (it would answer false).
    //
    // Counters: [34040] would (dispatches the index would take, runtime switch off), [34041] fixed (indexed dispatches),
    // [34042] errors (before the walk: EA's body then runs), [34043] listener tests skipped, [34044] index rebuilds.
    // 34045-34049 spare. Check: EvIndexChecks.cs.
    public static partial class Fixes
    {
        const int kEiWould = 34040, kEiFixed = 34041, kEiErrors = 34042, kEiSkipped = 34043, kEiRebuilds = 34044;
        internal const int kEiMin = 12;
        static readonly int kSwEvIndex = SwSlot("evindex");
        static FieldInfo sEiListenersF, sEiActiveF, sEiAddF, sEiRemoveF, sEiDrainingF, sEiVersionF;
        static MethodInfo sEiRemoveM;
        static bool sEiReady;
        delegate void EiRemoveFn(List<EventListener> list, EventListener listener);
        static EventTracker sEiTracker;
        static EiRemoveFn sEiRemove;
        static Dictionary<ulong, Dictionary<ulong, List<EventListener>>> sEiListeners;
        static Stack<List<EventListener>> sEiActive;
        static readonly Dictionary<List<EventListener>, EiIdx> sEiIdx = new Dictionary<List<EventListener>, EiIdx>();
        static readonly Dictionary<Type, bool> sEiBaseTest = new Dictionary<Type, bool>();
        static readonly int[] sEiNone = new int[0];

        // One list's index: valid while the list's _version and Count are Ver and Count.
        internal sealed class EiIdx
        {
            public int Ver, Count;
            public int[] Others;                                   // positions always walked
            public Dictionary<object, int[]> ByTarget;             // target object -> positions (base test with that target)
        }

        static void ApplyEvIndex()
        {
            if (!ShortcutOn("evindex")) return;
            Type t = typeof(EventTracker);
            sEiListenersF = t.GetField("mListeners", kInstAll);
            sEiActiveF = t.GetField("mActiveList", kInstAll);
            sEiAddF = t.GetField("mAddList", kInstAll);
            sEiRemoveF = t.GetField("mRemoveList", kInstAll);
            sEiDrainingF = t.GetField("sCurrentlyUpdatingDreamsAndPromisesManagers", kStaticAll);
            sEiVersionF = typeof(List<EventListener>).GetField("_version", kInstAll);
            sEiRemoveM = t.GetMethod("RemoveListener", kInstAll, null, new Type[] { typeof(List<EventListener>), typeof(EventListener) }, null);
            if (sEiListenersF == null || sEiActiveF == null || sEiAddF == null || sEiRemoveF == null || sEiDrainingF == null || sEiVersionF == null || sEiRemoveM == null
                || sEiAddF.FieldType != typeof(List<Pair<List<EventListener>, EventListener>>) || sEiRemoveF.FieldType != typeof(List<Pair<List<EventListener>, EventListener>>))
            {
                AppliedLog().Add("evindex: an EventTracker or List member was not found with the expected type, not patched");
                return;
            }
            sEiReady = Patch(t, "ProcessEvent", new Type[] { typeof(Event) }, typeof(EiHook), "ProcessHook", "ProcessOrig");
        }

        // Is l's applicability EA's base test (so a listener with a target matches only events with that target)?
        static bool EiBaseTest(EventListener l)
        {
            Type ty = l.GetType();
            bool b;
            if (sEiBaseTest.TryGetValue(ty, out b)) return b;
            MethodInfo m = ty.GetMethod("DoesEventApply", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Event) }, null);
            b = m != null && m.DeclaringType == typeof(EventListener);
            sEiBaseTest[ty] = b;
            return b;
        }

        // Pure (also used by the check): merge two ascending position arrays into the walk order.
        internal static int[] EiMerge(int[] a, int[] b)
        {
            if (b == null || b.Length == 0) return a;
            if (a.Length == 0) return b;
            int[] r = new int[a.Length + b.Length];
            int i = 0, j = 0, k = 0;
            while (i < a.Length && j < b.Length) r[k++] = a[i] <= b[j] ? a[i++] : b[j++];
            while (i < a.Length) r[k++] = a[i++];
            while (j < b.Length) r[k++] = b[j++];
            return r;
        }

        // Pure: the index of one list (targets[i] null = always walked).
        internal static EiIdx EiBuild(object[] targets, int ver)
        {
            EiIdx x = new EiIdx();
            x.Ver = ver;
            x.Count = targets.Length;
            List<int> others = new List<int>();
            Dictionary<object, List<int>> by = new Dictionary<object, List<int>>();
            for (int i = 0; i < targets.Length; i++)
            {
                object tg = targets[i];
                if (tg == null) { others.Add(i); continue; }
                List<int> ps;
                if (!by.TryGetValue(tg, out ps)) by[tg] = ps = new List<int>();
                ps.Add(i);
            }
            x.Others = others.ToArray();
            x.ByTarget = new Dictionary<object, int[]>(by.Count);
            foreach (KeyValuePair<object, List<int>> kv in by) x.ByTarget[kv.Key] = kv.Value.ToArray();
            return x;
        }

        static EiIdx EiIndexOf(List<EventListener> list, ulong id)
        {
            int ver = (int)sEiVersionF.GetValue(list);
            EiIdx x;
            if (sEiIdx.TryGetValue(list, out x) && x.Ver == ver && x.Count == list.Count) return x;
            object[] targets = new object[list.Count];
            for (int i = 0; i < targets.Length; i++)
            {
                EventListener l = list[i];
                if (l != null && (ulong)l.EventId == id && l.TargetObject != null && EiBaseTest(l)) targets[i] = l.TargetObject;
            }
            if (sEiIdx.Count > 4096) sEiIdx.Clear();   // lists dropped by the tracker are not seen; keep the table bounded
            sEiIdx[list] = x = EiBuild(targets, ver);
            PatchCounters()[kEiRebuilds]++;
            return x;
        }

        static void EiBindTracker(EventTracker t)
        {
            if (object.ReferenceEquals(t, sEiTracker)) return;
            sEiListeners = (Dictionary<ulong, Dictionary<ulong, List<EventListener>>>)sEiListenersF.GetValue(t);
            sEiActive = (Stack<List<EventListener>>)sEiActiveF.GetValue(t);
            sEiRemove = (EiRemoveFn)Bind(typeof(EiRemoveFn), t, sEiRemoveM); // bind-ok: EA's private RemoveListener (or the swap on it)
            sEiIdx.Clear();
            sEiTracker = t;
        }

        // The walk of one list, EA's order and handling, with the index.
        static void EiWalk(List<EventListener> list, EiIdx x, Event e)
        {
            int[] mine = null;
            object tg = e.TargetObject;
            if (tg != null) x.ByTarget.TryGetValue(tg, out mine);
            int[] order = EiMerge(x.Others, mine ?? sEiNone);
            PatchCounters()[kEiSkipped] += x.Count - order.Length;
            sEiActive.Push(list);
            try
            {
                for (int k = 0; k < order.Length; k++)
                {
                    int p = order[k];
                    if (p >= list.Count) continue;
                    EventListener l = list[p];
                    try
                    {
                        if (l.DoesEventApply(e) && l.ProcessEvent(e) == ListenerAction.Remove)
                        {
                            l.CompletionEvent = e;
                            sEiRemove(list, l);
                        }
                    }
                    catch (Exception)
                    {
                        sEiRemove(list, l);
                    }
                }
            }
            finally { sEiActive.Pop(); }
        }

        static void EiFlush(List<Pair<List<EventListener>, EventListener>> q, bool add)
        {
            if (q == null) return;
            int count = q.Count, i = 0;
            while (i < count)
            {
                List<EventListener> first = q[i].First;
                if (sEiActive.Contains(first)) { i++; continue; }
                if (add) first.Add(q[i].Second); else first.Remove(q[i].Second);
                q.RemoveAt(i);
                count--;
            }
        }

        static void EiDispatch(EventTracker t, Event e, Dictionary<ulong, List<EventListener>> byKey)
        {
            ulong id = (ulong)e.Id;
            ulong key = e.Key;
            while (true)
            {
                List<EventListener> list;
                if (byKey.TryGetValue(key, out list))
                {
                    if (list.Count >= kEiMin) EiWalk(list, EiIndexOf(list, id), e);
                    else EiWalk(list, EiBuild(new object[list.Count], 0), e);   // small list: every position, as EA
                    EiFlush((List<Pair<List<EventListener>, EventListener>>)sEiAddF.GetValue(t), true);
                    EiFlush((List<Pair<List<EventListener>, EventListener>>)sEiRemoveF.GetValue(t), false);
                    if (list.Count == 0)
                    {
                        byKey.Remove(key);
                        sEiIdx.Remove(list);
                        if (byKey.Count == 0) sEiListeners.Remove(id);
                    }
                }
                if (key == 0) break;
                key = 0;
            }
            if (!(bool)sEiDrainingF.GetValue(null) && DreamsAndPromisesManager.sNeedToUpdateList.Count > 0)
            {
                try
                {
                    sEiDrainingF.SetValue(null, true);
                    List<DreamsAndPromisesManager> need = DreamsAndPromisesManager.sNeedToUpdateList;
                    while (need.Count > 0)
                    {
                        need[0].Update();
                        need.Remove(need[0]);
                    }
                }
                finally { sEiDrainingF.SetValue(null, false); }
            }
            LifeEventManager.SendLifeEvent(e);
            DynamicChallengeManager.Instance.RunTestHarnessFunctions(e);
        }

        // Is one of the event's two lists big enough to index?
        static bool EiBig(Dictionary<ulong, List<EventListener>> byKey, ulong key)
        {
            List<EventListener> l;
            if (byKey.TryGetValue(0, out l) && l.Count >= kEiMin) return true;
            return key != 0 && byKey.TryGetValue(key, out l) && l.Count >= kEiMin;
        }

        public class EiHook
        {
            public void ProcessHook(Event e)
            {
                Dictionary<ulong, List<EventListener>> byKey = null;
                EventTracker t = (EventTracker)(object)this;
                try
                {
                    if (sEiReady && e != null && !OnWorker())
                    {
                        EiBindTracker(t);
                        if (sEiListeners != null && sEiListeners.TryGetValue((ulong)e.Id, out byKey) && EiBig(byKey, e.Key))
                        {
                            if (!SwOn(kSwEvIndex)) { PatchCounters()[kEiWould]++; byKey = null; }
                        }
                        else byKey = null;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEiErrors]++; byKey = null; }
                if (byKey == null) { ProcessOrig(e); return; }
                PatchCounters()[kEiFixed]++;
                EiDispatch(t, e, byKey);
            }
            public void ProcessOrig(Event e) { } // receives EventTracker.ProcessEvent's body (or the eventcost hook stacked on it)
        }
    }
}

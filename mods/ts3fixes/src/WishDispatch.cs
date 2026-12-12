using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // wishdispatchshadow (docs/924 §4 step 2, §5.13: M1 shadow). Default off, log and count only: no game state changes
    // for any Sim, so no hh switch. Nothing is saved; all state is dropped at a world load and when the switch goes off.
    //
    // M1 wants one listener per (wish manager, event type) that calls the manager's own active nodes from an index. This
    // builds that index beside EA's listeners and compares, per event:
    //   EA side:    every ActiveDreamNode.RunFeedbackFunction call (the callback of the node's own EventTracker listener),
    //               seen through Wishes86's hook (one patch per method);
    //   index side: the active nodes (mActiveNodes) of the event actor's manager whose trigger is the event id, in add
    //               order, plus the third-party nodes (IsSatisfiableByThirdParty, EA's key 0) of every known manager.
    // The index of a manager is rebuilt lazily: AddActiveNode (hooked here) marks it, and a changed mActiveNodes.Count
    // (a removal) is seen at the next use. One event = one frame, opened and closed in EventCost's
    // EventTracker.ProcessEvent hook (one patch per method). A call finds its frame by the Event object, not by a stack:
    // ProcessEvent can yield in the manager update it ends with, and another task's events then interleave.
    // Classes: WishDispatchCore. Counters 9208-9227 (kWdBase + n, names in sWdNames). Check: WishDispatchShadowCheck.
    // shortcut: the order compare covers the actor's own nodes only, not the third-party lists (their order across
    // managers is not defined yet); add it when M1 live fixes that order.
    // shortcut: a listener waiting in EventTracker.mAddList (added inside a nested dispatch of its own list) reads as
    // "lost listener"; split it off if that class ever shows examples.
    public static partial class Fixes
    {
        const int kWdBase = 9208;
        const int kWdMaxManagers = 256, kWdMaxFrames = 64, kWdMaxExamples = 5;
        static readonly int kSwWishDispatch = SwSlot("wishdispatchshadow");
        static readonly string[] sWdNames = { "events compared", "EA calls", "index calls", "matches", "duplicate call", "late add",
            "orphan, twin held", "orphan, no twin", "orphan, no manager", "UNEXPLAINED not in index", "index-only not listening",
            "index-only lost listener", "index-only other actor key", "UNEXPLAINED index-only uncalled", "order, repeatable re-armed",
            "UNEXPLAINED order", "errors", "calls outside a dispatch", "index rebuilds", "frames dropped" };

        sealed class WdIndex
        {
            public int Count, BuiltSeq;
            public bool Dirty, Dead;
            public Dictionary<int, List<ActiveDreamNode>> Own = new Dictionary<int, List<ActiveDreamNode>>();
            public Dictionary<int, List<ActiveDreamNode>> Third = new Dictionary<int, List<ActiveDreamNode>>();
        }

        sealed class WdFrame
        {
            public Event E;
            public int Seq;
            public List<ActiveDreamNode> Own, Third, Called;
            public bool AnyCall;
        }

        static Dictionary<DreamsAndPromisesManager, WdIndex> sWdIndex = new Dictionary<DreamsAndPromisesManager, WdIndex>();
        static readonly List<WdFrame> sWdOpen = new List<WdFrame>();
        static readonly Dictionary<int, List<string>> sWdExamples = new Dictionary<int, List<string>>();
        static readonly FieldInfo sWdListener = typeof(ActiveDreamNode).GetField("mEventListener", kInstAll);
        static readonly FieldInfo sWdTracker = typeof(EventTracker).GetField("mListeners", kInstAll);
        static int sWdSeq;
        static bool sWdWasOn;

        static void ApplyWishDispatch()
        {
            Patch(typeof(DreamsAndPromisesManager), "AddActiveNode", new Type[] { typeof(ActiveNodeBase) }, typeof(WdAddHook), "AddHook", "AddOrig");
            World.OnWorldLoadStartedEventHandler += delegate { WdClear(); sWdExamples.Clear(); };
        }

        public class WdAddHook
        {
            public void AddHook(ActiveNodeBase node)
            {
                AddOrig(node);
                if (sWdIndex.Count == 0) return;  // switch off, or nothing indexed yet
                WdIndex ix = null;
                if (sWdIndex.TryGetValue((DreamsAndPromisesManager)(object)this, out ix)) ix.Dirty = true;
            }
            public void AddOrig(ActiveNodeBase node) { } // receives DreamsAndPromisesManager.AddActiveNode(ActiveNodeBase)
        }

        static void WdClear()
        {
            sWdIndex.Clear();
            sWdOpen.Clear();
            sWdWasOn = false;
        }

        static void WdRebuild(DreamsAndPromisesManager m, WdIndex ix)
        {
            ix.Own.Clear();
            ix.Third.Clear();
            ix.Dirty = false;
            ix.BuiltSeq = ++sWdSeq;
            PatchCounters()[kWdBase + 18]++;
            Sim a = m.Actor;
            ICollection<ActiveNodeBase> act = m.ActiveNodes;
            ix.Dead = a == null || a.HasBeenDestroyed || a.DreamsAndPromisesManager != m || act == null;
            ix.Count = act == null ? 0 : act.Count;
            if (ix.Dead) return;
            foreach (ActiveNodeBase b in act)
            {
                ActiveDreamNode n = b as ActiveDreamNode;
                DreamNodeInstance ni = n == null ? null : n.NodeInstance;
                if (ni == null || ni.Primitive == null) continue;
                Dictionary<int, List<ActiveDreamNode>> map = ni.Primitive.IsSatisfiableByThirdParty ? ix.Third : ix.Own;
                int id = (int)ni.TriggerEvent;
                List<ActiveDreamNode> l = null;
                if (!map.TryGetValue(id, out l)) { l = new List<ActiveDreamNode>(); map[id] = l; }
                l.Add(n);
            }
        }

        static void WdFresh(DreamsAndPromisesManager m, WdIndex ix)
        {
            if (ix.Dirty) { WdRebuild(m, ix); return; }
            ICollection<ActiveNodeBase> act = m.ActiveNodes;
            if ((act == null ? 0 : act.Count) != ix.Count) WdRebuild(m, ix);
        }

        // The current index of a manager. Never called while sWdIndex is enumerated (it can add a key).
        static WdIndex WdGet(DreamsAndPromisesManager m)
        {
            WdIndex ix = null;
            if (sWdIndex.TryGetValue(m, out ix)) { WdFresh(m, ix); return ix; }
            if (sWdIndex.Count >= kWdMaxManagers) sWdIndex.Clear();
            ix = new WdIndex();
            sWdIndex[m] = ix;
            WdRebuild(m, ix);
            return ix;
        }

        static bool WdHas(List<ActiveDreamNode> list, ActiveDreamNode n)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], n)) return true;
            return false;
        }

        static void WdExample(int slot, ActiveDreamNode n, Event e, string cause)
        {
            List<string> l = null;
            if (!sWdExamples.TryGetValue(slot, out l)) { l = new List<string>(); sWdExamples[slot] = l; }
            if (l.Count >= kWdMaxExamples) return;
            string name = "?";
            try { DreamNodeInstance ni = n.NodeInstance; name = ni != null && ni.Primitive != null ? ni.Primitive.Name : n.PrimitiveId.ToString(); }
            catch (Exception) { }
            l.Add(name + "/" + (e != null ? e.Id.ToString() : "?") + "/" + cause);
        }

        // EventCost's ProcessEvent hook, before EA's body. null = switch off.
        static object WdBegin(Event e)
        {
            WvEventBegin();  // wishdispatchhh (WishDispatchLive.cs): the switch, and edits that waited for a dispatch
            if (!SwOn(kSwWishDispatch)) { if (sWdWasOn) WdClear(); return null; }
            if (sWvLive) { PatchCounters()[kWvBase + 17]++; return null; }  // M1 live: EA's per-node listeners are gone, nothing to compare
            sWdWasOn = true;
            try
            {
                if (sWdOpen.Count >= kWdMaxFrames) { sWdOpen.RemoveAt(0); PatchCounters()[kWdBase + 19]++; }  // a task that never came back
                WdFrame f = new WdFrame();
                f.E = e;
                int id = (int)e.Id;
                List<ActiveDreamNode> l = null;
                Sim a = e.Actor as Sim;
                DreamsAndPromisesManager m = a == null ? null : a.DreamsAndPromisesManager;
                if (m != null && WdGet(m).Own.TryGetValue(id, out l)) f.Own = new List<ActiveDreamNode>(l);
                foreach (KeyValuePair<DreamsAndPromisesManager, WdIndex> kv in sWdIndex)
                {
                    WdFresh(kv.Key, kv.Value);  // rebuilds in place: the dictionary itself is not changed
                    if (!kv.Value.Third.TryGetValue(id, out l)) continue;
                    if (f.Third == null) f.Third = new List<ActiveDreamNode>();
                    f.Third.AddRange(l);
                }
                f.Seq = sWdSeq;
                sWdOpen.Add(f);
                return f;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWdBase + 16]++; return null; }
        }

        // Wishes86's RunFeedbackFunction hook, before EA's body: EA's listener called this node for e.
        static void WdCalled(object self, Event e)
        {
            if (!SwOn(kSwWishDispatch) || sWvLive) return;
            try
            {
                ActiveDreamNode n = self as ActiveDreamNode;
                if (n == null || e == null) return;
                int[] c = PatchCounters();
                WdFrame f = null;
                for (int i = sWdOpen.Count - 1; i >= 0; i--) if (ReferenceEquals(sWdOpen[i].E, e)) { f = sWdOpen[i]; break; }
                if (f == null) { c[kWdBase + 17]++; return; }
                c[kWdBase + 1]++;
                f.AnyCall = true;
                bool inSnap = WdHas(f.Own, n) || WdHas(f.Third, n), hasMgr = false, inNow = false, changed = false, twin = false;
                if (!inSnap)
                {
                    Sim o = n.Owner;
                    DreamsAndPromisesManager m = o == null ? null : o.DreamsAndPromisesManager;
                    hasMgr = m != null;
                    if (hasMgr)
                    {
                        bool firstSeen = !sWdIndex.ContainsKey(m);
                        WdIndex ix = WdGet(m);
                        int id = (int)e.Id;
                        List<ActiveDreamNode> l = null;
                        bool third = ix.Third.TryGetValue(id, out l) && WdHas(l, n);
                        inNow = third || (ix.Own.TryGetValue(id, out l) && WdHas(l, n));
                        changed = ix.BuiltSeq > f.Seq;
                        if (third && firstSeen)
                        {
                            // a third-party node of a manager the shared index had not met yet: the index was short, not EA
                            inSnap = true;
                            if (f.Third == null) f.Third = new List<ActiveDreamNode>();
                            f.Third.Add(n);
                        }
                        else if (!inNow)
                        {
                            DreamNodeInstance ni = n.NodeInstance;
                            if (ix.Third.TryGetValue(id, out l)) foreach (ActiveDreamNode x in l) if (ReferenceEquals(x.NodeInstance, ni)) twin = true;
                            if (ix.Own.TryGetValue(id, out l)) foreach (ActiveDreamNode x in l) if (ReferenceEquals(x.NodeInstance, ni)) twin = true;
                        }
                    }
                }
                int cls = WishDispatchCore.EaCall(inSnap, WdHas(f.Called, n), hasMgr, inNow, changed, twin);
                c[kWdBase + 3 + cls]++;  // slots 3..9 follow WishDispatchCore's EaCall classes
                if (cls == WishDispatchCore.Match)
                {
                    if (f.Called == null) f.Called = new List<ActiveDreamNode>();
                    f.Called.Add(n);
                }
                else WdExample(3 + cls, n, e, sWdNames[3 + cls]);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWdBase + 16]++; }
        }

        static void WdIndexOnly(WdFrame f, List<ActiveDreamNode> snap, int[] c)
        {
            if (snap == null) return;
            int id = (int)f.E.Id;
            foreach (ActiveDreamNode n in snap)
            {
                if (WdHas(f.Called, n)) { c[kWdBase + 2]++; continue; }
                Sim o = n.Owner;
                DreamsAndPromisesManager m = o == null ? null : o.DreamsAndPromisesManager;
                bool inNow = false, completed = false, applies = false, registered = false, sameKey = false;
                List<ActiveDreamNode> l = null;
                if (m != null)
                {
                    WdIndex ix = WdGet(m);
                    inNow = (ix.Own.TryGetValue(id, out l) && WdHas(l, n)) || (ix.Third.TryGetValue(id, out l) && WdHas(l, n));
                }
                EventListener el = sWdListener == null ? null : sWdListener.GetValue(n) as EventListener;
                if (el != null)
                {
                    completed = el.IsCompleted;
                    applies = el.DoesEventApply(f.E);
                    registered = WvListening(el);  // in the tracker, or in the M1 index (wishdispatchhh)
                    ulong key = el.Key;
                    sameKey = key == 0 || key == f.E.Key;
                }
                int cls = WishDispatchCore.IndexOnly(inNow, el != null, completed, applies, registered, sameKey);
                c[kWdBase + 10 + cls]++;  // slots 10..13 follow WishDispatchCore's IndexOnly classes
                if (cls == WishDispatchCore.NotListening) continue;
                c[kWdBase + 2]++;  // M1 would call it
                WdExample(10 + cls, n, f.E, sWdNames[10 + cls]);
            }
        }

        // EventCost's ProcessEvent hook, after EA's body (also after the manager updates EA drains there).
        static void WdEnd(object frame)
        {
            WvEventEnd();  // wishdispatchhh: a nested event that ends leaves its lists settled
            WdFrame f = frame as WdFrame;
            if (f == null) return;
            try
            {
                if (!sWdOpen.Remove(f)) return;  // cleared (switch off, world load) or dropped while the event ran
                if (f.Own == null && f.Third == null && !f.AnyCall) return;
                int[] c = PatchCounters();
                c[kWdBase]++;
                WdIndexOnly(f, f.Own, c);
                WdIndexOnly(f, f.Third, c);
                int at = WishDispatchCore.FirstOutOfOrder(f.Called, f.Own);
                if (at < 0) return;
                // a repeatable node re-adds its listener each time it re-arms (Reset -> ResetListener), so EA calls it
                // after nodes added later: the same compare without repeatable nodes tells that cause from any other
                List<ActiveDreamNode> ea = new List<ActiveDreamNode>(), own = new List<ActiveDreamNode>();
                foreach (ActiveDreamNode n in f.Called) if (!n.IsRepeatable) ea.Add(n);
                foreach (ActiveDreamNode n in f.Own) if (!n.IsRepeatable) own.Add(n);
                int slot = WishDispatchCore.FirstOutOfOrder(ea, own) < 0 ? 14 : 15;
                c[kWdBase + slot]++;
                WdExample(slot, f.Own[at], f.E, sWdNames[slot]);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWdBase + 16]++; }
        }

        // reflect_call Ts3Fixes.Fixes.WishDispatchShadowCheck: one line. Reads only (with the switch off it builds its
        // indexes in a throwaway table). "verdict: MATCH" = events were compared and no UNEXPLAINED class counted, no errors.
        public static string WishDispatchShadowCheck()
        {
            bool on = ShortcutOn("wishdispatchshadow");
            int[] c = PatchCounters();
            System.Text.StringBuilder b = new System.Text.StringBuilder("wishdispatchshadow ").Append(on ? "on" : "off");
            if (sWvLive) b.Append(" (wishdispatchhh live: no compare; ").Append(sWvWhere.Count).Append(" wish listeners are in the M1 index, not in the tracker)");
            Dictionary<DreamsAndPromisesManager, WdIndex> keep = sWdIndex;
            if (!on) sWdIndex = new Dictionary<DreamsAndPromisesManager, WdIndex>();
            try
            {
                int total = 0, wish = 0, orphan = 0, nodes = 0, listening = 0, keys = 0, managers = 0;
                EventTracker et = EventTracker.Instance;
                Dictionary<ulong, Dictionary<ulong, List<EventListener>>> all = et == null || sWdTracker == null ? null
                    : sWdTracker.GetValue(et) as Dictionary<ulong, Dictionary<ulong, List<EventListener>>>;
                if (all == null) b.Append("; EventTracker.mListeners not found");
                else foreach (KeyValuePair<ulong, Dictionary<ulong, List<EventListener>>> ev in all)
                    {
                        if (ev.Value == null) continue;
                        foreach (KeyValuePair<ulong, List<EventListener>> kv in ev.Value)
                        {
                            if (kv.Value == null) continue;
                            foreach (EventListener el in kv.Value)
                            {
                                total++;
                                DelegateListener dl = el as DelegateListener;
                                ActiveDreamNode n = dl == null || dl.Delegate == null ? null : dl.Delegate.Target as ActiveDreamNode;
                                if (n == null) continue;
                                wish++;
                                Sim o = n.Owner;
                                DreamsAndPromisesManager m = o == null ? null : o.DreamsAndPromisesManager;
                                List<ActiveDreamNode> l = null;
                                WdIndex ix = m == null ? null : WdGet(m);  // also makes every manager with a listener known to the shared index
                                if (ix == null || !((ix.Own.TryGetValue((int)ev.Key, out l) && WdHas(l, n)) || (ix.Third.TryGetValue((int)ev.Key, out l) && WdHas(l, n)))) orphan++;
                            }
                        }
                    }
                Dictionary<int, bool> third = new Dictionary<int, bool>();
                List<DreamsAndPromisesManager> dead = new List<DreamsAndPromisesManager>();
                foreach (KeyValuePair<DreamsAndPromisesManager, WdIndex> kv in sWdIndex)
                {
                    WdFresh(kv.Key, kv.Value);
                    if (kv.Value.Dead) { dead.Add(kv.Key); continue; }
                    managers++;
                    keys += kv.Value.Own.Count;
                    foreach (int id in kv.Value.Third.Keys) third[id] = true;
                    foreach (Dictionary<int, List<ActiveDreamNode>> map in new Dictionary<int, List<ActiveDreamNode>>[] { kv.Value.Own, kv.Value.Third })
                        foreach (List<ActiveDreamNode> l in map.Values)
                            foreach (ActiveDreamNode n in l)
                            {
                                nodes++;
                                if (sWdListener != null && sWdListener.GetValue(n) != null) listening++;
                            }
                }
                foreach (DreamsAndPromisesManager m in dead) sWdIndex.Remove(m);
                b.Append("; listeners now: tracker ").Append(total).Append(", wish nodes ").Append(wish).Append(" (not in their manager's index ").Append(orphan)
                    .Append("); index now: managers ").Append(managers).Append(", active wish nodes ").Append(nodes).Append(", with a listener ").Append(listening)
                    .Append(", M1 listeners (manager x event + third-party events) ").Append(keys + third.Count);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { b.Append("; totals failed: ").Append(ex.GetType().Name); }
            finally { if (!on) sWdIndex = keep; }
            long unexplained = 0;
            b.Append("; feedback hook ").Append(sW86FMissing.Length == 0 ? "ok" : "MISSING").Append("; counters:");
            for (int i = 0; i < sWdNames.Length; i++)
            {
                int v = c != null && c.Length > kWdBase + i ? c[kWdBase + i] : -1;
                if (i == 9 || i == 13 || i == 15 || i == 16) unexplained += v;
                b.Append(' ').Append(kWdBase + i).Append(' ').Append(sWdNames[i]).Append('=').Append(v).Append(i + 1 < sWdNames.Length ? "," : "");
            }
            b.Append("; open frames ").Append(sWdOpen.Count);
            b.Append("; verdict: ").Append(WishDispatchCore.Verdict(c != null && c.Length > kWdBase ? c[kWdBase] : 0, unexplained)).Append("; examples (primitive/event/cause):");
            foreach (KeyValuePair<int, List<string>> kv in sWdExamples)
                foreach (string s in kv.Value) b.Append(' ').Append(s).Append(';');
            return b.ToString();
        }
    }
}

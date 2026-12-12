using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // wishdispatchhh (docs/924 §4 step 3, §5.16: M1 live). Default off. hh: an orphan (a listening node its manager no
    // longer holds) is not called any more, so a wish EA would complete unseen, and the children it would roll, can differ.
    //
    // EA: every armed wish node owns one EventTracker listener (ActiveDreamNode.ResetListener). Switch on: the node keeps
    // a listener object of the same class in mEventListener (IsComplete, CompletionEvent, OnLoadFixup and a save read it),
    // but the object is filed in an index here, not in the tracker: one list per (event id, actor key), key 0 for
    // third-party nodes, as EA files them. The tracker holds one listener per list (WvSlot.OnEvent), added with the first
    // node and removed when the list is empty. That listener runs EA's own loop over the list (WishDispatchCore.Dispatch):
    // DoesEventApply, ProcessEvent (the node's RunFeedbackFunction, so the wishfeedbackkeep hook still runs), Remove sets
    // CompletionEvent and takes the listener out, any exception takes it out. Edits made while EventTracker dispatches the
    // tracker list that holds the slot's listener wait, as EA's mAddList / mRemoveList make them wait (WvBusy).
    // Hooks: ActiveDreamNode.ResetListener and RemoveListenerFromTracker (two new swaps); the event ends ride on
    // EventCost's ProcessEvent hook through WdBegin / WdEnd. Orphans are judged every 4096 events against each owner's
    // mActiveNodes (WvJudgeOrphans), not per call: per call, the shadow's index rebuilt a manager's index after every
    // AddActiveNode and made each event ~25% slower than EA's (event_cost, queue wish-m1live-1212c).
    // State follows the EventTracker instance (a new one per world) and the switch (WvSync): on moves every tracker
    // listener that is its node's current listener into the index, off puts every indexed listener back with
    // EventTracker.AddListener (the same object: a fresh one would lose nothing here, but the object is the node's state).
    // Counters 9240-9259 (kWvBase + n, names in sWvNames). Check: WishDispatchLiveCheck. Rules: WishDispatchCore.
    // shortcut: a listener waiting in EventTracker.mAddList at the on-migration stays EA's until its node re-arms.
    // shortcut: a completed listener is dropped uncalled (EA would call it again only in a nested dispatch of its own list).
    public static partial class Fixes
    {
        const int kWvBase = 9240;
        static readonly int kSwWishLive = SwSlot("wishdispatchhh");
        static readonly string[] sWvNames = { "nodes indexed", "nodes taken out (RemoveListenerFromTracker)", "manager listeners added",
            "manager listeners removed", "events dispatched", "node calls", "Remove results", "exceptions, listener dropped",
            "orphan calls avoided", "not for this event's target", "migrations on", "listeners moved to the index", "migrations off",
            "listeners moved back to EA", "left with EA at a migration", "edits that waited for a dispatch", "lists the tracker dropped",
            "shadow events skipped", "errors", "state drops (new EventTracker)" };

        sealed class WvSlot
        {
            public ulong Id, Key;
            public readonly WishDispatchCore.LiveList List = new WishDispatchCore.LiveList();
            public EventListener Mgr;
            public Sim Owner;
            public bool Queued, Closed;
            public ListenerAction OnEvent(Event e) { return WvDispatch(this, e); }
        }

        static readonly Dictionary<ulong, Dictionary<ulong, WvSlot>> sWvSlots = new Dictionary<ulong, Dictionary<ulong, WvSlot>>();  // event id -> key -> slot
        static readonly Dictionary<EventListener, WvSlot> sWvWhere = new Dictionary<EventListener, WvSlot>();  // every indexed listener
        static readonly Dictionary<EventListener, bool> sWvOrphans = new Dictionary<EventListener, bool>();  // judged at the sweep
        static readonly List<WvSlot> sWvPending = new List<WvSlot>();
        static readonly FieldInfo sWvActiveF = typeof(EventTracker).GetField("mActiveList", kInstAll);
        static readonly WishDispatchCore.Step sWvStep = WvStep;
        static EventTracker sWvTracker;
        static Dictionary<ulong, Dictionary<ulong, List<EventListener>>> sWvLists;
        static Stack<List<EventListener>> sWvActive;
        static bool sWvLive, sWvReady;
        static int sWvTick, sWvInStep;
        static string sWvMissing = "not applied";

        static void ApplyWishDispatchLive()
        {
            sWvMissing = ((sWdListener == null ? "mEventListener " : "") + (sWdTracker == null ? "mListeners " : "") + (sWvActiveF == null ? "mActiveList " : "")
                + (sW86FRun == null ? "RunFeedbackFunction" : "")).Trim();
            if (sWvMissing.Length > 0) { AppliedLog().Add("wishdispatchhh: not found: " + sWvMissing); return; }
            // both or nothing: with only one of the two, a node could stay in the index after EA removed its listener
            bool a = Patch(typeof(ActiveDreamNode), "ResetListener", Type.EmptyTypes, typeof(WvNodeHook), "ResetHook", "ResetOrig");
            bool b = a && Patch(typeof(ActiveDreamNode), "RemoveListenerFromTracker", Type.EmptyTypes, typeof(WvNodeHook), "RemoveHook", "RemoveOrig");
            sWvReady = a && b;
            if (!sWvReady) sWvMissing = "hook refused";
        }

        public class WvNodeHook
        {
            public void ResetHook()
            {
                if (!WvReset(this)) ResetOrig();
            }
            public void ResetOrig() { }  // receives ActiveDreamNode.ResetListener

            public void RemoveHook()
            {
                if (!WvRemoved(this)) RemoveOrig();
            }
            public void RemoveOrig() { }  // receives ActiveDreamNode.RemoveListenerFromTracker
        }

        // "Is this node listening": its listener object is in EventTracker's lists or in the M1 index.
        static bool WvListening(EventListener el)
        {
            return el != null && (sWvWhere.ContainsKey(el) || EventTracker.ContainsListener(el));
        }

        // The indexed listeners (leak census, dead-owner pass): the wish listeners EventTracker no longer lists.
        public static System.Collections.IList WishDispatchLiveListeners()
        {
            return new List<EventListener>(sWvWhere.Keys);
        }

        static void WvClear()
        {
            sWvSlots.Clear();
            sWvWhere.Clear();
            sWvOrphans.Clear();
            sWvPending.Clear();
            sWvLive = false;
        }

        // Follows the EventTracker instance and the switch. true = live.
        static bool WvSync()
        {
            EventTracker et = EventTracker.Instance;
            if (!ReferenceEquals(et, sWvTracker))
            {
                // a new world: EA's lists are gone with the old tracker, and so is the index
                if (sWvWhere.Count > 0 || sWvSlots.Count > 0) PatchCounters()[kWvBase + 19]++;
                WvClear();
                sWvTracker = et;
                sWvLists = et == null || sWdTracker == null ? null : sWdTracker.GetValue(et) as Dictionary<ulong, Dictionary<ulong, List<EventListener>>>;
                sWvActive = et == null || sWvActiveF == null ? null : sWvActiveF.GetValue(et) as Stack<List<EventListener>>;
            }
            bool want = sWvReady && sWvLists != null && sWvActive != null && SwOn(kSwWishLive);
            if (want != sWvLive)
            {
                try { if (want) WvMigrateOn(); else WvMigrateOff(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWvBase + 18]++; }
            }
            return sWvLive;
        }

        // EventTracker is dispatching the tracker list that holds (or will hold) this slot's listener.
        static bool WvBusy(WvSlot s)
        {
            Dictionary<ulong, List<EventListener>> byKey = null;
            List<EventListener> l = null;
            return sWvLists.TryGetValue(s.Id, out byKey) && byKey.TryGetValue(s.Key, out l) && sWvActive.Contains(l);
        }

        static void WvQueue(WvSlot s)
        {
            if (s.Queued || !s.List.HasPending) return;
            s.Queued = true;
            sWvPending.Add(s);
            PatchCounters()[kWvBase + 15]++;
        }

        static void WvCloseIfEmpty(WvSlot s)
        {
            if (s.Closed || s.List.Items.Count > 0 || s.List.HasPending) return;
            s.Closed = true;
            EventTracker.RemoveListener(s.Mgr);  // when that fails (the owner lost its id) OnEvent answers Remove
            Dictionary<ulong, WvSlot> byKey = null;
            if (sWvSlots.TryGetValue(s.Id, out byKey) && byKey.Remove(s.Key) && byKey.Count == 0) sWvSlots.Remove(s.Id);
            PatchCounters()[kWvBase + 3]++;
        }

        // Both ends of every ProcessEvent (WdBegin / WdEnd), and before an edit: waiting edits of a list EventTracker has
        // stopped dispatching are applied, where EA applies its own after the list's loop.
        static void WvSettle()
        {
            for (int i = sWvPending.Count - 1; i >= 0; i--)
            {
                WvSlot s = sWvPending[i];
                if (!s.List.Settle(WvBusy(s))) continue;
                sWvPending.RemoveAt(i);
                s.Queued = false;
                WvCloseIfEmpty(s);
            }
        }

        // EventTracker.RemoveSimReferences (Sim.Dispose) drops every list filed under the Sim, the slot's listener with it.
        // Under EA the node listeners of that list are gone the same way: the slot goes, its listeners stay with their
        // nodes as "lost" listeners (not listening), and nothing here keeps the disposed Sim reachable.
        static void WvSweep()
        {
            List<WvSlot> gone = null;
            foreach (Dictionary<ulong, WvSlot> byKey in sWvSlots.Values)
                foreach (WvSlot s in byKey.Values)
                    if (s.Key != 0 && s.List.Depth == 0 && !s.List.HasPending && !WvBusy(s) && !EventTracker.ContainsListener(s.Mgr))
                    {
                        if (gone == null) gone = new List<WvSlot>();
                        gone.Add(s);
                    }
            if (gone == null) return;
            foreach (WvSlot s in gone)
            {
                foreach (object o in s.List.Items) sWvWhere.Remove((EventListener)o);
                s.List.Clear();
                PatchCounters()[kWvBase + 16]++;
                WvCloseIfEmpty(s);
            }
        }

        static void WvEventBegin()
        {
            try
            {
                if (WvSync() && (++sWvTick & 4095) == 0) { WvSweep(); WvJudgeOrphans(); }
                if (sWvPending.Count > 0) WvSettle();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWvBase + 18]++; }
        }

        static void WvEventEnd()
        {
            if (sWvPending.Count == 0) return;
            try { WvSettle(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWvBase + 18]++; }
        }

        static void WvAdd(EventListener el)
        {
            ulong id = (ulong)el.EventId, key = el.Key;
            int[] c = PatchCounters();
            Dictionary<ulong, WvSlot> byKey = null;
            WvSlot s = null;
            if (!sWvSlots.TryGetValue(id, out byKey)) { byKey = new Dictionary<ulong, WvSlot>(); sWvSlots[id] = byKey; }
            if (!byKey.TryGetValue(key, out s))
            {
                s = new WvSlot();
                s.Id = id; s.Key = key;
                s.Owner = key == 0 ? null : el.ScriptObject as Sim;  // key 0: no owner, or an owner without an id: EA's key-0 list
                byKey[key] = s;
                s.Mgr = EventTracker.AddListener(el.EventId, s.OnEvent, s.Owner);
                c[kWvBase + 2]++;
            }
            bool busy = WvBusy(s);
            if (!busy && s.List.Settle(false) && s.List.Items.Count > 0 && !EventTracker.ContainsListener(s.Mgr))
            {
                // EventTracker.RemoveSimReferences dropped the owner's lists: under EA these listeners are gone too
                foreach (object o in s.List.Items) sWvWhere.Remove((EventListener)o);
                s.List.Clear();
                s.Mgr = EventTracker.AddListener(el.EventId, s.OnEvent, s.Owner);
                c[kWvBase + 16]++;
                c[kWvBase + 2]++;
            }
            s.List.Add(el, busy);
            sWvWhere[el] = s;
            c[kWvBase]++;
            WvQueue(s);
        }

        static bool WvDrop(EventListener el)
        {
            WvSlot s = null;
            if (!sWvWhere.TryGetValue(el, out s)) return false;
            sWvWhere.Remove(el);
            s.List.Remove(el, WvBusy(s));
            PatchCounters()[kWvBase + 1]++;
            if (s.List.HasPending) WvQueue(s); else WvCloseIfEmpty(s);
            return true;
        }

        // ResetListener, switch on. EA: RemoveListenerFromTracker, then a new DelegateListener(trigger, RunFeedbackFunction,
        // owner or null for a third-party primitive) added to the tracker. Here the same object goes to the index.
        static bool WvReset(object self)
        {
            EventListener el = null;
            try
            {
                if (!WvSync()) return false;
                ActiveDreamNode n = self as ActiveDreamNode;
                DreamNodeInstance ni = n == null ? null : n.NodeInstance;
                if (ni == null || ni.Primitive == null) return false;  // EA's own path throws here, after its remove
                n.RemoveListenerFromTracker();
                Sim a = ni.Primitive.IsSatisfiableByThirdParty ? null : n.Owner;
                el = new DelegateListener(ni.TriggerEvent, (ProcessEventDelegate)Bind(typeof(ProcessEventDelegate), n, sW86FRun), a);
                WvAdd(el);
                sWdListener.SetValue(n, el);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception)
            {
                PatchCounters()[kWvBase + 18]++;
                try { if (el != null) WvDrop(el); } catch (Exception) { }
                return false;  // EA's path
            }
        }

        // RemoveListenerFromTracker. true = the node's listener was in the index: taken out, field cleared as EA does.
        static bool WvRemoved(object self)
        {
            if (sWvWhere.Count == 0) return false;
            try
            {
                if (!ReferenceEquals(EventTracker.Instance, sWvTracker) && !WvSync()) return false;  // another world: the index is gone
                ActiveDreamNode n = self as ActiveDreamNode;
                EventListener el = n == null ? null : sWdListener.GetValue(n) as EventListener;
                if (el == null || !WvDrop(el)) return false;
                sWdListener.SetValue(n, null);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWvBase + 18]++; return false; }
        }

        // An orphan: the owner's manager no longer holds the node (docs/924 R1). EA calls it; M1 does not, once the last
        // sweep judged it (before that it is called, as EA does). A listener its node released during this dispatch is not
        // judged (EA still calls it in this loop), nor is a node whose owner has no manager (EA's RunFeedbackFunction
        // answers Remove for it: the cleanup stays EA's).
        static bool WvOrphan(EventListener l)
        {
            return sWvOrphans.Count > 0 && sWvOrphans.ContainsKey(l) && sWvWhere.ContainsKey(l);
        }

        // Every 4096 events (WvEventBegin): one pass over the index, one set of mActiveNodes per manager.
        // shortcut: a node that becomes an orphan is called until the next pass, and one that comes back to its manager is
        // skipped until then; upgrade to a hook on the manager's removals if a run shows either one mattering.
        static void WvJudgeOrphans()
        {
            sWvOrphans.Clear();
            if (sWvWhere.Count == 0) return;
            try
            {
                Dictionary<DreamsAndPromisesManager, Dictionary<ActiveNodeBase, bool>> held = new Dictionary<DreamsAndPromisesManager, Dictionary<ActiveNodeBase, bool>>();
                foreach (EventListener l in sWvWhere.Keys)
                {
                    DelegateListener dl = l as DelegateListener;
                    ActiveDreamNode n = dl == null || dl.Delegate == null ? null : dl.Delegate.Target as ActiveDreamNode;
                    Sim o = n == null ? null : n.Owner;
                    DreamsAndPromisesManager m = o == null ? null : o.DreamsAndPromisesManager;
                    if (m == null) continue;
                    Dictionary<ActiveNodeBase, bool> set = null;
                    if (!held.TryGetValue(m, out set))
                    {
                        set = new Dictionary<ActiveNodeBase, bool>();
                        ICollection<ActiveNodeBase> act = m.ActiveNodes;
                        if (act != null) foreach (ActiveNodeBase b in act) if (b != null) set[b] = true;
                        held[m] = set;
                    }
                    if (!set.ContainsKey(n)) sWvOrphans[l] = true;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { sWvOrphans.Clear(); PatchCounters()[kWvBase + 18]++; }
        }

        // One listener of the list, as EventTracker.ProcessEvent treats one of its own. An exception leaves through
        // WishDispatchCore.Dispatch, which drops the listener (EA's rule; ResetException too, as EA's catch takes it).
        static int WvStep(object o, object ev)
        {
            EventListener l = (EventListener)o;
            Event e = (Event)ev;
            int[] c = PatchCounters();
            if (l.IsCompleted) return WishDispatchCore.StepRemove;  // completed outside the index (ForceComplete, or EA's own loop during a migration)
            if (!l.DoesEventApply(e)) { c[kWvBase + 9]++; return WishDispatchCore.StepSkip; }
            if (WvOrphan(l)) { c[kWvBase + 8]++; return WishDispatchCore.StepSkip; }
            c[kWvBase + 5]++;
            ListenerAction r;
            sWvInStep++;
            try { r = l.ProcessEvent(e); }
            finally { sWvInStep--; }
            if (r != ListenerAction.Remove) return WishDispatchCore.StepKeep;
            l.CompletionEvent = e;
            c[kWvBase + 6]++;
            return WishDispatchCore.StepRemove;
        }

        static ListenerAction WvDispatch(WvSlot s, Event e)
        {
            if (s.Closed) return ListenerAction.Remove;
            int[] c = PatchCounters();
            c[kWvBase + 4]++;
            List<object> removed = null;
            c[kWvBase + 7] += WishDispatchCore.Dispatch(s.List, sWvStep, e, ref removed);
            if (removed != null)
                foreach (object o in removed)
                {
                    EventListener el = (EventListener)o;
                    sWvWhere.Remove(el);
                    if (s.Closed) EventTracker.RemoveListener(el);  // the switch went off inside this dispatch: the listener is EA's again
                }
            WvQueue(s);
            return ListenerAction.Keep;
        }

        static ActiveDreamNode WvNodeOf(EventListener el)
        {
            DelegateListener dl = el as DelegateListener;
            return dl == null || dl.Delegate == null ? null : dl.Delegate.Target as ActiveDreamNode;
        }

        // Switch on: every tracker listener that is its node's current listener, filed under its own key, moves to the
        // index in the tracker's order. The rest (a stale second listener, an owner that lost its id) stays EA's.
        static void WvMigrateOn()
        {
            sWvLive = true;
            int[] c = PatchCounters();
            c[kWvBase + 10]++;
            List<EventListener> move = new List<EventListener>();
            foreach (KeyValuePair<ulong, Dictionary<ulong, List<EventListener>>> ev in sWvLists)
            {
                if (ev.Value == null) continue;
                foreach (KeyValuePair<ulong, List<EventListener>> kv in ev.Value)
                {
                    if (kv.Value == null) continue;
                    foreach (EventListener el in kv.Value)
                    {
                        ActiveDreamNode n = WvNodeOf(el);
                        if (n == null) continue;
                        if (ReferenceEquals(sWdListener.GetValue(n), el) && el.Key == kv.Key && (ulong)el.EventId == ev.Key && !el.IsCompleted) move.Add(el);
                        else c[kWvBase + 14]++;
                    }
                }
            }
            foreach (EventListener el in move)
            {
                EventTracker.RemoveListener(el);
                WvAdd(el);
                c[kWvBase + 11]++;
            }
        }

        // Switch off: every indexed listener goes back to EventTracker, list by list in index order.
        static void WvMigrateOff()
        {
            sWvLive = false;
            int[] c = PatchCounters();
            c[kWvBase + 12]++;
            List<WvSlot> slots = new List<WvSlot>();
            foreach (Dictionary<ulong, WvSlot> byKey in sWvSlots.Values) slots.AddRange(byKey.Values);
            foreach (WvSlot s in slots)
            {
                s.Closed = true;
                EventTracker.RemoveListener(s.Mgr);
                foreach (object o in s.List.Settled())
                {
                    EventListener el = (EventListener)o;
                    if (!sWvWhere.ContainsKey(el) || el.IsCompleted) continue;
                    EventTracker.AddListener(el);
                    c[kWvBase + 13]++;
                }
            }
            sWvSlots.Clear();
            sWvWhere.Clear();
            sWvPending.Clear();
        }

        // ---- check -------------------------------------------------------------------------------------------------------
        static List<ActiveDreamNode> sWvProbeCalls, sWvProbeOff;
        static ActiveDreamNode sWvProbeNode;
        static int sWvProbeIndex;

        static bool WvProbeWrapper(Event e, ActiveDreamNode n, DreamsAndPromisesFeedbackFunctionDelegate d)
        {
            if (sWvProbeCalls != null) { sWvProbeCalls.Add(n); if (sWvInStep > 0) sWvProbeIndex++; }
            return false;  // "not yet": RunFeedbackFunction answers Keep, nothing completes
        }

        // A listening own node of the Sim whose event reaches wish nodes only (no other listener on its two tracker lists).
        static bool WvProbeOk(Sim sim, ActiveDreamNode n)
        {
            DreamNodeInstance ni = n == null ? null : n.NodeInstance;
            if (ni == null || ni.Primitive == null || ni.Primitive.IsSatisfiableByThirdParty) return false;
            EventListener el = sWdListener.GetValue(n) as EventListener;
            if (el == null || el.IsCompleted || !WvListening(el)) return false;
            ulong key = el.Key;
            if (key == 0 || key != sim.ObjectId.Value) return false;
            ICollection<ActiveNodeBase> act = sim.DreamsAndPromisesManager.ActiveNodes;
            if (act == null || !act.Contains(n)) return false;
            Dictionary<ulong, List<EventListener>> byKey = null;
            if (!sWvLists.TryGetValue((ulong)el.EventId, out byKey)) return false;
            foreach (ulong k in new ulong[] { key, 0 })
            {
                List<EventListener> l = null;
                if (!byKey.TryGetValue(k, out l)) continue;
                foreach (EventListener x in l)
                {
                    DelegateListener dl = x as DelegateListener;
                    object t = dl == null || dl.Delegate == null ? null : dl.Delegate.Target;
                    if (!(t is ActiveDreamNode) && !(t is WvSlot)) return false;
                }
            }
            return true;
        }

        static void WvState(System.Text.StringBuilder b)
        {
            int total = 0, wish = 0, mgr = 0, third = 0;
            if (sWvLists != null)
                foreach (Dictionary<ulong, List<EventListener>> byKey in sWvLists.Values)
                    foreach (List<EventListener> l in byKey.Values)
                        foreach (EventListener el in l)
                        {
                            total++;
                            DelegateListener dl = el as DelegateListener;
                            object t = dl == null || dl.Delegate == null ? null : dl.Delegate.Target;
                            if (t is ActiveDreamNode) wish++;
                            else if (t is WvSlot) mgr++;
                        }
            int slots = 0;
            foreach (Dictionary<ulong, WvSlot> byKey in sWvSlots.Values) { slots += byKey.Count; if (byKey.ContainsKey(0)) third++; }
            b.Append("; tracker listeners ").Append(total).Append(", wish-node listeners in the tracker ").Append(wish).Append(", indexed nodes ").Append(sWvWhere.Count)
                .Append(", listening nodes (tracker + index) ").Append(wish + sWvWhere.Count).Append(", manager listeners ").Append(slots).Append(" (third-party ").Append(third)
                .Append(", in the tracker ").Append(mgr).Append("), lists with waiting edits ").Append(sWvPending.Count).Append(", orphans at the last sweep ").Append(sWvOrphans.Count);
        }

        // reflect_call Ts3Fixes.Fixes.WishDispatchLiveCheck <state|probe>: one line.
        //   state: the switch, the listener totals (tracker against index) and the counters.
        //   probe: sends one real event (the trigger of a listening wish node of the selected Sim, an event only wish nodes
        //     listen to) with EA's feedback wrapper swapped for one that notes the node and answers "not yet", so nothing
        //     completes. Switch off: EA's listeners call the nodes, "verdict: EA". Switch on: the index calls the same
        //     nodes in the same order (orphans left out), "verdict: INDEX". Anything else: "verdict: DIFF"; no node:
        //     "verdict: NO CASE".
        public static object WishDispatchLiveCheck(string what)
        {
            if (what != "state" && what != "probe") return "wishdispatchhh <state|probe>";
            System.Text.StringBuilder b = new System.Text.StringBuilder("wishdispatchhh ");
            int[] c = PatchCounters();
            try
            {
                bool live = WvSync();
                if (sWvPending.Count > 0) WvSettle();
                b.Append(ShortcutOn("wishdispatchhh") ? "on" : "off").Append(live ? ", live" : ", EA's listeners").Append(sWvMissing.Length > 0 ? " (" + sWvMissing + ")" : "");
                if (what == "probe")
                {
                    Sim sim = W86CheckSim();
                    ActiveDreamNode node = null;
                    bool reused = false;
                    if (sim != null && sWvLists != null && sW86FWrapper != null)
                    {
                        if (sWvProbeNode != null && ReferenceEquals(sWvProbeNode.Owner, sim) && WvProbeOk(sim, sWvProbeNode)) { node = sWvProbeNode; reused = true; }
                        else foreach (ActiveNodeBase x in new List<ActiveNodeBase>(sim.DreamsAndPromisesManager.ActiveNodes))
                                if (WvProbeOk(sim, x as ActiveDreamNode)) { node = (ActiveDreamNode)x; break; }
                    }
                    bool called = false, same = false;
                    int calls = 0, index = 0, orphans = 0;
                    if (node != null)
                    {
                        object wrapper = sW86FWrapper.GetValue(null);
                        List<ActiveDreamNode> got = new List<ActiveDreamNode>();
                        try
                        {
                            sWvProbeCalls = got;
                            sWvProbeIndex = 0;
                            sW86FWrapper.SetValue(null, new DreamsAndPromisesFeedbackFunctionWrapperDelegate(WvProbeWrapper));
                            EventTracker.SendEvent(new Event(node.NodeInstance.TriggerEvent, sim));
                        }
                        finally { sW86FWrapper.SetValue(null, wrapper); sWvProbeCalls = null; }
                        calls = got.Count;
                        index = sWvProbeIndex;
                        called = got.Contains(node);
                        // the nodes M1 calls: EA's calls without the orphans
                        List<ActiveDreamNode> held = new List<ActiveDreamNode>();
                        foreach (ActiveDreamNode n in got)
                        {
                            Sim o = n.Owner;
                            DreamsAndPromisesManager m = o == null ? null : o.DreamsAndPromisesManager;
                            ICollection<ActiveNodeBase> act = m == null ? null : m.ActiveNodes;
                            if (act != null && !act.Contains(n)) orphans++; else held.Add(n);
                        }
                        if (!live) { sWvProbeOff = held; sWvProbeNode = node; }
                        else if (reused && sWvProbeOff != null && sWvProbeOff.Count == got.Count)
                        {
                            same = true;
                            for (int i = 0; i < got.Count; i++) if (!ReferenceEquals(got[i], sWvProbeOff[i])) same = false;
                        }
                        b.Append("; probe ").Append(node.NodeInstance.Primitive.Name).Append(" / ").Append(node.NodeInstance.TriggerEvent).Append(reused ? " (the off run's node)" : "")
                            .Append(": nodes called ").Append(calls).Append(", by the index ").Append(index).Append(", orphans among them ").Append(orphans)
                            .Append(", probe node called ").Append(called);
                        if (live) b.Append(", same nodes and order as the off run ").Append(same).Append(" (off run: ").Append(sWvProbeOff == null ? -1 : sWvProbeOff.Count).Append(" held nodes)");
                    }
                    else b.Append("; probe: no listening wish node of the selected Sim on an event only wish nodes hear");
                    b.Append("; verdict: ").Append(WishDispatchCore.LiveVerdict(live, node != null, called, index, calls, same));
                }
                WvState(b);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { c[kWvBase + 18]++; b.Append("; check failed: ").Append(ex.GetType().Name).Append("; verdict: DIFF"); }
            b.Append("; kept after a feedback throw (wishfeedbackkeep 3525) ").Append(c.Length > 3525 ? c[3525] : -1).Append("; counters:");
            for (int i = 0; i < sWvNames.Length; i++)
                b.Append(' ').Append(kWvBase + i).Append(' ').Append(sWvNames[i]).Append('=').Append(c.Length > kWvBase + i ? c[kWvBase + i] : -1).Append(i + 1 < sWvNames.Length ? "," : "");
            return b.ToString();
        }
    }
}

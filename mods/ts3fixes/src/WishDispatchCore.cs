using System;
using System.Collections;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // wishdispatchshadow (docs/924 §5.13, M1 shadow): the game-independent rules of the compare between the wish nodes
    // EA's EventTracker called for an event and the nodes a manager-owned index would call. Self-check:
    // tools/selftest/wishengine.
    internal static class WishDispatchCore
    {
        // One EA call (a node whose listener EventTracker ran for the event).
        public const int Match = 0;            // the node is in the index taken when the event started
        public const int Duplicate = 1;        // called a second time for the same event (two listeners for one node)
        public const int LateAdd = 2;          // active in its manager now, and that manager's nodes changed after the event started
        public const int OrphanTwin = 3;       // not in its manager's active nodes; the manager holds another node of the same instance
        public const int OrphanNoTwin = 4;     // not in its manager's active nodes, no twin
        public const int OrphanNoManager = 5;  // its owner has no wish manager
        public const int Foreign = 6;          // active in its manager, unchanged since the event started, but not in the event's index: unexplained

        public static int EaCall(bool inSnapshot, bool calledBefore, bool hasManager, bool inManagerNow, bool changedSinceBegin, bool twinHeld)
        {
            if (inSnapshot) return calledBefore ? Duplicate : Match;
            if (!hasManager) return OrphanNoManager;
            if (inManagerNow) return changedSinceBegin ? LateAdd : Foreign;
            return twinHeld ? OrphanTwin : OrphanNoTwin;
        }

        // One index node EA did not call for the event.
        public const int NotListening = 0;  // left the manager, no listener, already completed, or the event is for another target: M1 would not call it either
        public const int Lost = 1;          // it has a listener that EventTracker no longer holds (dropped after a throw): the lost listener
        public const int OtherKey = 2;      // its listener is filed under another actor than the event's
        public const int Uncalled = 3;      // registered for this event and this actor, and still not called: unexplained

        public static int IndexOnly(bool inManagerNow, bool hasListener, bool completed, bool applies, bool registered, bool sameKey)
        {
            if (!inManagerNow || !hasListener || completed || !applies) return NotListening;
            if (!registered) return Lost;
            return sameKey ? Uncalled : OtherKey;
        }

        static bool Has(IList list, object o)
        {
            for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], o)) return true;
            return false;
        }

        // EA's call order against the index's add order, over the nodes in both lists (each at most once in each list).
        // -1 = the same order; otherwise the position in `index` of the first node EA called at another place.
        public static int FirstOutOfOrder(IList ea, IList index)
        {
            if (ea == null || index == null) return -1;
            int j = 0;
            for (int i = 0; i < index.Count; i++)
            {
                object n = index[i];
                if (!Has(ea, n)) continue;
                while (j < ea.Count && !Has(index, ea[j])) j++;
                if (j >= ea.Count || !ReferenceEquals(ea[j], n)) return i;
                j++;
            }
            return -1;
        }

        public static string Verdict(long compared, long unexplained)
        {
            return compared <= 0 ? "NO CASE" : (unexplained == 0 ? "MATCH" : "DIFF");
        }

        // ---- wishdispatchhh (docs/924 §5.16, M1 live) --------------------------------------------------------------------
        // One list of wish-node listeners for one (event id, actor key), with the edit rules EventTracker has for its own
        // lists [verified, EventTracker.ProcessEvent / AddListener / RemoveListener]: a dispatch calls the entries that were
        // in the list when it started, in add order; an add or a remove made while the list is being dispatched waits until
        // the dispatch is over (adds first, then removes), so a removed entry is still called in that loop and an added one
        // is not. "Busy" is given by the caller: the list is busy while EventTracker dispatches the tracker list that holds
        // this list's one manager listener (another listener of that tracker list can add or remove a wish node too), and
        // while a Dispatch of this list runs (Depth).
        public sealed class LiveList
        {
            public readonly List<object> Items = new List<object>();
            List<object> mAdd, mRemove;
            public int Depth;

            public bool HasPending { get { return (mAdd != null && mAdd.Count > 0) || (mRemove != null && mRemove.Count > 0); } }

            // Applies the waiting edits when nothing dispatches the list. false = still busy.
            public bool Settle(bool busy)
            {
                if (busy || Depth > 0) return false;
                if (mAdd != null) { Items.AddRange(mAdd); mAdd.Clear(); }
                if (mRemove != null) { for (int i = 0; i < mRemove.Count; i++) Items.Remove(mRemove[i]); mRemove.Clear(); }
                return true;
            }

            public void Add(object o, bool busy)
            {
                if (Settle(busy)) { Items.Add(o); return; }
                if (mAdd == null) mAdd = new List<object>();
                mAdd.Add(o);
            }

            public void Remove(object o, bool busy)
            {
                if (Settle(busy)) { Items.Remove(o); return; }
                if (mRemove == null) mRemove = new List<object>();
                mRemove.Add(o);
            }

            // The entries the list will hold once it settles, in order.
            public List<object> Settled()
            {
                List<object> r = new List<object>(Items);
                if (mAdd != null) r.AddRange(mAdd);
                if (mRemove != null) for (int i = 0; i < mRemove.Count; i++) r.Remove(mRemove[i]);
                return r;
            }

            public void Clear()
            {
                Items.Clear();
                if (mAdd != null) mAdd.Clear();
                if (mRemove != null) mRemove.Clear();
            }
        }

        public const int StepSkip = 0, StepKeep = 1, StepRemove = 2;
        public delegate int Step(object listener, object ev);

        // EventTracker's loop over one list: the entries present at the start, in order; a StepRemove answer or any
        // exception takes the entry out (after the loop, as every edit made during it). Returns how many entries threw;
        // `removed` gets every entry taken out here (made on first use).
        public static int Dispatch(LiveList l, Step step, object ev, ref List<object> removed)
        {
            int n = l.Items.Count, threw = 0;
            l.Depth++;
            try
            {
                for (int i = 0; i < n; i++)
                {
                    object o = l.Items[i];
                    bool drop = false;
                    try { drop = step(o, ev) == StepRemove; }
                    catch (Exception) { threw++; drop = true; }  // EA: a listener that throws is removed, whatever it threw
                    if (!drop) continue;
                    l.Remove(o, true);
                    if (removed == null) removed = new List<object>();
                    removed.Add(o);
                }
            }
            finally { l.Depth--; }
            return threw;
        }

        // The check's verdict (WishDispatchLiveCheck probe): EA = the probe event reached the node through EA's own
        // listeners; INDEX = it reached the same nodes, in the same order, through the manager index; DIFF = anything else.
        public static string LiveVerdict(bool live, bool hasProbe, bool nodeCalled, long indexCalls, long calls, bool sameAsOff)
        {
            if (!hasProbe) return "NO CASE";
            if (!nodeCalled) return "DIFF";
            if (!live) return indexCalls == 0 ? "EA" : "DIFF";
            return indexCalls == calls && sameAsOff ? "INDEX" : "DIFF";
        }
    }
}

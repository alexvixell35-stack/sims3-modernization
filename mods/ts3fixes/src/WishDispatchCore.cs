using System.Collections;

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
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Ts3Fixes
{
    // dreamcleanup's after-Update step (DreamCleanup.cs DcAfterUpdate, docs/580 §18): which nodes woke in EA's Update.
    // Was: per node that was sleeping, active.Contains + sleeping.Contains (List scans), O(S x (A + S)) per Update of every
    // wish manager (stall samples of 170-340 ms in DcAfterUpdate's List.Contains, docs/896). Now one reference set of each
    // list per call, O(A + S). Same nodes in the same order; wish nodes do not override Equals, so List.Contains is
    // reference identity, as here. Offline check: tools/selftest/dcafterset.
    public static class DcWokeCore
    {
        sealed class RefEq : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) { return ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }
        static readonly RefEq sRefEq = new RefEq();

        public static Dictionary<object, bool> RefSet(IList l)  // a set (the game's mscorlib has no HashSet)
        {
            Dictionary<object, bool> s = new Dictionary<object, bool>(sRefEq);
            if (l != null) foreach (object o in l) if (o != null) s[o] = true;
            return s;
        }

        // Nodes of wasSleeping that are active and no longer sleeping now, in wasSleeping order.
        public static List<object> Woke(IList wasSleeping, IList active, IList sleeping)
        {
            List<object> r = new List<object>();
            if (wasSleeping == null || wasSleeping.Count == 0 || active == null || sleeping == null) return r;
            Dictionary<object, bool> slp = RefSet(sleeping), act = null;
            foreach (object o in wasSleeping)
            {
                if (o == null || slp.ContainsKey(o)) continue;
                if (act == null) act = RefSet(active);  // most Updates wake nothing: the active set is built only when needed
                if (act.ContainsKey(o)) r.Add(o);
            }
            return r;
        }
    }
}

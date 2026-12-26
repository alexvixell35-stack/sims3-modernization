using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of NullSimGuard.cs (docs/2235). Self-check: tools/selftest/nullsimguard.
    public static class NullSimGuardCore
    {
        // null when the sequence has no null entry (the caller then passes the original sequence on, untouched), else a new
        // list of the non-null entries in their order. A null sequence is left to the original code. One pass.
        public static List<T> WithoutNulls<T>(IEnumerable<T> items) where T : class
        {
            if (items == null) return null;
            List<T> kept = new List<T>();
            bool sawNull = false;
            foreach (T x in items)
            {
                if (x == null) sawNull = true;
                else kept.Add(x);
            }
            return sawNull ? kept : null;
        }
    }
}

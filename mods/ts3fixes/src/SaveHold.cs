using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Save-safe hold (docs/1016 §20): a hook that sleeps keeps an object of ours in this table and only a number in its frame,
    // because the game cannot write an object of our classes in a sleeping frame (the whole task fails, the Sim resets at load).
    // The number is unique for the whole process (it starts at the clock) so a number saved in a frame and resumed after a load
    // never names a new record: Get answers null, and the caller falls back to the game's own behaviour.
    // Callers: Put, then `try { sleeping call } finally { Get, Drop }`. Cleared at world quit and at world load.
    public static class SaveHold
    {
        static readonly Dictionary<long, object> sHeld = new Dictionary<long, object>();
        static long sNext = DateTime.UtcNow.Ticks;
        const int kMax = 4096;  // bounded: a cleared record only costs the fallback at its caller

        public static long Put(object o)
        {
            if (o == null) return 0;
            lock (sHeld)
            {
                if (sHeld.Count >= kMax) sHeld.Clear();
                long t = ++sNext;
                sHeld[t] = o;
                return t;
            }
        }

        public static T Get<T>(long t) where T : class
        {
            if (t == 0) return null;
            lock (sHeld) { object o; return sHeld.TryGetValue(t, out o) ? o as T : null; }
        }

        public static void Drop(long t) { if (t != 0) lock (sHeld) sHeld.Remove(t); }
        public static void Clear() { lock (sHeld) sHeld.Clear(); }
        public static int Count { get { lock (sHeld) return sHeld.Count; } }
    }
}

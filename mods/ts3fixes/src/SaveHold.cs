using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Save-safe hold (docs/1016 §20): a hook that sleeps keeps an object of ours in this table and only a number in its frame,
    // because the game cannot write an object of our classes in a sleeping frame (the whole task fails, the Sim resets at load).
    // The number is unique for the whole process (it starts at the clock) so a number saved in a frame and resumed after a load
    // never names a new record: Get answers null, and the caller falls back to the game's own behaviour.
    // Callers: Put, then `try { sleeping call } finally { Get, Drop }`. Cleared at world quit only (every
    // frame of that world is gone then). A held record is never dropped before that: a caller may have to undo something (the rabbit hole
    // career hooks take a stand-in work location back), so past kWarn the table grows and the log says so.
    public static class SaveHold
    {
        static readonly Dictionary<long, object> sHeld = new Dictionary<long, object>();
        static long sNext = DateTime.UtcNow.Ticks;
        public const int kWarn = 4096;  // far above any real count of sleeping hooks: reaching it means a caller does not Drop
        static int sWarnAt = kWarn;
        public static Action<string> Log;  // set by the Instantiator

        public static long Put(object o)
        {
            if (o == null) return 0;
            long t; int n = 0;
            lock (sHeld)
            {
                t = ++sNext;
                sHeld[t] = o;
                if (sHeld.Count >= sWarnAt) { n = sHeld.Count; sWarnAt *= 2; }  // one line per doubling
            }
            if (n != 0 && Log != null) try { Log("savehold: LEAK? " + n + " records held, none dropped; newest " + o.GetType().FullName); } catch (Exception) { }
            return t;
        }

        public static T Get<T>(long t) where T : class
        {
            if (t == 0) return null;
            lock (sHeld) { object o; return sHeld.TryGetValue(t, out o) ? o as T : null; }
        }

        public static void Drop(long t) { if (t != 0) lock (sHeld) sHeld.Remove(t); }
        // every held record of one type (a save looks at them while their frames sleep)
        public static List<T> All<T>() where T : class
        {
            List<T> r = new List<T>();
            lock (sHeld) foreach (object o in sHeld.Values) { T x = o as T; if (x != null) r.Add(x); }
            return r;
        }
        public static void Clear() { lock (sHeld) { sHeld.Clear(); sWarnAt = kWarn; } }
        public static int Count { get { lock (sHeld) return sHeld.Count; } }
    }
}

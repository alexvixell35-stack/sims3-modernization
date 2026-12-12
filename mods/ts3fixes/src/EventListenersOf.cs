using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // Diagnostic (reflect_call Ts3Fixes.Fixes.EventListenersOf "kHadADrink", read only): who listens to one event id. Groups
    // EventTracker.mListeners[id] (every key) by listener type and callback (assembly, declaring type, method), so a slow event
    // in event_cost can be traced to the code that handles it. Reads only: no switch, no counters, no game state changed.
    public static partial class Fixes
    {
        static readonly FieldInfo sElListeners = typeof(EventTracker).GetField("mListeners", kInstAll);

        public static string EventListenersOf(string eventName)
        {
            EventTypeId id;
            try { id = (EventTypeId)Enum.Parse(typeof(EventTypeId), eventName); }
            catch { return "eventlisteners: no event " + eventName; }
            EventTracker et = EventTracker.Instance;
            IDictionary byEvent = sElListeners == null || et == null ? null : sElListeners.GetValue(et) as IDictionary;
            object k = unchecked((ulong)(long)id);  // EA's key: (ulong)(long)event id (DeadSimHolders.cs)
            IDictionary byKey = byEvent == null || !byEvent.Contains(k) ? null : byEvent[k] as IDictionary;
            if (byKey == null) return "eventlisteners " + eventName + ": none" + (byEvent == null ? " (listener table not read)" : "");
            Dictionary<string, int> by = new Dictionary<string, int>();
            int n = 0, keyed = 0;
            foreach (DictionaryEntry kv in byKey)
            {
                IList ls = kv.Value as IList;
                if (ls == null) continue;
                bool isKeyed = !(kv.Key is ulong) || (ulong)kv.Key != 0;
                foreach (object o in ls)
                {
                    n++;
                    if (isKeyed) keyed++;
                    string what = o == null ? "null" : o.GetType().Name;
                    DelegateListener dl = o as DelegateListener;
                    Delegate d = dl != null ? dl.Delegate : null;
                    if (d != null && d.Method != null)
                    {
                        Type t = d.Method.DeclaringType;
                        what += " " + (t != null ? t.Assembly.GetName().Name + ":" + t.FullName : "?") + "." + d.Method.Name;
                    }
                    int c; by.TryGetValue(what, out c); by[what] = c + 1;
                }
            }
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>(by);
            l.Sort(delegate(KeyValuePair<string, int> x, KeyValuePair<string, int> y) { int c = y.Value.CompareTo(x.Value); return c != 0 ? c : string.CompareOrdinal(x.Key, y.Key); });
            System.Text.StringBuilder b = new System.Text.StringBuilder("eventlisteners ").Append(eventName).Append(": ").Append(n)
                .Append(" (keyed ").Append(keyed).Append(", any Sim ").Append(n - keyed).Append(", keys ").Append(byKey.Count).Append(')');
            for (int i = 0; i < l.Count && i < 25; i++) b.Append("; ").Append(l[i].Key).Append(" x").Append(l[i].Value);
            return b.ToString();
        }
    }
}

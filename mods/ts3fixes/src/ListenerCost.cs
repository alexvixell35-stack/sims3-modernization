using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // Diagnostic (reflect_call Ts3Fixes.Fixes.ListenerCost "kHadADrink" "on"|"top"): time per listener of one event, where
    // event_cost only times the whole ProcessEvent (EA's tail included). "on" wraps the callback of every DelegateListener on
    // that event that is there now (DelegateListener.mProcessEvent) in a timer that calls the original; "top" lists calls, total
    // ms, us per call and max per callback (inclusive: events the callback sends are in its time). The wrap stays until the
    // world unloads. For harness test runs only: no switch, nothing calls it outside a repro step. Wish nodes are left alone
    // (WishFeedbackCost times them; other ts3fixes code finds a wish listener by Delegate.Target).
    // shortcut: listeners added after "on" (new Sims) are not timed; call "on" again to wrap them.
    public static partial class Fixes
    {
        static readonly FieldInfo sLcProcess = typeof(DelegateListener).GetField("mProcessEvent", kInstAll);
        static readonly Dictionary<string, long[]> sLcTable = new Dictionary<string, long[]>();  // "event callback" -> calls, us, max

        sealed class LcTimer
        {
            internal ProcessEventDelegate Orig;
            internal string Name;
            public ListenerAction Run(Event e)
            {
                uint t0 = SrcNowUs();
                try { return Orig(e); }
                finally
                {
                    long us = unchecked(SrcNowUs() - t0);
                    long[] v;
                    if (!sLcTable.TryGetValue(Name, out v)) sLcTable[Name] = v = new long[3];
                    v[0]++; v[1] += us; if (us > v[2]) v[2] = us;
                }
            }
        }

        public static string ListenerCost(string eventName, string mode)
        {
            EventTypeId id;
            try { id = (EventTypeId)Enum.Parse(typeof(EventTypeId), eventName); }
            catch { return "listenercost: no event " + eventName; }
            if (mode == "top")
            {
                List<KeyValuePair<string, long[]>> l = new List<KeyValuePair<string, long[]>>(sLcTable);
                l.Sort(delegate(KeyValuePair<string, long[]> x, KeyValuePair<string, long[]> y) { return y.Value[1].CompareTo(x.Value[1]); });
                System.Text.StringBuilder b = new System.Text.StringBuilder("listenercost ").Append(eventName).Append(':');
                string pre = eventName + " ";
                int shown = 0;
                foreach (KeyValuePair<string, long[]> kv in l)
                {
                    if (!kv.Key.StartsWith(pre, StringComparison.Ordinal)) continue;
                    shown++;
                    b.Append(' ').Append(kv.Key.Substring(pre.Length)).Append(" calls ").Append(kv.Value[0]).Append(", ").Append(kv.Value[1] / 1000).Append(" ms, ")
                        .Append(kv.Value[0] == 0 ? 0 : kv.Value[1] / kv.Value[0]).Append(" us/call, max ").Append(kv.Value[2]).Append(" us;");
                }
                return shown == 0 ? b.Append(" no timed call").ToString() : b.ToString();
            }
            if (mode != "on") return "listenercost: mode on or top";
            EventTracker et = EventTracker.Instance;
            IDictionary byEvent = sElListeners == null || et == null ? null : sElListeners.GetValue(et) as IDictionary;
            object k = unchecked((ulong)(long)id);  // EA's key: (ulong)(long)event id (EventListenersOf.cs)
            IDictionary byKey = byEvent == null || !byEvent.Contains(k) ? null : byEvent[k] as IDictionary;
            if (byKey == null || sLcProcess == null) return "listenercost " + eventName + ": no listeners read";
            int wrapped = 0, already = 0, other = 0, wish = 0;
            foreach (DictionaryEntry kv in byKey)
            {
                IList ls = kv.Value as IList;
                if (ls == null) continue;
                foreach (object o in ls)
                {
                    DelegateListener dl = o as DelegateListener;
                    ProcessEventDelegate d = dl == null ? null : sLcProcess.GetValue(dl) as ProcessEventDelegate;
                    if (d == null) { other++; continue; }
                    if (d.Target is LcTimer) { already++; continue; }
                    if (d.Target is ActiveNodeBase) { wish++; continue; }
                    Type t = d.Method.DeclaringType;
                    LcTimer w = new LcTimer();
                    w.Orig = d;
                    w.Name = eventName + " " + (t != null ? t.Assembly.GetName().Name + ":" + t.FullName : "?") + "." + d.Method.Name;
                    sLcProcess.SetValue(dl, new ProcessEventDelegate(w.Run));
                    wrapped++;
                }
            }
            return "listenercost " + eventName + ": wrapped " + wrapped + ", already timed " + already + ", wish nodes left alone " + wish + ", not a delegate listener " + other;
        }
    }
}

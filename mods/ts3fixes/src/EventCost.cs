using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // eventcost (docs/545 §5, diagnostics only, switch off by default; no counter slots): EventTracker.ProcessEvent times
    // each dispatch per event id (EventCostCore). Off: one switch lookup per event, then EA's body. The table lives in
    // AppDomain data "ts3fixes.eventcost" (Dictionary<ulong, long[]>); ts3agent event_cost turns the switch on, reads and
    // resets it. Changes no game state: the original runs exactly as before, for every Sim.
    public static partial class Fixes
    {
        static Dictionary<ulong, long[]> sEcTable;

        static void ApplyEventCost()
        {
            sEcTable = new Dictionary<ulong, long[]>();
            AppDomain.CurrentDomain.SetData("ts3fixes.eventcost", sEcTable);
            Patch(typeof(EventTracker), "ProcessEvent", new Type[] { typeof(Event) }, typeof(EcHook), "ProcessEventHook", "ProcessEventOrig");
        }

        // eventstackleak (tuning kEventStackLeak, default off; probe always on, docs/924 Status 2026-12-07). EA bug [verified,
        // decompiled EventTracker.ProcessEvent 1.67]: the listener list goes onto mActiveList with Push and comes off with Pop,
        // with no try/finally; only each listener call sits in a try. An exception that leaves ProcessEvent between the two
        // leaves the list on the stack for the session: every later add or remove on that list is deferred for good
        // (mActiveList.Contains), each Contains walks the whole stack, and the wish drain and LifeEventManager after it are
        // skipped for that event. Seen live 2026-12-07: 19817 copies of the kMadeMoneyBartending list, +55/s, and the wish
        // managers' Update not run for the session [cause of the escape not yet known: this probe records it].
        // Probe (switch off too, changes nothing, the exception is rethrown as EA): the first 8 distinct escapes (event id,
        // exception, top frames) go to EventEscapeReport(). Fix (switch on): the lists the escaped dispatch left are popped.
        // Counters: [5560] exceptions leaving ProcessEvent, [5561] of them with lists left on the stack, [5562] lists popped
        // (switch on), [5563] dispatches that returned normally with the stack deeper than at entry, [5564] probe errors.
        static readonly System.Reflection.FieldInfo sEeStackField = typeof(EventTracker).GetField("mActiveList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static object sEeTracker;
        static Stack<List<EventListener>> sEeStack;
        static readonly List<string> sEeSeen = new List<string>();

        static Stack<List<EventListener>> EeStack(object tracker)
        {
            if (!ReferenceEquals(tracker, sEeTracker))
            {
                sEeStack = sEeStackField != null ? sEeStackField.GetValue(tracker) as Stack<List<EventListener>> : null;
                sEeTracker = tracker;
            }
            return sEeStack;
        }

        static void EeEscaped(Event e, Exception x, Stack<List<EventListener>> st, int depth, bool fix)
        {
            try
            {
                int[] c = PatchCounters();
                c[5560]++;
                int left = st != null && depth >= 0 ? st.Count - depth : 0;
                if (left > 0)
                {
                    c[5561]++;
                    if (fix) { while (st.Count > depth) st.Pop(); c[5562] += left; }
                }
                if (sEeSeen.Count >= 8) return;
                string msg = x.Message ?? "";
                string key = (e != null ? e.Id.ToString() : "null") + " " + x.GetType().FullName + (left > 0 ? " (left lists)" : "") + ": " + (msg.Length > 80 ? msg.Substring(0, 80) : msg);
                foreach (string s in sEeSeen) if (s.StartsWith(key)) return;
                string trace = x.StackTrace ?? "";
                sEeSeen.Add(key + " | " + (trace.Length > 700 ? trace.Substring(0, 700) : trace));
            }
            catch (Exception) { PatchCounters()[5564]++; }
        }

        public static string EventEscapeReport()
        {
            int[] c = PatchCounters();
            StringBuilder b = new StringBuilder("eventstackleak");
            for (int i = 5560; i <= 5564; i++) b.Append(' ').Append(i).Append('=').Append(c != null && c.Length > i ? c[i] : -1);
            if (sEeStack != null) b.Append(" stack=").Append(sEeStack.Count);
            try
            {
                Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager m = Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager.ActiveDreamsAndPromisesManager;
                System.Reflection.FieldInfo lu = typeof(Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager).GetField("mLastUpdateTime", kInstAll);
                b.Append(" drainq=").Append(Sims3.Gameplay.DreamsAndPromises.DreamsAndPromisesManager.sNeedToUpdateList.Count);
                if (m != null && lu != null) b.Append(" activeUpdateAgoMin=").Append(Sims3.Gameplay.Utilities.SimClock.ElapsedTime(Sims3.Gameplay.Utilities.TimeUnit.Minutes) - (float)lu.GetValue(m));
            }
            catch (Exception) { b.Append(" drain=?"); }
            foreach (string s in sEeSeen) b.Append(" || ").Append(s);
            return b.ToString();
        }

        public class EcHook
        {
            public void ProcessEventHook(Event e)
            {
                Stack<List<EventListener>> st = EeStack(this);
                int depth = st != null ? st.Count : -1;
                try
                {
                    if (e == null || !SwOn(kSwEventCost)) ProcessEventOrig(e);
                    else
                    {
                        ulong id = (ulong)e.Id;
                        long saved = EventCostCore.Enter();
                        uint t0 = SrcNowUs();
                        try { ProcessEventOrig(e); }
                        finally { EventCostCore.Exit(sEcTable, id, (long)unchecked(SrcNowUs() - t0), saved); }
                    }
                }
                catch (Exception x) { EeEscaped(e, x, st, depth, ShortcutOn("eventstackleak")); throw; }
                if (st != null && st.Count > depth) PatchCounters()[5563]++;
            }
            public void ProcessEventOrig(Event e) { } // receives EventTracker.ProcessEvent's original header
        }
    }
}

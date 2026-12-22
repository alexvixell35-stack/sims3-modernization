using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // alarm_heap_census {top?: 10, label?: "start"} (docs/4504): read only. How many cleared timers sit in each
    // AlarmManager's priority queue (mTimerQueue) next to the live ones. AlarmManager.RemoveAlarm, UpdateAlarmTime,
    // SetNewAlarmTime, OnDispose, OnReset and MoveAlarms only mark a timer cleared (Timer.mData bit 0x20) and leave it
    // queued until its old due tick, when Simulate pops and drops it [verified, decompiled AlarmManager]. A re-timed
    // multi-day timer (SetNewAlarmTime on every skill level-up, food spoilage, puddles, fish feed) leaves its stale entry for
    // days. The census decides whether a compaction is worth building (docs/4504 decision rule): it is built only if cleared
    // entries outnumber live ones in real saves.
    //   line   "alarmheap census <label>: managers M, queued Q, live L, cleared C (C/L R), managers with cleared > live K,
    //           cleared due <1h a, <1d b, <1w c, >=1w d, largest queue Q2 (cleared C2), sim day D"
    //   top    callbacks of cleared timers ("Type.Method (owner type)") with counts.
    public static partial class Handlers
    {
        static void RegisterAlarmHeapCensus() { Dispatcher.Register("alarm_heap_census", AlarmHeapCensus); }

        static object AlarmHeapCensus(Args a)
        {
            RequireLive();
            int top = (int)a.Long("top", 10);
            string label = a.Str("label", "now");
            List<AlarmManager> mgrs = AllAlarmManagers();
            long now = SimClock.CurrentTime().Ticks;
            long hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours), day = SimClock.ConvertToTicks(1f, TimeUnit.Days), week = day * 7;
            int queued = 0, cleared = 0, worse = 0, bigQ = 0, bigC = 0;
            int[] due = new int[4];
            Dictionary<string, int> by = new Dictionary<string, int>();
            foreach (AlarmManager m in mgrs)
            {
                IEnumerable queue = LcGet(m, "mTimerQueue") as IEnumerable;
                if (queue == null) continue;
                int q = 0, c = 0;
                foreach (object t in queue)
                {
                    if (t == null) continue;
                    q++;
                    object md = LcGet(t, "mData");
                    if (!(md is byte) || ((byte)md & 0x20) == 0) continue;  // Timer.Cleared
                    c++;
                    object when = LcGet(t, "AlarmDateAndTime");
                    long left = when is DateAndTime ? ((DateAndTime)when).Ticks - now : 0;
                    due[left < hour ? 0 : left < day ? 1 : left < week ? 2 : 3]++;
                    LcBump(by, LcMethod(LcGet(t, "CallBack") as Delegate) + " (" + LcTypeName(LcGet(t, "ObjectRef")) + ")");
                }
                queued += q; cleared += c;
                if (c > q - c) worse++;
                if (q > bigQ) { bigQ = q; bigC = c; }
            }
            int live = queued - cleared;
            string ratio = live > 0 ? ((float)cleared / live).ToString("0.00") : (cleared > 0 ? "inf" : "0");
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "alarmheap census " + label + ": managers " + mgrs.Count + ", queued " + queued + ", live " + live + ", cleared " + cleared + " (C/L " + ratio
                + "), managers with cleared > live " + worse + ", cleared due <1h " + due[0] + ", <1d " + due[1] + ", <1w " + due[2] + ", >=1w " + due[3]
                + ", largest queue " + bigQ + " (cleared " + bigC + "), sim day " + SimClock.ElapsedTime(TimeUnit.Days).ToString("0.0");
            r["managers"] = mgrs.Count; r["queued"] = queued; r["live"] = live; r["cleared"] = cleared; r["worse_managers"] = worse;
            r["top"] = LcTop(by, top);
            return r;
        }
    }
}

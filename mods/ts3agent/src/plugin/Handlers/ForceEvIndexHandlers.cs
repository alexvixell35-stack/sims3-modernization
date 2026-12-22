using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // evindex_force (repro evindex-force, docs/3404). Adds 35 listeners of its own to the global list of an event id nothing
    // else listens to (kPlayCollegiateSports): 30 with target B, 2 with target A, 3 without a target, one of which answers
    // Remove. Sends the event twice with target A and records which listeners ran, in order, then removes the rest.
    // Expected both arms (EA's result): first send u0 a0 u1 a1 u2, second send u0 a0 a1 u2 (u1 removed itself).
    //   Line "evindex force (switch off|on): calls <order>; same as EA yes|no; would .., fixed .., errors .., skipped ..;
    //   verdict: BROKEN|FIXED|WRONG|NOBUG". BROKEN = EA's full walk (would 34040 +2); FIXED = indexed walk (fixed 34041 +2,
    //   skipped 34043 > 0). WRONG = the calls differ from EA's.
    public static partial class Handlers
    {
        static void RegisterForceEvIndex() { Dispatcher.Register("evindex_force", ForceEvIndex); }

        static List<string> sEiCalls = new List<string>();

        static ProcessEventDelegate EiRec(string tag, bool remove)
        {
            return delegate(Event e) { sEiCalls.Add(tag); return remove ? ListenerAction.Remove : ListenerAction.Keep; };
        }

        static int[] EiCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 34044) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static object ForceEvIndex(Args a)
        {
            RequireLive();
            GameObject ta = Sim.ActiveActor, tb = null;
            if (ta == null) throw new McpException("evindex_force: no active Sim");
            foreach (Sim s in Queries.GetObjects<Sim>()) if (s != ta) { tb = s; break; }
            if (tb == null) throw new McpException("evindex_force: no second Sim in the world");
            const EventTypeId id = EventTypeId.kPlayCollegiateSports;
            List<EventListener> mine = new List<EventListener>();
            int[] before = EiCounters(), aft;
            sEiCalls.Clear();
            string first, second;
            try
            {
                for (int i = 0; i < 35; i++)
                {
                    EventListener l;
                    if (i == 0) l = new DelegateListener(id, EiRec("u0", false));
                    else if (i == 10) l = new DelegateListener(id, EiRec("a0", false), null, ta);
                    else if (i == 17) l = new DelegateListener(id, EiRec("u1", true));
                    else if (i == 25) l = new DelegateListener(id, EiRec("a1", false), null, ta);
                    else if (i == 34) l = new DelegateListener(id, EiRec("u2", false));
                    else l = new DelegateListener(id, EiRec("b", false), null, tb);
                    mine.Add(EventTracker.AddListener(l));
                }
                EventTracker.SendEvent(id, null, ta);
                first = string.Join(" ", sEiCalls.ToArray());
                sEiCalls.Clear();
                EventTracker.SendEvent(id, null, ta);
                second = string.Join(" ", sEiCalls.ToArray());
                aft = EiCounters();
            }
            finally { foreach (EventListener l in mine) if (l != null && !l.IsCompleted) EventTracker.RemoveListener(l); }
            bool same = first == "u0 a0 u1 a1 u2" && second == "u0 a0 a1 u2";
            int would = aft[34040] - before[34040], fixedN = aft[34041] - before[34041], err = aft[34042] - before[34042], skipped = aft[34043] - before[34043];
            bool? on = ModOn("evindex");
            string verdict = !same ? "WRONG" : err > 0 ? "NOBUG" : would >= 2 && fixedN == 0 ? "BROKEN" : fixedN >= 2 && would == 0 && skipped > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "evindex force (switch " + (on == true ? "on" : "off") + "): calls " + first + " / " + second + "; same as EA " + (same ? "yes" : "no")
                + "; would " + would + ", fixed " + fixedN + ", errors " + err + ", skipped " + skipped + "; verdict: " + verdict;
            res["would_34040"] = would; res["fixed_34041"] = fixedN; res["errors_34042"] = err; res["skipped_34043"] = skipped;
            return res;
        }
    }
}

using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of WishUpdateTaskCore (wishupdatetaskhh, docs/924 §5.17). Called from WishEngineTest.Main.
// A model of the game's side, written from its rules: a static flag and a static list of managers; SetToUpdate adds a
// manager once; every event runs its listeners and then, unless the flag is set, drains the list (flag on,
// list[0].Update(), Remove(list[0]), flag off in a finally). wishupdatelost is modelled as in Wishes86.cs: a request made
// for the manager whose Update runs, while a drain is about to remove it, is added once more. The hook (Begin / End) and
// the task are the calls WishUpdateTask.cs makes.
static class WishUpdateTaskTest
{
    sealed class World
    {
        public bool Flag;
        public readonly List<object> List = new List<object>();
        public readonly WishUpdateTaskCore.State S = new WishUpdateTaskCore.State();
        public bool On, LostFix;
        public int Tasks;                                   // tasks waiting to run
        public readonly List<string> Log = new List<string>();
        public readonly Dictionary<string, Action<World>> InUpdate = new Dictionary<string, Action<World>>();  // what a manager's Update does
        string mUpdating; bool mLost;

        public void SetToUpdate(string m)
        {
            if (mUpdating == m && List.Contains(m)) mLost = true;
            if (!List.Contains(m)) List.Add(m);
        }

        public void Update(object o)
        {
            string m = (string)o, prev = mUpdating; bool prevLost = mLost;
            mUpdating = m; mLost = false;
            Log.Add(m);
            bool lost;
            try
            {
                Action<World> a;
                if (InUpdate.TryGetValue(m, out a)) a(this);
            }
            finally { lost = mLost; mUpdating = prev; mLost = prevLost; }
            if (lost && LostFix && Flag && WishUpdateTaskCore.DrainRunning(S, Flag) && List.Count > 0 && (string)List[0] == m) List.Add(m);
        }

        // EventTracker.ProcessEvent under the hook. listeners: what the event's listeners do.
        public void Event(Action<World> listeners)
        {
            int voided, back;
            int token = WishUpdateTaskCore.Begin(S, On, ref Flag, List, out voided, out back);
            try
            {
                if (listeners != null) listeners(this);
                if (!Flag)
                {
                    try
                    {
                        Flag = true;
                        while (List.Count > 0) { object m = List[0]; Update(m); List.Remove(List[0]); }
                    }
                    finally { Flag = false; }
                }
            }
            finally
            {
                int moved, merged;
                if (token >= 0 && WishUpdateTaskCore.End(S, token, ref Flag, List, out moved, out merged)) Tasks++;
            }
        }

        // One simulator tick: the waiting task runs. Answers the managers it updated.
        public int Tick()
        {
            int updated = 0;
            while (Tasks > 0)
            {
                Tasks--;
                int token, handed;
                if (!WishUpdateTaskCore.DrainBegin(S, ref Flag, List, out token, out handed)) continue;
                try { WishUpdateTaskCore.Drain(List, Update, ref updated); }
                catch (InvalidOperationException) { }
                finally { WishUpdateTaskCore.DrainEnd(S, token, ref Flag); }
            }
            return updated;
        }

        public string Text() { return string.Join(",", Log.ToArray()); }
        public bool Idle() { return !Flag && List.Count == 0 && S.Mask == 0 && !S.Draining && S.Pending.Count == 0; }
    }

    static World Make(bool on, bool lostFix)
    {
        World w = new World();
        w.On = on; w.LostFix = lostFix;
        return w;
    }

    // One scripted run: events that ask for updates, managers that ask again or send events inside Update. The same
    // script runs in an EA world and in a task world with a tick after every event.
    static string Script(int seed, bool on, bool lostFix)
    {
        World w = Make(on, lostFix);
        uint r = (uint)(seed * 2654435761u + 12345u);
        Func<int, int> next = delegate(int n) { r = r * 1664525u + 1013904223u; return (int)((r >> 8) % (uint)n); };
        string[] names = { "a", "b", "c", "d" };
        int[] again = new int[4];
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            w.InUpdate[names[k]] = delegate(World x)
            {
                if (again[k] <= 0) return;
                again[k]--;
                int how = again[k] % 3;
                if (how == 0) x.SetToUpdate(names[k]);                       // asks again for itself
                else if (how == 1) x.SetToUpdate(names[(k + 1) % 4]);        // asks for another manager
                else x.Event(delegate(World y) { y.SetToUpdate(names[(k + 2) % 4]); });  // an event sent inside Update
            };
        }
        for (int e = 0; e < 12; e++)
        {
            int a = next(4), b = next(4), nested = next(3);
            again[next(4)] = next(3);
            w.Event(delegate(World x)
            {
                x.SetToUpdate(names[a]);
                if (nested == 0) x.Event(delegate(World y) { y.SetToUpdate(names[b]); });
                else if (nested == 1) x.SetToUpdate(names[b]);
            });
            w.Tick();
            w.Log.Add("|");
        }
        return w.Text() + (w.Idle() ? "" : " NOT IDLE");
    }

    public static void Run(Action<bool, string> check)
    {
        // off: EA's tail drains inside the event
        World w = Make(false, false);
        w.Event(delegate(World x) { x.SetToUpdate("a"); x.SetToUpdate("b"); });
        check(w.Text() == "a,b" && w.Tasks == 0 && w.Idle(), "m5 off: the event drains inline, in order");

        // on: nothing inside the event, EA's list empty after it, one task, same order
        w = Make(true, false);
        bool flagInListeners = false;
        w.Event(delegate(World x) { x.SetToUpdate("a"); x.SetToUpdate("b"); flagInListeners = x.Flag; });
        check(w.Text() == "" && flagInListeners && !w.Flag && w.List.Count == 0 && w.S.Pending.Count == 2 && w.Tasks == 1, "m5 on: no update inside the event, the list reads empty, one task");
        w.Event(delegate(World x) { x.SetToUpdate("b"); x.SetToUpdate("c"); });
        check(w.Tasks == 1 && w.S.Pending.Count == 3 && w.List.Count == 0, "m5 on: a second event before the tick merges and starts no second task");
        check(w.Tick() == 3 && w.Text() == "a,b,c" && w.Idle(), "m5 on: the task updates each manager once, oldest request first, flag restored");
        w.Event(null);
        check(w.Tasks == 0 && w.Idle(), "m5 on: an event with no request starts no task");

        // a request made inside Update: lost by EA, kept by wishupdatelost, the same way in the task
        foreach (bool fix in new bool[] { false, true })
        {
            string[] got = new string[2];
            for (int on = 0; on < 2; on++)
            {
                w = Make(on == 1, fix);
                int n = 1;
                w.InUpdate["a"] = delegate(World x) { if (n-- > 0) x.SetToUpdate("a"); };
                w.Event(delegate(World x) { x.SetToUpdate("a"); x.SetToUpdate("b"); });
                w.Tick();
                got[on] = w.Text() + (w.Idle() ? "" : " NOT IDLE");
            }
            check(got[0] == (fix ? "a,b,a" : "a,b") && got[1] == got[0], "m5 re-request inside Update, wishupdatelost " + (fix ? "on: kept" : "off: lost") + ", task = EA (" + got[1] + ")");
        }

        // nested events: none drains; an event sent inside the task's drain is served by that drain (EA's rule)
        w = Make(true, false);
        w.InUpdate["b"] = delegate(World x) { x.Event(delegate(World y) { y.SetToUpdate("c"); check(y.S.Mask == 0 && y.Flag, "m5 an event inside the task's drain takes no mask"); }); };
        w.Event(delegate(World x)
        {
            x.SetToUpdate("a");
            x.Event(delegate(World y) { y.SetToUpdate("b"); });
            check(x.List.Count == 0 && x.S.Pending.Count == 2 && x.Flag && x.S.Mask == 1, "m5 a nested event leaves the list empty and the outer mask in place");
        });
        check(w.Text() == "" && w.Tasks == 1, "m5 nested events: nothing inline, one task");
        check(w.Tick() == 3 && w.Text() == "a,b,c" && w.Idle(), "m5 the drain serves the request an event made inside it");

        // Update throws: flag restored, the manager stays first (EA), the next event and task try again
        w = Make(true, false);
        bool broken = true;
        w.InUpdate["a"] = delegate(World x) { if (broken) throw new InvalidOperationException(); };
        w.Event(delegate(World x) { x.SetToUpdate("a"); x.SetToUpdate("b"); });
        w.Tick();
        check(!w.Flag && !w.S.Draining && w.List.Count == 2 && (string)w.List[0] == "a" && w.S.Pending.Count == 0, "m5 Update throws: flag restored, the manager stays first in EA's list");
        broken = false;
        w.Event(null);
        check(w.Tasks == 1 && w.List.Count == 0, "m5 after a throw: the next event hands the list to a new task");
        check(w.Tick() == 2 && w.Text() == "a,a,b" && w.Idle(), "m5 after a throw: retried, then the rest");

        // switch off while a drain is pending: the next event's tail drains as EA, nothing lost, the late task finds nothing
        w = Make(true, false);
        w.Event(delegate(World x) { x.SetToUpdate("a"); x.SetToUpdate("b"); });
        w.On = false;
        w.Event(delegate(World x) { x.SetToUpdate("c"); });
        check(w.Text() == "a,b,c" && w.S.Pending.Count == 0 && !w.Flag, "m5 switch off while pending: the next event drains them inline, waiting ones first");
        check(w.Tick() == 0 && w.Idle(), "m5 switch off while pending: the late task finds nothing");

        // switch off while a masked event is in flight (a listener yielded): the mask is void, EA drains, the old End does nothing
        w = Make(true, false);
        int v, back, moved, merged;
        int token = WishUpdateTaskCore.Begin(w.S, true, ref w.Flag, w.List, out v, out back);
        w.SetToUpdate("a");
        w.On = false;
        w.Event(delegate(World x) { x.SetToUpdate("b"); });
        check(w.Text() == "a,b" && !w.Flag && w.S.Mask == 0, "m5 switch off under a mask: the mask is void and the event drains as EA");
        w.Flag = true;  // as if EA's own drain ran now
        check(!WishUpdateTaskCore.End(w.S, token, ref w.Flag, w.List, out moved, out merged) && w.Flag, "m5 a void mask's End leaves the flag alone");
        w.Flag = false;

        // two events in flight (the first yielded in a listener): the flag stays up until both ended
        w = Make(true, false);
        int t1 = WishUpdateTaskCore.Begin(w.S, true, ref w.Flag, w.List, out v, out back);
        int t2 = WishUpdateTaskCore.Begin(w.S, true, ref w.Flag, w.List, out v, out back);
        check(t1 >= 0 && t2 >= 0 && w.S.Mask == 2, "m5 an event that starts under another event's mask takes its own");
        w.SetToUpdate("a");
        bool start = WishUpdateTaskCore.End(w.S, t2, ref w.Flag, w.List, out moved, out merged);
        check(start && w.Flag && moved == 1 && w.List.Count == 0, "m5 the first End of two keeps the flag and hands the list over");
        // the task drains while the other event is still in flight
        int dt, handed, upd = 0;
        check(WishUpdateTaskCore.DrainBegin(w.S, ref w.Flag, w.List, out dt, out handed) && w.Flag, "m5 the task drains under another event's mask");
        w.SetToUpdate("b");  // the event in flight asks during the drain
        start = WishUpdateTaskCore.End(w.S, t1, ref w.Flag, w.List, out moved, out merged);
        check(!start && w.Flag && w.List.Count == 2 && moved == 0, "m5 an End during the task's drain keeps the flag and leaves the list to the drain");
        check(WishUpdateTaskCore.Begin(w.S, true, ref w.Flag, w.List, out v, out back) == -1, "m5 an event during the task's drain passes through");
        WishUpdateTaskCore.Drain(w.List, w.Update, ref upd);
        check(WishUpdateTaskCore.DrainEnd(w.S, dt, ref w.Flag) && upd == 2 && w.Text() == "a,b" && w.Idle(), "m5 the drain ends: flag down, both served");

        // the task finds EA's own drain running (it yielded): the waiting managers go to the end of its list
        w = Make(true, false);
        w.S.Pending.Add("a"); w.S.TaskPending = true;
        w.Flag = true; w.List.Add("x");
        check(!WishUpdateTaskCore.DrainBegin(w.S, ref w.Flag, w.List, out dt, out handed) && handed == 1 && w.List.Count == 2 && (string)w.List[1] == "a" && !w.S.Draining && w.Flag,
            "m5 a running EA drain gets the waiting managers at the end of its list");

        // the task destroyed inside a yielding Update
        w = Make(true, false);
        w.S.Pending.Add("a");
        WishUpdateTaskCore.DrainBegin(w.S, ref w.Flag, w.List, out dt, out handed);
        check(WishUpdateTaskCore.DrainLost(w.S, ref w.Flag) && !w.Flag && !w.S.Draining && w.List.Count == 1, "m5 a lost drain: flag down, its manager still listed");
        check(!WishUpdateTaskCore.DrainEnd(w.S, dt, ref w.Flag) && !WishUpdateTaskCore.DrainLost(w.S, ref w.Flag), "m5 a lost drain's own end does nothing");

        // a new world
        w = Make(true, false);
        token = WishUpdateTaskCore.Begin(w.S, true, ref w.Flag, w.List, out v, out back);
        w.S.Pending.Add("a"); w.S.TaskPending = true;
        check(WishUpdateTaskCore.Reset(w.S, ref w.Flag) && !w.Flag && w.S.Pending.Count == 0 && !w.S.TaskPending && w.S.Mask == 0, "m5 new world: waiting managers dropped, the mask's flag cleared");
        check(!WishUpdateTaskCore.End(w.S, token, ref w.Flag, w.List, out moved, out merged), "m5 new world: an old event's End does nothing");
        w.Flag = true;  // EA's own drain, not ours
        check(!WishUpdateTaskCore.Reset(w.S, ref w.Flag) && w.Flag, "m5 new world with nothing held: EA's flag is not touched");

        // give back keeps order
        w = Make(true, false);
        w.S.Pending.Add("a"); w.S.Pending.Add("b"); w.List.Add("c"); w.List.Add("b");
        WishUpdateTaskCore.GiveBack(w.S, false, w.List);
        check(string.Join(",", w.List.ConvertAll<string>(delegate(object o) { return (string)o; }).ToArray()) == "a,c,b", "m5 give back: at the front, in order, no second copy");

        // parity: the task world updates the same managers in the same order as EA, per event
        int same = 0, runs = 0;
        string firstDiff = "";
        foreach (bool fix in new bool[] { false, true })
            for (int seed = 1; seed <= 20; seed++)
            {
                string ea = Script(seed, false, fix), m5 = Script(seed, true, fix);
                runs++;
                if (ea == m5 && ea.IndexOf("NOT IDLE") < 0) same++;
                else if (firstDiff.Length == 0) firstDiff = " seed " + seed + " fix " + fix + ": EA " + ea + " / M5 " + m5;
            }
        check(same == runs, "m5 parity: " + same + "/" + runs + " scripted runs, a tick after every event, equal update logs" + firstDiff);

        check(WishUpdateTaskCore.ProbeVerdict(true, false, 1, 0, false) == "EA" && WishUpdateTaskCore.ProbeVerdict(true, true, 0, 0, true) == "PENDING"
            && WishUpdateTaskCore.ProbeVerdict(true, true, 0, 1, false) == "TASK" && WishUpdateTaskCore.ProbeVerdict(true, true, 1, 0, false) == "DIFF"
            && WishUpdateTaskCore.ProbeVerdict(true, false, 0, 0, true) == "DIFF" && WishUpdateTaskCore.ProbeVerdict(false, true, 0, 0, false) == "NO CASE"
            && WishUpdateTaskCore.ProbeVerdict(true, true, 0, 2, false) == "DIFF", "m5 probe verdicts");

        List<KeyValuePair<ulong, ulong>> gap = new List<KeyValuePair<ulong, ulong>>();
        gap.Add(new KeyValuePair<ulong, ulong>(5, 0)); gap.Add(new KeyValuePair<ulong, ulong>(5, 9)); gap.Add(new KeyValuePair<ulong, ulong>(6, 9));
        check(WishUpdateTaskCore.GapHits(gap, 5, 9) == 2 && WishUpdateTaskCore.GapHits(gap, 5, 7) == 1 && WishUpdateTaskCore.GapHits(gap, 6, 7) == 0
            && WishUpdateTaskCore.GapHits(gap, 7, 9) == 0, "m5 re-arm gap: event id and key match, a key-0 listener hears every key");
    }
}

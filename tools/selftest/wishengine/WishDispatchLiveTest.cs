using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of WishDispatchCore's live part (wishdispatchhh, docs/924 §5.16). Called from WishEngineTest.Main.
// The parity test runs one scripted sequence of arms, disarms and events through two worlds: a model of EventTracker with
// one listener per wish node (EA), and the same model with one listener per (key) that dispatches a LiveList (M1 live).
// The two call logs must be equal.
static class WishDispatchLiveTest
{
    // A model of EventTracker for one event id, written from its rules (docs/924 §5.16): lists by key, the actor's list
    // first and the key-0 list second, a count taken at the start, edits of a list that is being dispatched queued and
    // applied after its loop (adds, then removes), a Remove answer or a throw removes the listener.
    sealed class Listener { public int Key; public Func<int, bool> Call; }  // Call(actor): true = Remove

    sealed class Tracker
    {
        readonly Dictionary<int, List<Listener>> mLists = new Dictionary<int, List<Listener>>();
        readonly List<List<Listener>> mActive = new List<List<Listener>>();
        readonly List<KeyValuePair<List<Listener>, Listener>> mAdd = new List<KeyValuePair<List<Listener>, Listener>>(), mRemove = new List<KeyValuePair<List<Listener>, Listener>>();
        public Action BeforeSend, AfterSend;  // the two ends of the ProcessEvent hook

        public bool Busy(int key)
        {
            List<Listener> l;
            return mLists.TryGetValue(key, out l) && mActive.Contains(l);
        }

        public void Add(Listener x)
        {
            List<Listener> l;
            if (!mLists.TryGetValue(x.Key, out l)) { l = new List<Listener>(); mLists[x.Key] = l; }
            if (mActive.Contains(l)) mAdd.Add(new KeyValuePair<List<Listener>, Listener>(l, x)); else l.Add(x);
        }

        void Remove(List<Listener> l, Listener x)
        {
            if (mActive.Contains(l)) mRemove.Add(new KeyValuePair<List<Listener>, Listener>(l, x)); else l.Remove(x);
        }

        public void Remove(Listener x)
        {
            List<Listener> l;
            if (!mLists.TryGetValue(x.Key, out l)) return;
            Remove(l, x);
            if (l.Count == 0) mLists.Remove(x.Key);
        }

        public void Send(int actor)
        {
            if (BeforeSend != null) BeforeSend();
            try { Lists(actor); }
            finally { if (AfterSend != null) AfterSend(); }
        }

        void Lists(int actor)
        {
            int key = actor;
            while (true)
            {
                List<Listener> l;
                if (mLists.TryGetValue(key, out l))
                {
                    mActive.Add(l);
                    int count = l.Count;
                    for (int i = 0; i < count; i++)
                    {
                        Listener x = l[i];
                        try { if (x.Call(actor)) Remove(l, x); }
                        catch (Exception) { Remove(l, x); }
                    }
                    mActive.RemoveAt(mActive.Count - 1);
                    for (int i = 0; i < mAdd.Count;)
                    {
                        if (mActive.Contains(mAdd[i].Key)) { i++; continue; }
                        mAdd[i].Key.Add(mAdd[i].Value);
                        mAdd.RemoveAt(i);
                    }
                    for (int i = 0; i < mRemove.Count;)
                    {
                        if (mActive.Contains(mRemove[i].Key)) { i++; continue; }
                        mRemove[i].Key.Remove(mRemove[i].Value);
                        mRemove.RemoveAt(i);
                    }
                    if (l.Count == 0) mLists.Remove(key);
                }
                if (key == 0) break;
                key = 0;
            }
        }
    }

    sealed class Node { public int Id, Key, Calls; public object Armed; }

    abstract class World
    {
        public readonly Tracker T = new Tracker();
        public readonly List<string> Log = new List<string>();
        public readonly SortedDictionary<int, Node> Armed = new SortedDictionary<int, Node>();
        public int NextId = 100, Depth, Removes, Throws, Nested, MidAdds, MidRemoves;
        public abstract void Arm(Node n);
        public abstract void Disarm(Node n);

        public Node Make(int key) { Node n = new Node(); n.Id = NextId++; n.Key = key; return n; }
        public void ArmNew(int key) { Node n = Make(key); Armed[n.Id] = n; Arm(n); }
        public void DisarmNode(Node n) { Armed.Remove(n.Id); Disarm(n); }

        static int Hash(int a, int b) { unchecked { uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15; return (int)(h & 0x7fffffff); } }

        // What a node does when its listener is called: the same in both worlds, from the node's id and call count only.
        public bool Called(Node n, int actor)
        {
            Log.Add(n.Id + "k" + n.Key + (Depth > 0 ? "'" : ""));
            int h = Hash(n.Id, n.Calls++), d = h % 20;
            if (d == 0) { Removes++; Armed.Remove(n.Id); return true; }
            if (d == 1) { Throws++; Armed.Remove(n.Id); throw new InvalidOperationException("listener throws"); }
            bool room = Armed.Count < 24;  // keeps the lists small: every call can add
            if (d == 2 || d == 3) { if (room) { MidAdds++; ArmNew(n.Key); } }
            else if (d == 4) { if (room) { MidAdds++; ArmNew(0); } }
            else if (d == 5 || d == 6)
            {
                // disarm another armed node (EA still calls it later in this loop when it was in the list)
                Node pick = null; int k = (h / 20) % Math.Max(1, Armed.Count), i = 0;
                foreach (Node x in Armed.Values) if (i++ == k) { pick = x; break; }
                if (pick != null && pick != n) { MidRemoves++; DisarmNode(pick); }
            }
            else if (d == 7) { if (Armed.ContainsKey(n.Id)) { Disarm(n); Arm(n); } }  // a repeatable node re-arms: a new listener at the end of the list
            else if (d == 8 && Depth < 2) { Nested++; Depth++; try { T.Send(actor); } finally { Depth--; } }
            return false;
        }
    }

    sealed class EaWorld : World
    {
        public override void Arm(Node n)
        {
            Listener x = new Listener(); x.Key = n.Key; x.Call = delegate (int actor) { return Called(n, actor); };
            n.Armed = x;
            T.Add(x);
        }
        public override void Disarm(Node n) { if (n.Armed != null) { T.Remove((Listener)n.Armed); n.Armed = null; } }
    }

    // The glue Fixes.Wv* has around LiveList (WishDispatchLive.cs): one tracker listener per key, added with the first
    // node and removed when the list settles empty; waiting edits settle at the next edit and at both ends of every event
    // (a nested event that ends leaves its lists settled before the outer event reaches them).
    sealed class M1World : World
    {
        sealed class Tok { public Node N; }  // one per arm, as EA makes one listener object per ResetListener
        sealed class Slot { public int Key; public WishDispatchCore.LiveList List = new WishDispatchCore.LiveList(); public Listener Mgr; public bool Closed; }
        readonly Dictionary<int, Slot> mSlots = new Dictionary<int, Slot>();
        readonly Dictionary<object, Slot> mWhere = new Dictionary<object, Slot>();
        readonly List<Slot> mPending = new List<Slot>();
        int mActor;

        public M1World() { T.BeforeSend = Settle; T.AfterSend = Settle; }

        void Queue(Slot s) { if (s.List.HasPending && !mPending.Contains(s)) mPending.Add(s); }

        void CloseIfEmpty(Slot s)
        {
            if (s.Closed || s.List.Items.Count > 0 || s.List.HasPending) return;
            s.Closed = true;
            T.Remove(s.Mgr);
            mSlots.Remove(s.Key);
        }

        void Settle()
        {
            for (int i = mPending.Count - 1; i >= 0; i--)
            {
                Slot s = mPending[i];
                if (!s.List.Settle(T.Busy(s.Key))) continue;
                mPending.RemoveAt(i);
                CloseIfEmpty(s);
            }
        }

        int Step(object o, object ev) { return Called(((Tok)o).N, mActor) ? WishDispatchCore.StepRemove : WishDispatchCore.StepKeep; }

        public override void Arm(Node n)
        {
            Slot s;
            if (!mSlots.TryGetValue(n.Key, out s))
            {
                s = new Slot(); s.Key = n.Key;
                Slot slot = s;
                s.Mgr = new Listener(); s.Mgr.Key = n.Key;
                s.Mgr.Call = delegate (int actor)
                {
                    if (slot.Closed) return true;
                    int saved = mActor; mActor = actor;
                    List<object> removed = null;
                    try { WishDispatchCore.Dispatch(slot.List, Step, null, ref removed); }
                    finally { mActor = saved; }
                    if (removed != null) foreach (object o in removed) mWhere.Remove(o);
                    Queue(slot);
                    return false;
                };
                mSlots[n.Key] = s;
                T.Add(s.Mgr);
            }
            Tok t = new Tok(); t.N = n;
            s.List.Add(t, T.Busy(s.Key));
            mWhere[t] = s;
            n.Armed = t;
            Queue(s);
        }

        public override void Disarm(Node n)
        {
            Slot s;
            object t = n.Armed;
            if (t == null) return;
            n.Armed = null;
            if (!mWhere.TryGetValue(t, out s)) return;
            mWhere.Remove(t);
            s.List.Remove(t, T.Busy(s.Key));
            if (s.List.HasPending) Queue(s); else CloseIfEmpty(s);
        }
    }

    static void Drive(World w, int seed)
    {
        Random r = new Random(seed);
        for (int i = 0; i < 6; i++) w.ArmNew(1 + i % 2);
        w.ArmNew(0);
        for (int step = 0; step < 600; step++)
        {
            int op = r.Next(10);
            if (op < 2) { if (w.Armed.Count < 24) w.ArmNew(r.Next(3)); }  // key 0 = third-party
            else if (op == 2 && w.Armed.Count > 0)
            {
                int k = r.Next(w.Armed.Count), i = 0;
                Node pick = null;
                foreach (Node x in w.Armed.Values) if (i++ == k) { pick = x; break; }
                w.DisarmNode(pick);
            }
            else { int ac = r.Next(3); w.Log.Add("e" + step + "a" + ac); w.T.Send(ac); }  // actor 0 = an event with no actor: key-0 list only
        }
    }

    public static void Run(Action<bool, string> check)
    {
        // LiveList: EventTracker's edit rules
        WishDispatchCore.LiveList l = new WishDispatchCore.LiveList();
        object a = "a", b = "b", c = "c", d = "d";
        l.Add(a, false); l.Add(b, false); l.Add(c, false);
        List<object> calls = new List<object>(), removed = null;
        int threw = WishDispatchCore.Dispatch(l, delegate (object o, object ev)
        {
            calls.Add(o);
            if (o == a) { l.Remove(c, false); l.Add(d, false); }  // inside the dispatch: both wait
            if (o == b) throw new InvalidOperationException();
            return WishDispatchCore.StepKeep;
        }, null, ref removed);
        check(calls.Count == 3 && calls[2] == c, "an entry removed during the dispatch is still called in that loop");
        check(!calls.Contains(d), "an entry added during the dispatch is not called for that event");
        check(threw == 1 && removed != null && removed.Count == 1 && removed[0] == b, "an entry that throws is taken out");
        check(l.Items.Count == 3 && l.HasPending, "edits wait while the dispatch runs");
        check(l.Settled().Count == 2 && l.Settled()[0] == a && l.Settled()[1] == d, "settled view: a, d");
        check(!l.Settle(true) && l.Items.Count == 3, "still busy (the tracker list is being dispatched): nothing applied");
        check(l.Settle(false) && l.Items.Count == 2 && l.Items[0] == a && l.Items[1] == d && !l.HasPending, "settled: adds, then removes");
        l.Add(b, true);
        l.Add(c, false);
        check(l.Items.Count == 4 && l.Items[2] == b && l.Items[3] == c, "a waiting add lands before a later direct add");
        removed = null;
        WishDispatchCore.Dispatch(l, delegate (object o, object ev) { return o == a ? WishDispatchCore.StepRemove : WishDispatchCore.StepSkip; }, null, ref removed);
        l.Settle(false);
        check(l.Items.Count == 3 && l.Items[0] == d && removed.Count == 1, "a Remove answer takes the entry out; Skip keeps it");
        l.Clear();
        check(l.Items.Count == 0 && !l.HasPending && l.Depth == 0, "clear");

        // parity with EA's per-listener order, over scripted runs with removes, throws, edits and nested events inside calls
        int events = 0, removes = 0, throws = 0, nested = 0, midAdds = 0, midRemoves = 0;
        bool same = true;
        string first = "";
        for (int seed = 1; seed <= 40; seed++)
        {
            EaWorld ea = new EaWorld(); M1World m1 = new M1World();
            Drive(ea, seed); Drive(m1, seed);
            events += ea.Log.Count; removes += ea.Removes; throws += ea.Throws; nested += ea.Nested; midAdds += ea.MidAdds; midRemoves += ea.MidRemoves;
            bool eq = true;
            for (int i = 0; eq && i < ea.Log.Count && i < m1.Log.Count; i++)
                if (ea.Log[i] != m1.Log[i]) { eq = false; first = "seed " + seed + " at " + i + ": EA " + string.Join(" ", ea.Log.GetRange(Math.Max(0, i - 12), Math.Min(13, i + 1)).ToArray()) + ", M1 " + m1.Log[i]; }
            if (eq && ea.Log.Count != m1.Log.Count) { eq = false; first = "seed " + seed + ": EA " + ea.Log.Count + " entries, M1 " + m1.Log.Count; }
            if (!eq) { same = false; break; }
        }
        check(same, "parity: the index calls the nodes EA's listeners call, in the same order" + (same ? "" : " (" + first + ")"));
        check(events > 5000 && removes > 50 && throws > 50 && nested > 50 && midAdds > 100 && midRemoves > 50,
            "the parity runs cover removes, throws, nested events and edits inside a dispatch (" + events + "/" + removes + "/" + throws + "/" + nested + "/" + midAdds + "/" + midRemoves + ")");

        // LiveVerdict(live, hasProbe, nodeCalled, indexCalls, calls, sameAsOff)
        check(WishDispatchCore.LiveVerdict(false, false, false, 0, 0, false) == "NO CASE", "no probe node: NO CASE");
        check(WishDispatchCore.LiveVerdict(false, true, true, 0, 3, false) == "EA", "off, node called by EA's listener: EA");
        check(WishDispatchCore.LiveVerdict(false, true, true, 1, 3, false) == "DIFF", "off, and the index called something: DIFF");
        check(WishDispatchCore.LiveVerdict(true, true, true, 3, 3, true) == "INDEX", "on, every call from the index, same as off: INDEX");
        check(WishDispatchCore.LiveVerdict(true, true, true, 2, 3, true) == "DIFF", "on, a call not from the index: DIFF");
        check(WishDispatchCore.LiveVerdict(true, true, true, 3, 3, false) == "DIFF", "on, other nodes or order than off: DIFF");
        check(WishDispatchCore.LiveVerdict(true, true, false, 3, 3, true) == "DIFF", "the probe node was not called: DIFF");
    }
}

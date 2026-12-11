using System;
using System.Collections;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of DcWokeCore (docs/896): equals the old rule (wasSleeping && active.Contains && !sleeping.Contains).
static class DcWokeTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }
    sealed class Node { public int Id; public Node(int i) { Id = i; } }
    sealed class EqNode { public override bool Equals(object o) { return o is EqNode; } public override int GetHashCode() { return 1; } }

    static List<object> Old(IList was, IList active, IList sleeping)
    {
        List<object> r = new List<object>();
        foreach (object o in was) if (o != null && active.Contains(o) && !sleeping.Contains(o)) r.Add(o);
        return r;
    }

    static void Main()
    {
        Random rnd = new Random(7);
        for (int t = 0; t < 400; t++)
        {
            int n = rnd.Next(0, 30);
            Node[] pool = new Node[n];
            for (int i = 0; i < n; i++) pool[i] = new Node(i);
            List<object> was = new List<object>(), act = new List<object>(), slp = new List<object>();
            foreach (Node x in pool)
            {
                if (rnd.Next(2) == 0) was.Add(x);
                if (rnd.Next(2) == 0) act.Add(x);
                if (rnd.Next(3) == 0) slp.Add(x);
            }
            if (rnd.Next(5) == 0) was.Add(null);
            if (was.Count > 2 && rnd.Next(4) == 0) was.Add(was[0]);  // duplicate kept twice, as the old loop did
            List<object> a = Old(was, act, slp), b = DcWokeCore.Woke(was, act, slp);
            bool same = a.Count == b.Count;
            for (int i = 0; same && i < a.Count; i++) same = ReferenceEquals(a[i], b[i]);
            Check(same, "random case " + t + ": " + a.Count + " vs " + b.Count);
        }
        EqNode e1 = new EqNode(), e2 = new EqNode();
        List<object> w = DcWokeCore.Woke(new List<object> { e1 }, new List<object> { e1 }, new List<object> { e2 });
        Check(w.Count == 1, "an Equals override does not make another node 'still sleeping' (reference identity)");
        w = DcWokeCore.Woke(new List<object> { e1 }, new List<object> { e2 }, new List<object>());
        Check(w.Count == 0, "an Equals override does not make another node 'active'");
        // identity-hash collisions between distinct nodes whose Equals says "equal" must not merge them
        List<object> many = new List<object>(), others = new List<object>();
        for (int i = 0; i < 20000; i++) { many.Add(new EqNode()); others.Add(new EqNode()); }
        Check(DcWokeCore.Woke(many, many, others).Count == 20000, "20000 woken nodes kept apart from 20000 sleeping look-alikes");
        Check(DcWokeCore.Woke(null, new List<object>(), new List<object>()).Count == 0, "null wasSleeping");
        Check(DcWokeCore.Woke(new List<object> { e1 }, null, new List<object>()).Count == 0, "null active");
        Check(DcWokeCore.Woke(new List<object> { e1 }, new List<object> { e1 }, null).Count == 0, "null sleeping");
        Check(DcWokeCore.RefSet(new List<object> { null, e1, e2 }).Count == 2, "RefSet: nulls dropped, overrides kept apart");
        Console.WriteLine(sFails == 0 ? "dcafterset selftest: ok" : "dcafterset selftest: " + sFails + " FAIL");
        if (sFails != 0) Environment.Exit(1);
    }
}

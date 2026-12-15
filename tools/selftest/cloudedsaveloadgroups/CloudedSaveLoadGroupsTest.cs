using System;
using System.Collections.Generic;
using Ts3Fixes;

// Self-check of the save-load group wait index (mods/ts3fixes/src/CloudedSaveLoadCore.cs, docs/389 S4): the counter result must
// equal the old per-call rescan (a group is ready when none of its attached objects is still held).
static class CloudedSaveLoadGroupsTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // basic: group 100 attaches 1,2; group 101 attaches 2 and group 100
        CslGroupIndex gi = new CslGroupIndex();
        gi.Add(100, new List<int> { 1, 2 }, false);
        gi.Add(101, new List<int> { 2, 100 }, false);
        gi.Add(102, new List<int>(), true);
        Check(gi.TakeReady(delegate(int g) { return new List<int>(); }).Count == 0, "nothing ready at build");
        gi.Resolve(1); Check(gi.TakeReady(delegate(int g) { return new List<int>(); }).Count == 0, "one waiter left");
        gi.Resolve(1); Check(gi.TakeReady(delegate(int g) { return new List<int>(); }).Count == 0, "resolve is idempotent");
        gi.Resolve(2); List<int> r = gi.TakeReady(delegate(int g) { return new List<int>(); });
        Check(r.Count == 1 && r[0] == 100, "100 ready, 101 still waits on group 100");
        gi.Resolve(100); r = gi.TakeReady(delegate(int g) { return new List<int>(); });
        Check(r.Count == 1 && r[0] == 101, "101 ready after group 100 is post-loaded");
        Check(gi.Unsure().Count == 1 && gi.Unsure()[0] == 102, "unreadable group stays on the old test");
        Check(gi.TakeReady(delegate(int g) { return new List<int>(); }).Count == 0, "queue drained");
        // an object attached after the hold: the zero-count recheck keeps the group waiting, then releases it
        CslGroupIndex lt = new CslGroupIndex();
        List<int> late = new List<int>();
        lt.Add(200, new List<int> { 1 }, false);
        lt.Resolve(1);
        late.Add(5);   // 5 attached to 200 after the hold and still held
        List<int> got1 = lt.TakeReady(delegate(int g) { return new List<int>(late); });
        Check(got1.Count == 0, "late attach: group 200 keeps waiting");
        lt.Resolve(5); late.Clear();
        got1 = lt.TakeReady(delegate(int g) { return new List<int>(late); });
        Check(got1.Count == 1 && got1[0] == 200, "late attach: released once the late object is post-loaded");
        CslGroupIndex ur = new CslGroupIndex();
        ur.Add(300, new List<int> { 1 }, false); ur.Resolve(1);
        Check(ur.TakeReady(delegate(int g) { return null; }).Count == 0 && ur.Unsure().Contains(300), "unreadable at recheck: old test");
        // random: counter result equals the rescan, step by step
        Random rnd = new Random(7);
        for (int round = 0; round < 300; round++)
        {
            int objs = 1 + rnd.Next(40), groups = 1 + rnd.Next(15);
            HashSet<int> held = new HashSet<int>();
            for (int i = 0; i < objs; i++) held.Add(i);
            Dictionary<int, List<int>> att = new Dictionary<int, List<int>>();
            CslGroupIndex ix = new CslGroupIndex();
            HashSet<int> waiting = new HashSet<int>();
            for (int g = 0; g < groups; g++)
            {
                int gid = 1000 + g; held.Add(gid);
                List<int> a = new List<int>();
                for (int i = 0; i < objs; i++) if (rnd.Next(5) == 0) a.Add(i);
                if (g > 0 && rnd.Next(3) == 0) a.Add(1000 + rnd.Next(g));   // a group attaching an earlier group
                att[gid] = a;
                if (a.Count > 0) { waiting.Add(gid); ix.Add(gid, a, false); }
            }
            CslHeldNow now = delegate(int g) { List<int> h = new List<int>(); foreach (int k in att[g]) if (held.Contains(k)) h.Add(k); return h; };
            List<int> order = new List<int>(held);
            for (int i = order.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); int t = order[i]; order[i] = order[j]; order[j] = t; }
            int at = 0;
            while (at < order.Count)
            {
                // one "page-in": a batch of objects (non-group first) leaves the held set, then groups are checked as CslGroups(false)
                int n = 1 + rnd.Next(4);
                for (int c = 0; c < n && at < order.Count; c++, at++)
                {
                    int k = order[at];
                    if (waiting.Contains(k)) continue;   // a waiting group leaves only through the ready list
                    held.Remove(k); ix.Resolve(k);
                }
                List<int> want = new List<int>();
                foreach (int g in waiting) { bool w = false; foreach (int k in att[g]) if (held.Contains(k)) w = true; if (!w) want.Add(g); }
                want.Sort();
                List<int> got = ix.TakeReady(delegate(int g) { return now(g); }); got.Sort();
                Check(want.Count == got.Count && string.Join(",", want.ConvertAll(x => x.ToString()).ToArray()) == string.Join(",", got.ConvertAll(x => x.ToString()).ToArray()), "round " + round + ": ready set equals the rescan");
                foreach (int g in want) { waiting.Remove(g); held.Remove(g); ix.Resolve(g); }
            }
        }
        Console.WriteLine(sFail == 0 ? "cloudedsaveloadgroups: ok" : "cloudedsaveloadgroups: " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}

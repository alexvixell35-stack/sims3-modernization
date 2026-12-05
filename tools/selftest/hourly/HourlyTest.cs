using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of HourlyCore (outfitwaitsavedcache, hourlyspread; docs/358 §17).
static class HourlyTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // A model of the game: a table of live tasks, the managers' lists, and the pass in both forms.
    sealed class World
    {
        public readonly Dictionary<ulong, bool> Table = new Dictionary<ulong, bool>();  // id -> is an AlarmOneShot
        public readonly List<ulong> Lists = new List<ulong>();  // ids in some manager's list (ended tasks may linger)
        public readonly List<ulong> Saved = new List<ulong>();
        public bool Walked;
        ulong mNext = 1;

        public ulong Add(bool oneShot, bool inList) { ulong id = mNext++; Table[id] = oneShot; if (inList) Lists.Add(id); return id; }
        public void End(ulong id, bool leaveInList) { Table.Remove(id); if (!leaveInList) Lists.Remove(id); }
        public void Load() { Lists.Clear(); Walked = false; Saved.Clear(); }  // a load: the tasks stay, the lists are not saved

        public List<ulong> FullWalk()
        {
            List<ulong> r = new List<ulong>();
            foreach (KeyValuePair<ulong, bool> kv in Table) if (kv.Value) r.Add(kv.Key);
            return r;
        }

        // the pass's candidates, as OutfitWaitSaved.cs builds them
        public List<ulong> Pass(bool cacheOn, out bool walked)
        {
            walked = HourlyCore.Walk(cacheOn, Walked, true);
            if (walked)
            {
                List<ulong> r = FullWalk();
                if (cacheOn) { Saved.Clear(); Saved.AddRange(r); Walked = true; }
                return r;
            }
            List<ulong> ids = new List<ulong>();
            for (int i = Saved.Count - 1; i >= 0; i--)
            {
                bool one;
                if (!Table.TryGetValue(Saved[i], out one) || !one) Saved.RemoveAt(i);
                else if (!ids.Contains(Saved[i])) ids.Add(Saved[i]);
            }
            foreach (ulong id in Lists)
            {
                bool one;
                if (Table.TryGetValue(id, out one) && one && !ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }
    }

    static bool Same(List<ulong> a, List<ulong> b) { return a.Count == b.Count && HourlyCore.Missed(a, b) == 0 && HourlyCore.Missed(b, a) == 0; }

    static int Main()
    {
        Check(HourlyCore.Walk(false, true, true) && HourlyCore.Walk(false, false, true), "cache off: every pass walks (the old pass)");
        Check(HourlyCore.Walk(true, false, true), "cache on: the first pass of a load walks (saved tasks are in no list)");
        Check(!HourlyCore.Walk(true, true, true), "cache on, walked this load: no walk");
        Check(HourlyCore.Walk(true, true, false), "no list field: every pass walks");
        Check(HourlyCore.Missed(new ulong[] { 1, 2, 3 }, new ulong[] { 3, 1, 2, 9 }) == 0, "verify: a cached superset misses nothing");
        Check(HourlyCore.Missed(new ulong[] { 1, 2, 3 }, new ulong[] { 1 }) == 2 && HourlyCore.Missed(new ulong[0], new ulong[0]) == 0, "verify: missing ids counted");

        // the cached pass sees the same tasks as the full walk, pass after pass, over a seeded random history
        Random rnd = new Random(1205);
        World w = new World();
        int passes = 0, cachedPasses = 0, mismatch = 0, pruned = 0;
        List<ulong> live = new List<ulong>();
        for (int step = 0; step < 20000; step++)
        {
            int op = rnd.Next(100);
            if (op < 40) live.Add(w.Add(rnd.Next(3) != 0, true));  // a yielding alarm fires: the task is in a list; other objects are not tasks
            else if (op < 45) w.Add(false, false);
            else if (op < 80 && live.Count > 0)
            {
                int i = rnd.Next(live.Count);
                w.End(live[i], rnd.Next(4) == 0);  // ended; one in four destroyed from outside, so it lingers in the list
                live.RemoveAt(i);
            }
            else if (op < 82) w.Load();  // save + load: live tasks become saved-stack tasks
            else if (op < 100)
            {
                bool walked;
                int before = w.Saved.Count;
                List<ulong> got = w.Pass(true, out walked);
                passes++;
                if (!walked) { cachedPasses++; pruned += before - w.Saved.Count; }
                if (!Same(got, w.FullWalk())) mismatch++;
            }
        }
        Check(passes > 2000 && cachedPasses > 1500 && pruned > 100, "model ran: " + passes + " passes, " + cachedPasses + " cached, " + pruned + " ended saved ids dropped");
        Check(mismatch == 0, "cached candidates = full walk on every pass (" + mismatch + " differ)");

        // control: a task made outside a list after the walk is the one case the cache would miss; verify counts it
        World c = new World();
        bool cw;
        c.Pass(true, out cw);
        ulong stray = c.Add(true, false);
        List<ulong> cached = c.Pass(true, out cw);
        Check(!cw && HourlyCore.Missed(c.FullWalk(), cached) == 1 && !cached.Contains(stray), "control: an AlarmOneShot outside every list is missed and verify reports it");

        Check(HourlyCore.Start(false, false) == HourlyCore.kInline && HourlyCore.Start(false, true) == HourlyCore.kInline, "spread off: all passes in the alarm callback");
        Check(HourlyCore.Start(true, false) == HourlyCore.kSpread, "spread on: a task takes the passes");
        Check(HourlyCore.Start(true, true) == HourlyCore.kBusy, "spread on, last hour's task still going: no second task");
        bool order = true;
        for (int i = 0; i < 21; i++) order &= HourlyCore.Tick(true, i) == i && HourlyCore.Tick(false, i) == 0 && (i == 0 || HourlyCore.Tick(true, i) > HourlyCore.Tick(true, i - 1));
        Check(order, "spread keeps the pass order, one pass a tick; off = one tick");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

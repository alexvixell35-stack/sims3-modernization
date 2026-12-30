// Offline test of LotJournalCore (docs/389 N2): on random toy worlds the journal-driven note must give the same ours set as a
// world query every frame (alive objects), fall back on overflow, and flag a data object no create announced.
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class JournalTest
{
    class Obj { public ulong Id; public bool Data, Foreign; public int Made, ProxyAt, VisibleAt, DeadAt = int.MaxValue; public bool Logged = true; }

    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    // one window of `frames` noting frames; returns misses
    static int Run(int seed, int cap, bool dropOne, out bool same, out int queries, out int frames)
    {
        Random r = new Random(seed);
        List<Obj> world = new List<Obj>();
        List<ulong> ring = new List<ulong>();   // journal records (index = seq)
        ulong next = 1;
        int now = 0;
        Func1 make = delegate(bool data, int lagProxy, int lagVis, bool logged)
        {
            Obj o = new Obj { Id = next++, Data = data, Made = now, ProxyAt = now + lagProxy, VisibleAt = now + lagProxy + lagVis, Logged = logged };
            world.Add(o);
            if (logged) ring.Add(o.Id);
        };
        for (int i = 0; i < 40; i++) { make(r.Next(4) == 0, 0, 0, true); }
        foreach (Obj o in world) o.Foreign = true;   // in the world when the window starts
        Dictionary<ulong, bool> refOurs = new Dictionary<ulong, bool>(), jOurs = new Dictionary<ulong, bool>();
        LotJournalCore c = new LotJournalCore();
        int ringBase = 0;   // records before the window are older than the ring reader cares about
        LotJournalCore.IdAt idAt = delegate(int s) { if (s < 0 || s >= ring.Count || ring.Count - s > cap) return 0; return ring[s]; };
        LotJournalCore.KindOf kind = delegate(ulong id)
        {
            Obj o = world.Find(x => x.Id == id);
            if (o == null || o.DeadAt <= now || o.ProxyAt > now) return LotJournalCore.kNoProxy;
            return o.Data ? LotJournalCore.kData : LotJournalCore.kNotData;
        };
        frames = 120 + r.Next(200);
        bool dropped = false;
        for (int f = 0; f < frames; f++)
        {
            now++;
            int k = r.Next(cap > 64 ? 40 : 12);
            if (f > 30 && r.Next(3) == 0) k = 0;   // quiet stretches
            for (int i = 0; i < k; i++)
            {
                bool data = r.Next(300) == 0;
                bool logged = !(dropOne && data && !dropped && f > 5);
                if (!logged) dropped = true;
                make(data, r.Next(3) == 0 ? r.Next(4) : 0, r.Next(4) == 0 ? r.Next(6) : 0, logged);
            }
            foreach (Obj o in world) if (o.DeadAt == int.MaxValue && r.Next(400) == 0) o.DeadAt = now;
            // reference: query every frame
            foreach (Obj o in world) if (o.Data && o.VisibleAt <= now && o.DeadAt > now && !o.Foreign) refOurs[o.Id] = true;
            // journal
            int head = ring.Count;
            bool ok = c.Read(head, cap, idAt, kind);
            if (c.NeedQuery(ok, kind))
            {
                foreach (Obj o in world)
                {
                    if (!o.Data || o.VisibleAt > now || o.DeadAt <= now) continue;
                    bool ann = c.Seen(o.Id);
                    if (o.Foreign) continue;
                    if (!jOurs.ContainsKey(o.Id)) c.Added(ann);
                    jOurs[o.Id] = true;
                }
                c.After(head);
            }
        }
        // compare alive members (the sweep only touches alive objects)
        same = true;
        foreach (Obj o in world)
        {
            if (o.DeadAt <= now) continue;
            if (refOurs.ContainsKey(o.Id) != jOurs.ContainsKey(o.Id)) same = false;
        }
        queries = c.Queries;
        ringBase++;
        return c.Misses;
    }
    delegate void Func1(bool data, int lagProxy, int lagVis, bool logged);

    static int Main()
    {
        int skipped = 0, total = 0, q, fr;
        bool same;
        for (int seed = 1; seed <= 200; seed++)
        {
            int m = Run(seed, 4096, false, out same, out q, out fr);
            Check(same, "journal != query every frame, seed " + seed);
            Check(m == 0, "miss without a dropped record, seed " + seed);
            skipped += fr - q; total += fr;
        }
        Check(skipped * 2 > total, "the journal skipped too few queries: " + skipped + " of " + total);
        // overflow: a tiny ring falls back (queries) and stays exact
        for (int seed = 1; seed <= 50; seed++)
        {
            Run(seed, 8, false, out same, out q, out fr);
            Check(same, "overflow fallback != query every frame, seed " + seed);
        }
        // a data object no record announced: caught by a query (check or maybe), then query every frame
        int caught = 0;
        for (int seed = 1; seed <= 50; seed++)
        {
            int m = Run(seed, 4096, true, out same, out q, out fr);
            if (m > 0) caught++;
        }
        Check(caught > 40, "missed records were caught in only " + caught + " of 50 runs");
        // unit rules
        LotJournalCore c = new LotJournalCore();
        Check(!c.Read(10, 4096, delegate(int s) { return 1; }, delegate(ulong id) { return 0; }) && c.Baseline && c.Seq == 10, "first read must ask for a query (baseline)");
        Check(c.NeedQuery(false, delegate(ulong id) { return 0; }) && c.Queries == 1, "baseline queries");
        c.After(10);
        Check(c.Seq == 10, "after sets the read point");
        Check(c.Read(12, 4096, delegate(int s) { return (ulong)s + 100; }, delegate(ulong id) { return 0; }) && !c.NeedQuery(true, delegate(ulong id) { return 0; }), "two non-data creates: skip");
        Check(c.Read(13, 4096, delegate(int s) { return 7; }, delegate(ulong id) { return 2; }) && c.NeedQuery(true, delegate(ulong id) { return 2; }) && c.Maybe.Count == 1, "a data create: query");
        Check(c.Seen(7) && !c.Seen(7) && !c.Added(true), "announced id: no miss");
        Check(c.Added(false) && c.Miss, "unannounced id: miss");
        c.After(13);
        Check(c.Seq == -1 && !c.Read(14, 4096, delegate(int s) { return 1; }, delegate(ulong id) { return 0; }), "after a miss every frame queries");
        c.Reset();
        Check(c.Seq == -1 && !c.Miss && c.Maybe.Count == 0, "reset");
        LotJournalCore d = new LotJournalCore();
        d.Seq = 0;
        Check(!d.Read(5000, 4096, delegate(int s) { return 1; }, delegate(ulong id) { return 0; }) && d.Baseline && d.Seq == 5000 && d.Creates == 4096, "overflow: baseline over the last cap records");
        d.After(5000);
        Check(!d.Read(5003, 4096, delegate(int s) { return s == 5001 ? 0UL : 5UL; }, delegate(ulong id) { return 0; }) && d.Seq == -1, "overwritten while read: baseline");
        d.Seq = 0; d.Baseline = false; d.Maybe.Clear();
        Check(d.Read(1, 4096, delegate(int s) { return 9; }, delegate(ulong id) { return 1; }) && !d.NeedQuery(true, delegate(ulong id) { return 1; }) && d.Maybe.Count == 1, "no proxy yet: a maybe, no query");
        Check(d.NeedQuery(true, delegate(ulong id) { return 2; }) && d.Maybe.Count == 1, "its proxy turns into a data object: query");
        for (int i = 0; i < LotJournalCore.kNullAge; i++) d.NeedQuery(true, delegate(ulong id) { return 1; });
        Check(d.Maybe.Count == 0, "no-proxy maybe dropped after kNullAge frames");
        int v = 0;
        LotJournalCore e = new LotJournalCore();
        e.Seq = 0; e.Baseline = false;
        for (int i = 0; i < 200; i++) { e.Read(0, 4096, null, null); if (e.NeedQuery(true, null)) v++; }
        Check(v == 200 / LotJournalCore.kVerifyEvery, "check query every kVerifyEvery skipped frames: " + v);
        Console.WriteLine(sFails == 0 ? "cloudedlotjournal: PASS (journal == query every frame on 250 toy windows, skipped " + skipped + " of " + total + " queries; " + caught + "/50 dropped records caught)" : "cloudedlotjournal: FAIL " + sFails);
        return sFails == 0 ? 0 : 1;
    }
}

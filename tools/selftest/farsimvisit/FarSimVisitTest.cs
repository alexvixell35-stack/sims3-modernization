using System;
using System.Collections.Generic;
using Ts3Fixes;
using FM = Ts3Fixes.FarSimModel;

// Offline self-check of FS-12 (mods/ts3fixes/src/FarSimVisitCore.cs, docs/355 §8.8): visit caps per lot and per sim hour,
// the hour window, draw order (slot 8 of FarSimModel's draw, ties by id) and its independence of the input order, the
// prebuilt set (no leak), the due table. Mutation cases: each cap removed, and id order in place of draw order, must fail
// the check that guards it.
static class FarSimVisitTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    const long Hour = 2250;  // 60 sim minutes at 37.5 ticks a minute
    const ulong Seed = 0x9c41d2e07b53a611UL;

    static FarSimVisitCore.Cand C(ulong id, ulong lot)
    {
        return new FarSimVisitCore.Cand(id, lot, FM.Draw(FM.Seed(Seed, id, FM.kModelVersion), 1, 12, 0, FarSimVisitCore.SlotVisitLive));
    }

    static List<FarSimVisitCore.Cand> Many(int perLot, params ulong[] lots)
    {
        List<FarSimVisitCore.Cand> l = new List<FarSimVisitCore.Cand>();
        ulong id = 7215113988226514UL;
        foreach (ulong lot in lots) for (int i = 0; i < perLot; i++) l.Add(C(id++, lot));
        return l;
    }

    static int MaxPerLot(FarSimVisitCore v, params ulong[] lots) { int m = 0; foreach (ulong l in lots) m = Math.Max(m, v.LotCount(l)); return m; }

    static void Main()
    {
        int capped;

        // per-lot cap: 20 on lot 1, 5 on lot 2 -> 4 + 4
        FarSimVisitCore v = new FarSimVisitCore();
        List<FarSimVisitCore.Cand> got = v.Pick(Join(Many(20, 1), Many(5, 2, 1000)), 100, Hour, out capped);
        Check(got.Count == 8 && v.LotCount(1) == 4 && v.LotCount(2) == 4 && capped == 17, "lot cap: got " + got.Count + ", lot1 " + v.LotCount(1) + ", lot2 " + v.LotCount(2) + ", capped " + capped);

        // town cap: 4 lots x 5 -> 10 a sim hour
        v = new FarSimVisitCore();
        got = v.Pick(Many(5, 1, 2, 3, 4), 100, Hour, out capped);
        Check(got.Count == 10 && v.InHour == 10 && capped == 10 && MaxPerLot(v, 1, 2, 3, 4) <= 4, "hour cap: got " + got.Count + ", capped " + capped);

        // inside the hour nothing more; after it the window is empty again
        got = v.Pick(Many(5, 5), 100 + Hour - 1, Hour, out capped);
        Check(got.Count == 0 && capped == 5, "inside the hour: got " + got.Count);
        got = v.Pick(Many(5, 5), 100 + Hour, Hour, out capped);
        Check(got.Count == 4 && v.InHour == 4, "after the hour: got " + got.Count + ", in hour " + v.InHour);

        // draw order, independent of the input order
        List<FarSimVisitCore.Cand> c = Many(12, 9);
        List<FarSimVisitCore.Cand> rev = new List<FarSimVisitCore.Cand>(c); rev.Reverse();
        FarSimVisitCore a = new FarSimVisitCore(), b = new FarSimVisitCore();
        List<FarSimVisitCore.Cand> ga = a.Pick(c, 0, Hour, out capped), gb = b.Pick(rev, 0, Hour, out capped);
        bool same = ga.Count == gb.Count;
        for (int i = 0; same && i < ga.Count; i++) same = ga[i].Id == gb[i].Id;
        Check(same && ga.Count == 4, "order independent of the input order");
        List<FarSimVisitCore.Cand> byKey = new List<FarSimVisitCore.Cand>(c);
        byKey.Sort(delegate(FarSimVisitCore.Cand x, FarSimVisitCore.Cand y) { int t = x.Key.CompareTo(y.Key); return t != 0 ? t : x.Id.CompareTo(y.Id); });
        bool keyOrder = true;
        for (int i = 0; i < ga.Count; i++) keyOrder &= ga[i].Id == byKey[i].Id;
        Check(keyOrder, "draw order (slot 8)");
        // mutation: id order instead of draw order must differ on this set (else the order check proves nothing)
        List<FarSimVisitCore.Cand> byId = new List<FarSimVisitCore.Cand>(c);
        byId.Sort(delegate(FarSimVisitCore.Cand x, FarSimVisitCore.Cand y) { return x.Id.CompareTo(y.Id); });
        bool idSame = true;
        for (int i = 0; i < ga.Count; i++) idSame &= ga[i].Id == byId[i].Id;
        Check(!idSame, "mutation: id order not detected (draw order equals id order on the test set)");

        // mutations: a cap removed must break the cap check
        FarSimVisitCore m = new FarSimVisitCore(); m.VisitLotMax = int.MaxValue;
        m.Pick(Many(20, 1), 0, Hour, out capped);
        Check(m.LotCount(1) > new FarSimVisitCore().VisitLotMax, "mutation: lot cap removed not detected");
        m = new FarSimVisitCore(); m.VisitsPerHour = int.MaxValue;
        m.Pick(Many(5, 1, 2, 3, 4), 0, Hour, out capped);
        Check(m.InHour > new FarSimVisitCore().VisitsPerHour, "mutation: hour cap removed not detected");

        // prebuilt set: once per Sim, taken at the restore, pruned to the parked set; churn leaves nothing
        v = new FarSimVisitCore();
        v.Mark(1); v.Mark(1); v.Mark(2);
        Check(v.Built == 2 && v.IsBuilt(1) && v.Take(1) && !v.Take(1) && v.Built == 1, "prebuilt set mark / take");
        for (ulong i = 10; i < 10010; i++) v.Mark(i);
        v.Keep(delegate(ulong id) { return id % 2 == 0; });
        Check(v.Built == 5001, "keep parked only: " + v.Built);
        v.Keep(delegate(ulong id) { return false; });
        Check(v.Built == 0, "prebuilt set churn leaks " + v.Built);

        // due table: taken once, id order, not before the tick
        v.Due(30, 500); v.Due(20, 400); v.Due(10, 900);
        List<ulong> d = v.TakeDue(399);
        Check(d == null, "nothing due before 400");
        d = v.TakeDue(500);
        Check(d != null && d.Count == 2 && d[0] == 20 && d[1] == 30 && v.DueCount == 1, "due at 500");
        v.Clear();
        Check(v.DueCount == 0 && v.Built == 0 && v.InHour == 0, "clear");

        Console.WriteLine(fails == 0 ? "farsimvisit selftest: PASS" : "farsimvisit selftest: " + fails + " FAIL");
        Environment.Exit(fails == 0 ? 0 : 1);
    }

    static List<FarSimVisitCore.Cand> Join(List<FarSimVisitCore.Cand> a, List<FarSimVisitCore.Cand> b) { List<FarSimVisitCore.Cand> l = new List<FarSimVisitCore.Cand>(a); l.AddRange(b); return l; }

    static List<FarSimVisitCore.Cand> Many(int perLot, ulong lot, ulong idBase)
    {
        List<FarSimVisitCore.Cand> l = new List<FarSimVisitCore.Cand>();
        for (int i = 0; i < perLot; i++) l.Add(C(idBase + (ulong)i, lot));
        return l;
    }
}

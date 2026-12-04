using System;
using System.Collections.Generic;
using Ts3Fixes;

// Self-check of LazyProbeCore (LZ-1 of docs/340, docs/920). BCL types stand in for game classes:
// ArgumentNullException : ArgumentException : SystemException : Exception, all ISerializable.
static class LazyProbeTest
{
    static int sFail;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) sFail++; }

    static LazyProbeCore.LotRec Lot(bool far, params object[] byClass)
    {
        LazyProbeCore.LotRec r = new LazyProbeCore.LotRec();
        r.Far = far; r.Dist = far ? 350f : 40f;
        if (!far) return r;
        r.ByClass = new Dictionary<Type, int>();
        for (int i = 0; i < byClass.Length; i += 2) { r.ByClass[(Type)byClass[i]] = (int)byClass[i + 1]; r.Objects += (int)byClass[i + 1]; }
        return r;
    }

    static int Main()
    {
        // budget: 10 lots, 4 per pass -> 0-3, 4-7, 8-9, then 0 again; a shorter list restarts at 0
        LazyProbeCore.Reset();
        int[] a = LazyProbeCore.Batch(10, 4), b = LazyProbeCore.Batch(10, 4), c = LazyProbeCore.Batch(10, 4);
        Check(a.Length == 4 && a[0] == 0 && a[3] == 3 && b[0] == 4 && b[3] == 7, "batch: two full passes in order");
        Check(c.Length == 2 && c[0] == 8 && c[1] == 9 && LazyProbeCore.Cursor == 0, "batch: last pass short, cursor back to 0 (caller refreshes its list)");
        LazyProbeCore.Batch(10, 4); LazyProbeCore.Batch(10, 4);  // cursor 8
        int[] d = LazyProbeCore.Batch(5, 4);
        Check(d.Length == 4 && d[0] == 0, "batch: list shrank under the cursor, restart at 0");
        Check(LazyProbeCore.Batch(0, 4).Length == 0 && LazyProbeCore.Passes == 7, "batch: empty town, passes counted");

        // far table: lot 1 far (3 ArgumentNullException, 2 ArgumentException), lot 2 near (never counted), lot 3 far (5 string)
        LazyProbeCore.Reset();
        Check(LazyProbeCore.Put(1, Lot(true, typeof(ArgumentNullException), 3, typeof(ArgumentException), 2)), "put: first far sample asks for a lot line");
        Check(!LazyProbeCore.Put(1, Lot(true, typeof(ArgumentNullException), 3, typeof(ArgumentException), 2)), "put: still far, no second line");
        Check(!LazyProbeCore.Put(2, Lot(false)), "put: near lot, no line");
        Check(LazyProbeCore.Put(3, Lot(true, typeof(string), 5)), "put: lot 3 far");
        Check(LazyProbeCore.IsFar(1) && !LazyProbeCore.IsFar(2) && !LazyProbeCore.IsFar(99), "isfar: far / near / unknown");

        // sites: objects-all Exception (base of 5 far objects), objects-count string (5), objects-all int (0 far),
        // lot-scoped object on lot 1 (far) twice and lot 2 (near) once
        for (int i = 0; i < 6; i++) LazyProbeCore.Count(LazyProbeCore.kAll, typeof(Exception), false);
        LazyProbeCore.Count(LazyProbeCore.kCount, typeof(string), false);
        LazyProbeCore.Count(LazyProbeCore.kAll, typeof(int), false);
        LazyProbeCore.Count(LazyProbeCore.kAll, typeof(System.Runtime.Serialization.ISerializable), false);
        LazyProbeCore.Count(LazyProbeCore.kLot, typeof(object), LazyProbeCore.IsFar(1));
        LazyProbeCore.Count(LazyProbeCore.kLot, typeof(object), LazyProbeCore.IsFar(1));
        LazyProbeCore.Count(LazyProbeCore.kLot, typeof(object), LazyProbeCore.IsFar(2));

        LazyProbeCore.Totals t = LazyProbeCore.Sum();
        Check(t.Lots == 3 && t.FarLots == 2 && t.FarObjects == 10 && t.FarClasses == 3, "sum: 2 far lots, 10 far objects, 3 classes; the near lot holds none");
        Check(Math.Abs(t.MbLo - 10 * 2.0 / 1024) < 1e-9 && Math.Abs(t.MbHi - 10 * 4.5 / 1024) < 1e-9, "sum: MB at stake = objects x 2.0-4.5 KB [estimated]");
        Check(LazyProbeCore.FarInstances(t, typeof(Exception)) == 5 && LazyProbeCore.FarInstances(t, typeof(ArgumentException)) == 5
            && LazyProbeCore.FarInstances(t, typeof(ArgumentNullException)) == 3 && LazyProbeCore.FarInstances(t, typeof(int)) == 0,
            "far instances: base classes count their subclasses, unrelated type 0");
        Check(LazyProbeCore.FarInstances(t, typeof(System.Runtime.Serialization.ISerializable)) == 5 && LazyProbeCore.FarInstances(t, typeof(object)) == 10,
            "far instances: an interface counts its implementers (String is not ISerializable), object sees every far object");
        // world hits: Exception 6 + string 1 + ISerializable 1 (int has none on far lots); lot hits: the 2 calls on lot 1
        Check(t.WorldCalls == 9 && t.WorldHits == 8 && t.LotCalls == 3 && t.LotHits == 2 && t.Sites == 5, "sum: world 9 calls 8 hits, lot 3 calls 2 on far lots, 5 sites");

        string s = LazyProbeCore.Summary(60.0, "SunsetValley", 12);
        Console.WriteLine("     " + s);
        Check(s.StartsWith("lazyprobe: summary world SunsetValley, sim-min 60.0, lots 12 sampled 3 far 2, far objects 10 (3 classes), at stake 0.02-0.04 MB [est]"), "summary: totals head");
        Check(s.Contains("world queries 9 (0.15/sim-min) far hits 8 (0.13/sim-min), lot queries 3 (0.05/sim-min) far 2 (0.03/sim-min)"), "summary: rates per sim-minute");
        Check(s.Contains("top classes String 5, ArgumentNullException 3, ArgumentException 2") && s.Contains("top sites objects-all Exception 0.10"), "summary: top classes and sites, most hits first");
        Check(s.Length <= 470, "summary: one DiagLine (<= 470 characters), was " + s.Length);

        List<string> tab = LazyProbeCore.Table(60.0, "SunsetValley", 12);
        foreach (string x in tab) Console.WriteLine("     " + x);
        Check(tab[0].StartsWith("lazyprobe: table world SunsetValley"), "table: head line");
        Check(tab.Exists(delegate(string x) { return x == "lazyprobe: class String far objects 5 on 1 far lots, 0.01-0.02 MB [estimated]"; }), "table: class row");
        Check(tab.Exists(delegate(string x) { return x == "lazyprobe: site lot-scoped Object calls 3 (0.05/sim-min), far hits 2 (0.03/sim-min)"; }), "table: lot-scoped site row");
        Check(tab.Exists(delegate(string x) { return x == "lazyprobe: site objects-all Int32 calls 1 (0.02/sim-min), far hits 0 (0.00/sim-min), far instances 0"; }), "table: site with no far objects");
        Check(tab.Exists(delegate(string x) { return x == "lazyprobe: top lot=0x0000000000000001 objects 5 classes 2, 10-23 KB [estimated], edge 350 m"; }), "table: lot row joins cloudedcensus by lot=0x<16 hex>");
        Check(!tab.Exists(delegate(string x) { return x.Contains("lot=0x0000000000000002"); }), "table: near lot not listed");
        foreach (string x in tab) if (x.Length > 470) Check(false, "table: line over 470 characters: " + x.Substring(0, 60));

        // a lot that goes near drops out of the far sums; going far again asks for a new line
        LazyProbeCore.Put(3, Lot(false));
        Check(LazyProbeCore.Sum().FarObjects == 5 && LazyProbeCore.Put(3, Lot(true, typeof(string), 5)), "put: near then far again: out of the sums, new line");
        LazyProbeCore.Drop(1);
        Check(!LazyProbeCore.IsFar(1) && LazyProbeCore.Sum().FarLots == 1, "drop: gone lot leaves the table");
        LazyProbeCore.Reset();
        Check(LazyProbeCore.Sum().Sites == 0 && LazyProbeCore.Sum().Lots == 0 && LazyProbeCore.Passes == 0, "reset: empty");
        Check(LazyProbeCore.Summary(0, "x", 0).Contains("(0.00/sim-min)"), "summary: zero minutes gives rate 0, no division by zero");

        Console.WriteLine(sFail == 0 ? "lazyprobe selftest: PASS" : "lazyprobe selftest: " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}

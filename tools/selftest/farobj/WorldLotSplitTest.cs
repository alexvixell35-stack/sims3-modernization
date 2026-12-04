// worldlotsplit self-check (mods/ts3fixes/src/WorldLotSplitCore.cs; docs/358 §16): the bucket table, the CsSplit rule
// (the buckets sum to the row, over or not) and one pass sequence with a slept pass and the sleep gap, each with
// mutations it must catch.
using System;
using Ts3Fixes;

static class WorldLotSplitTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    // FarWorldLotCore kinds none, Sim, lot-less, on a lot, other; roaming no / yes
    static string Buckets(Func<int, bool, int> f)
    {
        string s = "";
        for (int k = 0; k < FarWorldLotCore.kKinds; k++) s += "" + f(k, false) + f(k, true);
        return s;
    }

    // every case must come out with sum(us) == row
    static bool SumsToRow(Func<long, long[], bool> split)
    {
        long[][] parts = { new long[] { 5, 0, 7, 0, 1, 0, 40, 999 }, new long[] { 0, 0, 0, 0, 0, 0, 0, 0 }, new long[] { 60, 30, 0, 0, 0, 0, 20, 0 } };
        long[] rows = { 100, 0, 90 };  // the last one is over: the parts are 110
        for (int i = 0; i < rows.Length; i++)
        {
            long[] us = (long[])parts[i].Clone();
            split(rows[i], us);
            if (WorldLotSplitCore.Sum(us) != rows[i]) return false;
        }
        return true;
    }

    public static int Run()
    {
        const string want = "1100453522";  // none, Sim, lot-less (roaming), on a lot (roaming), other
        Check(Buckets(WorldLotSplitCore.Bucket) == want, "bucket table " + Buckets(WorldLotSplitCore.Bucket));
        Func<int, bool, int>[] bm = {
            (k, r) => k == FarWorldLotCore.OnLot ? WorldLotSplitCore.Obj : WorldLotSplitCore.Bucket(k, r),       // a car on a real lot counted as an object
            (k, r) => k == FarWorldLotCore.Other ? WorldLotSplitCore.Obj : WorldLotSplitCore.Bucket(k, r),       // a non-object owner counted as an object
            (k, r) => k == FarWorldLotCore.Lotless && !r ? WorldLotSplitCore.Obj : WorldLotSplitCore.Bucket(k, r) };  // lot-less counted as on a lot
        for (int i = 0; i < bm.Length; i++) Check(Buckets(bm[i]) != want, "bucket mutation " + i + " is caught");

        Check(SumsToRow(WorldLotSplitCore.Split), "buckets sum to the row");
        long[] o = { 60, 30, 0, 0, 0, 0, 20, 0 };
        Check(!WorldLotSplitCore.Split(90, o) && o[WorldLotSplitCore.Rest] == -20, "over: rest is signed, Split says so");
        Func<long, long[], bool>[] sm = {
            (row, us) => { long s = 0; for (int b = 0; b < WorldLotSplitCore.Rest; b++) s += us[b]; us[WorldLotSplitCore.Rest] = Math.Max(0, row - s); return true; },  // rest clamped at 0
            (row, us) => { long s = 0; for (int b = 0; b < WorldLotSplitCore.Pulses; b++) s += us[b]; us[WorldLotSplitCore.Rest] = row - s; return true; },        // pulses left out of the parts
            (row, us) => true };                                                                                                                                     // rest not written
        for (int i = 0; i < sm.Length; i++) Check(!SumsToRow(sm[i]), "split mutation " + i + " is caught");

        // pass 1 (tick 10): Sim timer 1012-1030, no-owner timer 1031-1050, pulses 1060-1100, zombies end 1105: row 105.
        // pass 2 (tick 11) sleeps in an object timer: dropped, 10 us seen before. pass 3 (tick 12): alarms only, row 20.
        WorldLotPass p = new WorldLotPass();
        p.Fire(WorldLotSplitCore.Sim, 1, 2, 9);  // before any pass: ignored
        p.Begin(1000, 10);
        p.Fire(WorldLotSplitCore.Sim, 1010, 1012, 10); p.Fire(WorldLotSplitCore.None, 1030, 1031, 10); p.AlarmsEnd(1050, 10);
        p.PulseBegin(1060, 10); p.PulseEnd(1100, 10); p.Mark(1105, 10);
        p.Begin(5000, 11);  // the gap 1105-5000 is the sleep, not the row
        p.Fire(WorldLotSplitCore.Obj, 5010, 5011, 11); p.AlarmsEnd(9000, 12);
        p.Begin(9100, 12); p.AlarmsEnd(9120, 12);
        p.Commit();
        string got = p.Passes + " " + p.Yielded + " " + p.YieldUs + " " + p.Row + " " + string.Join(",", Array.ConvertAll(p.Sum, x => x.ToString())) + " " + p.Fires[WorldLotSplitCore.Sim] + p.Fires[WorldLotSplitCore.None] + p.Fires[WorldLotSplitCore.Obj];
        Check(got == "2 1 10 125 18,19,0,0,0,0,40,48 110", "pass sequence " + got);
        string line = WorldLotSplitCore.Line(60000000, p);
        // the whole line, also a regexCases match line of tools/harness/queues/worldlot-split-1204.json (keeps the queue regex on the real format)
        Check(line == "60.0 s, passes 2, row 0.1 ms (0.00 ms/s) = sim 0.0 none 0.0 nonobj 0.0 object 0.0 lotless 0.0 roaming 0.0 pulses 0.0 rest 0.0; fires sim 1 none 1 nonobj 0 object 0 lotless 0 roaming 0; over 0, yielded 1 (>= 0.0 ms run), sum ok", "line " + line);
        p.Sum[WorldLotSplitCore.Rest]++;  // mutation: one us lost from the row
        Check(WorldLotSplitCore.Line(60000000, p).EndsWith("SUMFAIL"), "line mutation is caught");
        p.Take();
        Check(p.Passes == 0 && p.Row == 0 && WorldLotSplitCore.Sum(p.Sum) == 0, "take clears the minute");

        // keyed split (the "none top" line). Pass 1 (tick 1): none key 0 11000-20000, Sim 21000-30000, none key 1
        // 31000-40000, none key 0 41000-50000. Pass 2 (tick 2) sleeps in a none key 1 timer: its key time is dropped too.
        WorldLotPass q = new WorldLotPass();
        string[] names = { "Alpha.Tick", "Beta.Run" };
        q.Begin(0, 1);
        q.Fire(WorldLotSplitCore.None, 0, 10000, 11000, 1); q.Fire(WorldLotSplitCore.Sim, 20000, 21000, 1);
        q.Fire(WorldLotSplitCore.None, 1, 30000, 31000, 1); q.Fire(WorldLotSplitCore.None, 0, 40000, 41000, 1); q.AlarmsEnd(50000, 1);
        q.Begin(60000, 2); q.Fire(WorldLotSplitCore.None, 1, 61000, 62000, 2); q.AlarmsEnd(70000, 3);
        q.Commit();
        string top = WorldLotSplitCore.Top(q, WorldLotSplitCore.None, names, 10);
        Check(q.Yielded == 1 && top == "2 keys, 27.0 ms = none ok; Alpha.Tick 18.0 ms 2x; Beta.Run 9.0 ms 1x", "keyed top " + top);
        Check(WorldLotSplitCore.Top(q, WorldLotSplitCore.None, names, 1) == "2 keys, 27.0 ms = none ok; Alpha.Tick 18.0 ms 2x", "keyed top n");
        Check(WorldLotSplitCore.Top(q, WorldLotSplitCore.None, new string[0], 1).EndsWith("; #0 18.0 ms 2x"), "a key without a name prints #key");
        // mutation: an unkeyed none fire must show as KEYFAIL
        q.Begin(80000, 4); q.Fire(WorldLotSplitCore.None, -1, 81000, 82000, 4); q.AlarmsEnd(90000, 4); q.Commit();
        Check(WorldLotSplitCore.Top(q, WorldLotSplitCore.None, names, 10).Contains("KEYFAIL"), "unkeyed none fire is caught");
        q.Take();
        Check(q.KeyUs.Count == 0 && q.KeyFires.Count == 0 && WorldLotSplitCore.Top(q, WorldLotSplitCore.None, names, 10) == "0 keys, 0.0 ms = none ok", "take clears the keys");

        Console.WriteLine(fails == 0 ? "farobj worldlotsplit (world-lot pass split): all passed" : "farobj worldlotsplit: " + fails + " failed");
        return fails;
    }
}

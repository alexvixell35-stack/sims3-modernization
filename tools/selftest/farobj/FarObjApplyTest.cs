// FO-7 self-check (mods/ts3fixes/src/FarObjApply.cs, docs/350 §9.2-§9.3 and D12, docs/358 §12): skipped rows do not end
// a park, promote applies the model's fires through the callbacks in (tick, object, handle) order and re-arms each chain at
// the model's next due, equal to a stepped run of the same manager; fallback, no host, save flush.
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class FarObjApplyTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }
    // Owner types by EA's class names (RowClass reads the type chain's names only), and a hook class
    class PreparedFood { } class Cake : PreparedFood { } class ServingContainer { } class ServingContainerSingle : ServingContainer { } class TrashPile { } class Chair { } class SpbSpoilHook { }
    const ulong kLot = 77;
    static readonly long T = FarObjClasses.Min(60);

    static FarObjClasses.FoodRow Food(ulong obj, long due) { FarObjClasses.FoodRow f = new FarObjClasses.FoodRow(); f.Obj = obj; f.Due = due; return f; }
    static List<ulong> Mine(FarObjApply.FakeHost h, ulong o) { List<ulong> l = new List<ulong>(); h.Owned(o, l); return l; }
    static List<ulong> Fires(FarObjApply.FakeHost h) { List<ulong> l = new List<ulong>(); foreach (ulong o in h.Log) if (o != 0) l.Add(o); return l; }

    // Two food chains (objects 11, 12, interleaved) and one row with no model (object 0) on one lot, parked at 1000; the
    // row without a model ends the park at end. Returns the trace hash.
    static ulong Scenario(FarObjApply.FakeHost live, int throwAt, bool flush, out long end)
    {
        FarObjModel.Reset(); FarHoldCore.Reset();
        FarObjApply.Host = delegate(ulong l) { return l == kLot ? live : null; };
        live.Period = T; live.Max = 4; live.ThrowAt = throwAt;
        const long now = 1000;
        ulong[] obj = { 0, 11, 12 };
        long[] due = { now + 2 * T + 300, now + 100, now + 100 + T / 2 };
        ulong[] h = new ulong[3];
        for (int i = 0; i < 3; i++) h[i] = live.Add(obj[i], due[i]);
        FarObjModel.Judge(kLot, 1, 0, 0, 300f, 0, false, true, 0f, 0f, 0f, 10f);
        Check(FarObjModel.Park(kLot, now, FarObjClasses.Min(30), due, new long[3], 3, true, true, false,
            new int[] { 0, FarObjClasses.CFood, FarObjClasses.CFood }, obj, h, new object[] { null, Food(11, due[1]), Food(12, due[2]) }, new int[] { 0, 60, 60 }),
            "a lot whose near timers all have a model and an apply step parks");
        Check(FarObjModel.Get(kLot).NextDue == due[0] && FarObjApply.Rows == 2, "skipped rows do not bound NextDue");
        Check(!FarObjModel.Due(kLot, now + T, 3), "a skipped row past its due does not end the park");
        end = due[0] + 1;
        live.Now = end;
        if (flush) Check(FarObjModel.FlushParked(end, end + 100) == 1, "flush");
        else Check(FarObjModel.Due(kLot, end, 3) && FarObjModel.State(kLot) == FarObjModel.FarLight, "the row without a model ends the park on its tick");
        return FarObjModel.TraceHash;
    }

    public static int Run()
    {
        int diff0 = FarObjApply.Diff, rep0 = FarObjApply.Replayed, rem0 = FarObjApply.Removed, rearm0 = FarObjApply.Rearmed;
        ulong trace0 = FarObjModel.TraceHash;
        string d12 = FarObjApply.D12();
        Check(d12 == "", "D12: " + d12);
        Check(FarObjApply.Diff == diff0 && FarObjApply.Replayed == rep0 && FarObjApply.Removed == rem0 && FarObjApply.Rearmed == rearm0 && FarObjModel.TraceHash == trace0,
            "D12 leaves the live counters and the trace as they were (the harness gates farobjApplyDiff on them): diff " + diff0 + " -> " + FarObjApply.Diff
            + ", replayed " + rep0 + " -> " + FarObjApply.Replayed + ", removed " + rem0 + " -> " + FarObjApply.Removed + ", rearmed " + rearm0 + " -> " + FarObjApply.Rearmed + ", trace " + trace0 + " -> " + FarObjModel.TraceHash);

        long end;
        FarObjApply.FakeHost live = new FarObjApply.FakeHost();
        ulong hash = Scenario(live, -1, false, out end);
        FarObjApply.FakeHost step = new FarObjApply.FakeHost(); step.Period = T; step.Max = 4;
        step.Add(0, 1000 + 2 * T + 300); step.Add(11, 1100); step.Add(12, 1100 + T / 2);
        step.Step(end);
        Check(string.Join(",", Fires(live).ConvertAll(x => x.ToString()).ToArray()) == string.Join(",", Fires(step).ConvertAll(x => x.ToString()).ToArray())
            && Fires(live).Count == 5, "promote order: the fires of both chains in (tick, object) order, as the stepped run");
        foreach (ulong o in new ulong[] { 11, 12 })
        {
            List<ulong> a = Mine(live, o), b = Mine(step, o);
            Check(a.Count == 1 && b.Count == 1 && live.DueOf(a[0]) == step.DueOf(b[0]) && live.Fired[o] == step.Fired[o], "object " + o + ": one timer at the stepped run's due, same calls");
        }
        Check(Mine(live, 0).Count == 1 && FarObjApply.Replayed == 5 && FarObjApply.Rearmed == 2 && FarObjApply.Diff == 0 && FarObjApply.Fallback == 0 && FarObjApply.Lots == 1,
            "row without a model left to EA; counters (replayed " + FarObjApply.Replayed + ", rearmed " + FarObjApply.Rearmed + ", diff " + FarObjApply.Diff + ")");
        Check(Scenario(new FarObjApply.FakeHost(), -1, false, out end) == hash && hash != 0, "D2: the same park and promote twice give the same trace hash");

        // fallback (§9.3): the second call throws; the chain not yet started keeps its own timer, the first keeps its re-arm
        FarObjApply.FakeHost fb = new FarObjApply.FakeHost();
        Scenario(fb, 2, false, out end);
        Check(FarObjApply.Fallback == 1 && Mine(fb, 11).Count == 1 && Mine(fb, 12).Count == 0 && fb.Fired[11] == 1, "fallback: stops, the started chain stays armed");
        FarObjApply.FakeHost fb2 = new FarObjApply.FakeHost();
        Scenario(fb2, 1, false, out end);
        Check(FarObjApply.Fallback == 1 && Mine(fb2, 12).Count == 1 && fb2.DueOf(Mine(fb2, 12)[0]) == 1100 + T / 2, "fallback on the first call: the other row keeps its timer for EA");

        // save flush: applied before EA writes, nothing parked after
        FarObjApply.FakeHost sv = new FarObjApply.FakeHost();
        Scenario(sv, -1, true, out end);
        Check(FarObjApply.AtFlush == 1 && FarObjApply.Rearmed == 2 && FarObjModel.ParkedLots == 0 && Mine(sv, 11).Count == 1, "save flush applies, then nothing is parked");

        // no host (no live world): the rows are left to EA untouched
        FarObjApply.FakeHost nh = new FarObjApply.FakeHost();
        Scenario(nh, -1, false, out end);
        FarObjApply.Host = null;
        FarObjModel.Reset(); FarHoldCore.Reset();
        nh = new FarObjApply.FakeHost();
        FarObjModel.Judge(kLot, 1, 0, 0, 300f, 0, false, true, 0f, 0f, 0f, 10f);
        long[] due = { 1000 + 2 * T, 1100 };
        ulong[] hs = { nh.Add(0, due[0]), nh.Add(11, due[1]) };
        FarObjModel.Park(kLot, 1000, FarObjClasses.Min(30), due, new long[2], 2, true, true, false, new int[] { 0, FarObjClasses.CFood }, new ulong[] { 0, 11 }, hs, new object[] { null, Food(11, 1100) }, new int[] { 0, 60 });
        FarObjModel.Due(kLot, due[0] + 1, 2);
        Check(FarObjApply.Left == 1 && FarObjApply.Replayed == 0 && nh.Calls == 0 && nh.H.Count == 2, "no host: the overdue row is left to EA");

        // a row a reader did not mark bounds the park as in FO-4; Resnap with apply off promotes
        FarObjModel.Reset(); FarHoldCore.Reset();
        FarObjModel.Judge(kLot, 1, 0, 0, 300f, 0, false, true, 0f, 0f, 0f, 10f);
        Check(!FarObjModel.Park(kLot, 1000, FarObjClasses.Min(30), due, new long[2], 2, true, true), "without cls a near timer refuses the park (FO-4)");
        Check(FarObjApply.Applies(FarObjClasses.CFood) && FarObjApply.Applies(FarObjClasses.CTrash) && FarObjApply.Applies(FarObjClasses.CDish) && !FarObjApply.Applies(FarObjClasses.CPlant) && !FarObjApply.Applies(FarObjClasses.CSpawner), "apply steps: food, dishes, trash only");
        // FO-8: callback whitelist as decompiled; FO-7's food name (never armed by EA) must not match
        Check(FarObjApply.Callback(FarObjClasses.CFood, "ForceSpoil") && !FarObjApply.Callback(FarObjClasses.CFood, "FoodSpoilageAlarmHandler")
            && FarObjApply.Callback(FarObjClasses.CDish, "AddDirtyCallback") && FarObjApply.Callback(FarObjClasses.CTrash, "StartStinkEffect")
            && !FarObjApply.Callback(FarObjClasses.CDish, "ForceSpoil") && !FarObjApply.Callback(FarObjClasses.CPlant, "ForceSpoil"), "callback whitelist (FO-8)");
        // The row class comes from the owner's type chain. A swapped method reports its hook class as DeclaringType
        // (docs/576 §1; spoilbroadcast swaps PreparedFood.ForceSpoil): by that name the food row is not a skip row.
        Check(!FarObjApply.Callback(FarObjClasses.ClassOf(typeof(SpbSpoilHook).Name), "ForceSpoil"), "mutation case: the lookup by the hook class name must miss the swapped ForceSpoil");
        Check(FarObjApply.RowClass(typeof(PreparedFood), "ForceSpoil") == FarObjClasses.CFood && FarObjApply.RowClass(typeof(Cake), "ForceSpoil") == FarObjClasses.CFood, "row class: food and a food subclass by the owner's type");
        Check(FarObjApply.RowClass(typeof(ServingContainerSingle), "AddDirtyCallback") == FarObjClasses.CDish && FarObjApply.RowClass(typeof(TrashPile), "AlarmCallbackFreshToOld") == FarObjClasses.CTrash, "row class: dish, trash");
        Check(FarObjApply.RowClass(typeof(PreparedFood), "FoodSpoilageAlarmHandler") == FarObjClasses.None && FarObjApply.RowClass(typeof(Chair), "ForceSpoil") == FarObjClasses.None
            && FarObjApply.RowClass(typeof(Cake), "AddDirtyCallback") == FarObjClasses.None && FarObjApply.TypeClass(null) == FarObjClasses.None, "row class: another callback or another owner is not skipped");
        // FO-8: per-class replay count, and a world quit (DropAll WhyGone) applies nothing and leaves nothing counted
        FarObjApply.FakeHost bc = new FarObjApply.FakeHost();
        Scenario(bc, -1, true, out end);
        Check(FarObjApply.ByClass[FarObjClasses.CFood] == FarObjApply.Replayed && FarObjApply.Replayed > 0 && FarObjApply.ByClass[FarObjClasses.CTrash] == 0, "replays counted by class (FO-8)");
        foreach (int why in new int[] { FarObjModel.WhyGone, FarObjModel.WhyAll })
        {
            FarObjModel.Reset(); FarHoldCore.Reset();
            FarObjApply.FakeHost wq = new FarObjApply.FakeHost();
            FarObjApply.Host = delegate(ulong l) { return why == FarObjModel.WhyGone ? null : wq; };
            FarObjModel.Judge(kLot, 1, 0, 0, 300f, 0, false, true, 0f, 0f, 0f, 10f);
            ulong[] hq = { wq.Add(0, due[0]), wq.Add(11, due[1]) };
            FarObjModel.Park(kLot, 1000, FarObjClasses.Min(30), due, new long[2], 2, true, true, false, new int[] { 0, FarObjClasses.CFood }, new ulong[] { 0, 11 }, hq, new object[] { null, Food(11, 1100) }, new int[] { 0, 60 });
            wq.Now = 1100 + T;
            FarObjModel.Due(kLot, 1100 + T, 2);  // the food row is overdue, the lot stays parked
            FarObjModel.DropAll(why);
            if (why == FarObjModel.WhyGone) Check(FarObjApply.Left == 0 && FarObjApply.Replayed == 0 && FarObjModel.Records == 0, "world quit: nothing applied, nothing left (FO-8)");
            else Check(FarObjApply.Replayed == 1 && FarObjApply.Left == 0 && wq.Fired[11] == 1, "switch off / Edit Town: DropAll applies (FO-8)");
        }
        // RX-5 (1): DropAll applies lots in lot id order, whatever order their records were made in
        List<ulong> calls = new List<ulong>();
        foreach (bool rev in new bool[] { false, true })
        {
            FarObjModel.Reset(); FarHoldCore.Reset();
            calls.Clear();
            ulong[] lots = rev ? new ulong[] { 90, 80 } : new ulong[] { 80, 90 };
            Dictionary<ulong, FarObjApply.FakeHost> hosts = new Dictionary<ulong, FarObjApply.FakeHost>();
            FarObjApply.Host = delegate(ulong l) { calls.Add(l); return hosts[l]; };
            foreach (ulong l in lots)
            {
                FarObjApply.FakeHost fh = new FarObjApply.FakeHost(); hosts[l] = fh; fh.Now = 1100 + T;
                FarObjModel.Judge(l, 1, 0, 0, 300f, 0, false, true, 0f, 0f, 0f, 10f);
                ulong[] hl = { fh.Add(0, due[0]), fh.Add(11, due[1]) };
                FarObjModel.Park(l, 1000, FarObjClasses.Min(30), due, new long[2], 2, true, true, false, new int[] { 0, FarObjClasses.CFood }, new ulong[] { 0, 11 }, hl, new object[] { null, Food(11, 1100) }, new int[] { 0, 60 });
            }
            FarObjModel.Due(80, 1100 + T, 2); FarObjModel.Due(90, 1100 + T, 2);
            FarObjModel.DropAll();
            Check(calls.Count == 2 && calls[0] == 80 && calls[1] == 90, "RX-5: DropAll applies in lot id order (" + (rev ? "reverse" : "forward") + " insert)");
        }
        // RX-5 (2): the trace hash does not depend on the order lines of one call tick arrive in
        ulong[] th = new ulong[2];
        for (int k = 0; k < 2; k++)
        {
            FarObjModel.Reset(); FarHoldCore.Reset();
            FarObjModel.Evict(1, 500);  // sets the call tick
            if (k == 0) { FarObjModel.TraceAdd(500, 3, 7, 1); FarObjModel.TraceAdd(499, 4, 0, 2); }
            else { FarObjModel.TraceAdd(499, 4, 0, 2); FarObjModel.TraceAdd(500, 3, 7, 1); }
            th[k] = FarObjModel.TraceHash;
        }
        Check(th[0] == th[1] && th[0] != 0, "RX-5: trace hash sorted per call tick");
        FarObjModel.Reset();
        FarObjModel.Evict(1, 500); FarObjModel.TraceAdd(500, 3, 7, 1); FarObjModel.TraceAdd(499, 4, 0, 3);
        Check(FarObjModel.TraceHash != th[0], "RX-5: a different line changes the hash");
        // RX-5 (3): slices are a count; (4): the world seed is a pure function of its three inputs
        FarObjModel.LotsPerSlice = 32;
        Check(FarObjModel.SliceEnd(0, 100) == 32 && FarObjModel.SliceEnd(96, 100) == 100 && FarObjModel.SliceEnd(5, 5) == 5, "RX-5: slice end by count");
        ulong ws = FarSeedCore.WorldSeed("Bridgeport", 54000, 120);
        Check(ws == FarSeedCore.WorldSeed("Bridgeport", 54000, 120) && ws != FarSeedCore.WorldSeed("Bridgeport", 54001, 120) && ws != FarSeedCore.WorldSeed("Bridgeport", 54000, 121)
            && ws != FarSeedCore.WorldSeed("Sunset Valley", 54000, 120) && (ws & 1) == 1, "RX-5: world seed");
        FarObjApply.Host = null;
        FarObjModel.Reset(); FarHoldCore.Reset();
        Console.WriteLine("farobj apply (FO-7): " + (fails == 0 ? "ok" : fails + " failed"));
        return fails;
    }
}

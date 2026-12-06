using System;
using Ts3Fixes;

// Self-check of the clouded lever 3 world-type rules (mods/ts3fixes/src/CloudedWorldTypesCore.cs, docs/370 §45).
static class CloudedWorldTypesTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // rule 12: off (or no hook) = every future-world lot; on = residential only; other worlds never
        Check(CloudedWorldTypes.FutureRefuses(true, false, true, false, false), "off refuses a future commercial lot");
        Check(CloudedWorldTypes.FutureRefuses(true, true, false, false, false), "no hook refuses a future commercial lot");
        Check(!CloudedWorldTypes.FutureRefuses(true, true, true, false, false), "on lets a future commercial lot be born");
        Check(CloudedWorldTypes.FutureRefuses(true, true, true, true, false), "on keeps a future residential lot (descendant pick)");
        Check(!CloudedWorldTypes.FutureRefuses(false, true, true, true, false) && !CloudedWorldTypes.FutureRefuses(false, false, false, true, false), "no rule 12 off future worlds");

        // lever 3b: residential lots cloudable once the pick is served; served only while born with a record
        Check(!CloudedWorldTypes.FutureRefuses(true, true, true, true, true), "pick served lifts a future residential lot");
        Check(CloudedWorldTypes.FutureRefuses(true, false, true, true, true), "pick served but lever off still refuses");
        Check(CloudedWorldTypes.PickServed(true, true) && !CloudedWorldTypes.PickServed(false, true) && !CloudedWorldTypes.PickServed(true, false), "served only born + recorded");
        int[] thr = { 5000, 10000, 20000, 40000, 80000, 120000, 160000, 200000, 300000, 400000 }, idx = { 2, 3, 5, 9 };
        Check(CloudedWorldTypes.Bucket(39999, thr, idx) == 0 && CloudedWorldTypes.Bucket(40000, thr, idx) == 1, "bucket ultra/poor edge");
        Check(CloudedWorldTypes.Bucket(119999, thr, idx) == 1 && CloudedWorldTypes.Bucket(120000, thr, idx) == 2, "bucket poor/middle edge");
        Check(CloudedWorldTypes.Bucket(399999, thr, idx) == 2 && CloudedWorldTypes.Bucket(400000, thr, idx) == 3, "bucket middle/rich edge");
        // lever 3c rows (docs/370 §47): the pick record and the spawner bit survive in the skip-list row
        uint row = CloudedWorldTypes.Row(true, true, 123456, true);
        Check(CloudedWorldTypes.RowPick(row) && CloudedWorldTypes.RowCost(row) == 123456 && CloudedWorldTypes.RowNotEmpty(row), "row keeps cost + not-empty");
        Check(!CloudedWorldTypes.RowNotEmpty(CloudedWorldTypes.Row(false, true, 5, false)) && CloudedWorldTypes.RowPick(CloudedWorldTypes.Row(false, true, 0, false)), "empty lot recorded, cost 0 kept");
        Check(!CloudedWorldTypes.RowPick(CloudedWorldTypes.Row(false, true, CloudedWorldTypes.kRowCostMax + 1, true)) && !CloudedWorldTypes.RowPick(CloudedWorldTypes.Row(false, true, -1, true)), "cost out of range: no record");
        Check(!CloudedWorldTypes.RowPick(CloudedWorldTypes.Row(true, false, 10, true)) && !CloudedWorldTypes.RowPick(~0u) && !CloudedWorldTypes.RowPick(2u), "no record / no row / old row");
        Check(CloudedWorldTypes.RowCost(CloudedWorldTypes.Row(false, true, 1234567, true) | 0x80000000u) == 1234567, "cost read ignores the tomb-keys bit (ext 31, docs/370 §55)");
        Check((CloudedWorldTypes.Row(true, true, CloudedWorldTypes.kRowCostMax, true) & (0xFu | 0x80000000u)) == 0, "row never sets the houseboat unit bits (ext 0-3, docs/370 §55)");
        // dirty pass: spawner lots and rows without the lever's bits page in first; clean pass never
        Check(CloudedWorldTypes.PassPageIn(true, CloudedWorldTypes.Row(true, false, 0, false)), "dirty pages a spawner lot in");
        Check(!CloudedWorldTypes.PassPageIn(true, CloudedWorldTypes.Row(false, true, 10, true)), "dirty leaves a plain lever row born");
        Check(CloudedWorldTypes.PassPageIn(true, 2u) && CloudedWorldTypes.PassPageIn(true, ~0u), "dirty pages an old or missing row in");
        Check(!CloudedWorldTypes.PassPageIn(false, CloudedWorldTypes.Row(true, false, 0, false)) && !CloudedWorldTypes.PassPageIn(false, 2u), "clean pass pages nothing in");

        // spawner quiet: vacation always pinned (first-arrival rolls); future only with the lever; warnings always pinned
        Check(CloudedWorldTypes.SpawnerQuiet(false, false, false, false, false), "home world quiet");
        Check(!CloudedWorldTypes.SpawnerQuiet(false, true, false, true, true), "vacation pinned even with the lever");
        Check(!CloudedWorldTypes.SpawnerQuiet(true, false, false, false, true), "future pinned with the lever off");
        Check(!CloudedWorldTypes.SpawnerQuiet(true, false, false, true, false), "future pinned without the hook");
        Check(CloudedWorldTypes.SpawnerQuiet(true, false, false, true, true), "future quiet with the lever");
        Check(!CloudedWorldTypes.SpawnerQuiet(true, false, true, true, true), "warnings pin");

        // pins on a future world with the lever: the time statue only
        Check(CloudedWorldTypes.Pin(true, true) == CloudedWorldTypes.kPinTimeStatue, "time statue pins");
        Check(CloudedWorldTypes.Pin(true, false) == null, "plain object or spawner no pin");
        Check(CloudedWorldTypes.Pin(false, true) == null, "no lever pin off future / lever off");

        // arrival-pass replay
        Check(CloudedWorldTypes.Replay(-1, true) == 0, "pass not run: no replay");
        Check(CloudedWorldTypes.Replay(0, true) == 0, "clean pass: no replay");
        Check(CloudedWorldTypes.Replay(1, false) == 0 && CloudedWorldTypes.Replay(2, false) == 0, "lot paged in before the pass: EA covered it");
        Check(CloudedWorldTypes.Replay(1, true) == (CloudedWorldTypes.kReplayClean | CloudedWorldTypes.kReplayMeteor), "dirty non-dystopia: meteor + clean");
        Check(CloudedWorldTypes.Replay(2, true) == CloudedWorldTypes.kReplayClean, "dirty dystopia: clean only");

        Console.WriteLine(sFail == 0 ? "cloudedworldtypes ok" : sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}

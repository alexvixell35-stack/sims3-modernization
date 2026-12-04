// Offline self-check of the far-object lot machine, FarLight part (mods/ts3fixes/src/FarObjModel.cs, docs/350 §4-§5,
// docs/358): dwell and hysteresis, never-far rows, the per-pulse household re-check, drops and leak churn.
using System;
using Ts3Fixes;

static class FarObjTest
{
    // ---- FO-4: FarParked, owner flag, fire list, seed (docs/358 §9; docs/350 D1, D8) ----
    const int K = FarObjModel.FarParked;
    const long kMinPark = 30 * kMin;
    static readonly long[] sPer = { 0, 10 * kMin, 0 };
    static void Light(ulong lot) { J(lot, 1, 0, 300f, 0, false, true); J(lot, 2, kDwell, 300f, 0, false, true); }
    static bool Pk(ulong lot, long now, long[] due, int n) { return FarObjModel.Park(lot, now, kMinPark, due, sPer, n, true, true); }
    static ulong Mini()
    {
        FarObjModel.Reset(); FarHoldCore.Reset();
        long[] d = { kDwell + 60 * kMin };
        for (ulong i = 1; i <= 5; i++) { Light(i); Pk(i, kDwell, d, 1); }
        FarObjModel.Due(2, kDwell + 60 * kMin + 1, 1); FarObjModel.Evict(4, kDwell + 3);
        return FarObjModel.TraceHash;
    }
    static void Parked()
    {
        FarObjModel.Reset(); FarHoldCore.Reset();
        Check(FarObjModel.M(0) == 0xe220a8397b1dcdafUL, "M(0)");
        ulong seed = FarObjModel.SeedObj(0x9c41d2e07b53a611UL, 6493412208435789842UL, 1111198233795652UL, 1), draw = FarObjModel.Draw(seed, 0x21, 1834200, 0);
        Check(seed == 0x3fabc6462c6bae00UL && draw == 0x3ca939b5cab4eeb8UL && FarObjModel.Range(draw, 100) == 23, "D1: seed / draw / range vector of docs/350 8.2");
        Check(FarObjModel.SeedObj(0x9c41d2e07b53a611UL, 6493412208435789842UL, 0, 1) == 0x18be7f66530778c6UL, "D1: lot-level seed");
        Check(FarObjModel.SeedObj(0x9c41d2e07b53a611UL, 6493412208435789842UL, 1111198233795652UL, 2) != seed, "D8: a model version bump changes the seed");
        Check(FarObjModel.Fires(100, 0, 100, 101) == 1 && FarObjModel.Fires(100, 0, 101, 500) == 0 && FarObjModel.Fires(100, 0, 0, 100) == 0, "fires: a one-shot fires on the first tick after its due");
        Check(FarObjModel.Fires(100, 10, 95, 131) == 4 && FarObjModel.Fires(100, 10, 105, 121) == 2 && FarObjModel.Fires(100, 10, 100, 100) == 0 && FarObjModel.Fires(100, 10, 0, 100) == 0 && FarObjModel.Fires(0, 6, 0, 14401) == 2401, "fires: repeating (golden)");

        long[] due = { kDwell + 50 * kMin, kDwell + 40 * kMin, kDwell + 90 * kMin }, soon = { kDwell + 10 * kMin }, far = { kDwell + 200 * kMin };
        Light(1);
        Check(FarObjModel.WantsPark(1, kDwell, kDwell) && !FarObjModel.WantsPark(2, kDwell, kDwell), "a FarLight lot asks to park");
        Check(!FarObjModel.Park(1, kDwell, kMinPark, due, sPer, 3, false, true) && FarObjModel.BlockRead == 1, "manager not readable: no park");
        Check(!FarObjModel.Park(1, kDwell, kMinPark, due, sPer, 3, true, false) && FarObjModel.BlockHold == 1 && FarHoldCore.Lots == 0, "FarHold refuses: no park, no row");
        FarObjModel.TimerRowsMax = 2;
        Check(!Pk(1, kDwell, due, 3) && FarObjModel.BlockRows == 1, "rows above the cap: no park");
        FarObjModel.TimerRowsMax = 512;
        Check(!Pk(1, kDwell, soon, 1) && FarObjModel.BlockSoon == 1 && !FarObjModel.WantsPark(1, soon[0], kDwell) && FarObjModel.WantsPark(1, soon[0] + 1, kDwell) && FarObjModel.State(1) == F, "a timer due inside MinParkMin: no park until it has fired");
        Check(Pk(1, kDwell, due, 3) && FarObjModel.State(1) == K && FarHoldCore.IsModel(1) && FarHoldCore.IsLotParked(1) && FarObjModel.ParkedLots == 1 && FarObjModel.TimerRows == 3 && FarObjModel.LightLots == 1, "L5: parked with a snapshot and the state flag");
        Check(FarObjModel.Get(1).NextDue == due[1] && FarObjModel.Get(1).ParkStart == kDwell && !Pk(1, kDwell, due, 3), "snapshot: next due is the earliest row; no second park");
        Check(!FarHoldCore.ReleaseLot(1) && FarHoldCore.ForeignRelease == 1 && FarHoldCore.IsLotParked(1) && FarHoldCore.ParkLot(1, FarHoldCore.OwnerFO) && FarHoldCore.IsModel(1) && FarHoldCore.OwnerConflict == 0, "owner flag: a release by another caller is refused");
        Check(Pu(1, kDwell + 1, false, true, false, 0, 300f, true) == FarObjModel.Skip, "a parked lot's pulses are skipped as in FarLight");
        Check(!FarObjModel.Due(1, due[1], 3) && FarObjModel.Fires(due[1], sPer[1], kDwell, due[1]) == 0, "Hook A: nothing due up to the due tick, fire list empty");
        Check(FarObjModel.Due(1, due[1] + 1, 3) && FarObjModel.State(1) == F && !FarHoldCore.IsLotParked(1) && FarObjModel.PromoteDue == 1 && FarObjModel.LightLots == 1 && FarObjModel.ParkedLots == 0 && FarObjModel.TimerRows == 0, "due row: promoted on its tick, row released, lot stays FarLight");
        long t1 = kDwell + 41 * kMin;
        Check(Pk(1, t1, far, 1) && FarObjModel.Due(1, t1 + 1, 2) && FarObjModel.PromoteWrite == 1 && FarObjModel.State(1) == F, "timer count changed: promoted (outside write)");
        Pk(1, t1, far, 1);
        long[] moved = { kDwell + 100 * kMin }, past = { t1 + kMin };
        FarObjModel.Resnap(1, t1 + 5 * kMin, moved, sPer, 1);
        Check(FarObjModel.Resnaps == 1 && FarObjModel.Get(1).NextDue == moved[0] && FarObjModel.State(1) == K && FarObjModel.Late == 0, "pass: a re-timed timer moves next due");
        FarObjModel.Resnap(1, t1 + 6 * kMin, past, sPer, 1);
        Check(FarObjModel.Late == 1 && FarObjModel.State(1) == F && FarHoldCore.Lots == 0, "pass: a timer re-timed into the past is counted late and the lot promoted");
        Pk(1, t1 + 6 * kMin, far, 1);
        Check(J(1, 3, t1 + 7 * kMin, 100f, 0, false, true) == L && FarObjModel.Records == 0 && FarHoldCore.Lots == 0 && FarObjModel.ParkedLots == 0 && FarObjModel.LightLots == 0 && FarObjModel.LeftCount == 1, "L8-L9: a viewer near promotes and drops the record; the L6 row is queued once");
        FarObjModel.ClearLeft();

        Light(2); Pk(2, kDwell, far, 1);
        Check(J(2, 3, kDwell + kMin, 300f, FarObjModel.X3, false, true) == X && FarHoldCore.Lots == 0 && FarObjModel.Records == 0, "L11: a household row on a parked lot releases it");
        Light(3); Pk(3, kDwell, far, 1);
        Check(Pu(3, kDwell + kMin, false, true, true, 0, 300f, true) == FarObjModel.Run && FarObjModel.HhParked == 1 && FarHoldCore.Lots == 0 && FarObjModel.Records == 0, "EP4 on a parked lot: a household lot runs the pulse and the park ends");
        Light(4); Pk(4, kDwell, far, 1);
        Check(FarObjModel.Evict(4, kDwell + 2) && FarObjModel.HhParked == 2 && FarHoldCore.Lots == 0 && FarObjModel.Records == 0, "EP5: Hook A's eviction drops the record and the row");
        Light(5); Pk(5, kDwell, far, 1);
        FarHoldCore.ReleaseAll("selftest");
        Check(J(5, 3, kDwell + kMin, 300f, 0, false, true) == F && FarObjModel.Orphans == 1 && FarObjModel.ParkedLots == 0, "V2: a FarParked record without its row is counted and falls back to FarLight");
        Check(FarHoldCore.ParkLotModel(77) && FarObjModel.Due(77, 1, 0) && FarObjModel.Orphans == 2 && FarHoldCore.Lots == 0, "V2: a flagged row without a record is counted and released");
        Light(6); Pk(6, kDwell, far, 1);
        Check(FarObjModel.Judge(6, 3, kDwell + kMin, kDwell, 300f, 0, false, true, 1f, 2f, 3f, 20f, false) == F && FarHoldCore.Lots == 0 && FarObjModel.Orphans == 2, "farobjlot off: the lot leaves FarHold, FarLight stays");
        Check(FarHoldCore.ParkLot(8, FarHoldCore.OwnerFO), "a diagnostic park without state");
        Light(8);
        Check(J(8, 3, kDwell + kMin, 100f, 0, false, true) == L && FarHoldCore.IsLotParked(8) && FarHoldCore.ReleaseLot(8), "the machine does not release a park it did not make");
        J(9, 1, 0, 300f, 0, false, false); J(9, 2, kDwell, 300f, 0, false, false);
        int light = FarObjModel.LightLots;
        Check(FarObjModel.State(9) == P && FarObjModel.WantsPark(9, kDwell, kDwell) && Pk(9, kDwell, far, 1) && FarObjModel.State(9) == K && FarObjModel.LightLots == light + 1, "L3: park straight from GoFarPending stops the pulses");

        // FO-5: shadow (would-park) and the save flush
        FarObjModel.Reset(); FarHoldCore.Reset();
        Light(1);
        Check(FarObjModel.Park(1, kDwell, kMinPark, far, sPer, 1, true, true, true) && FarObjModel.State(1) == K && FarObjModel.Get(1).Shadow && FarHoldCore.Lots == 0 && FarObjModel.ShadowParks == 1 && FarObjModel.Parks == 0, "shadow: record and snapshot, no FarHold row");
        Check(J(1, 3, kDwell + kMin, 300f, 0, false, true) == K && FarObjModel.Orphans == 0, "shadow: a would-park is not an orphan");
        FarObjModel.Resnap(1, kDwell + 5 * kMin, far, sPer, 1, true);
        Check(FarObjModel.State(1) == K && FarObjModel.ShadowDiff == 0, "shadow compare: nothing due, nothing changed");
        FarObjModel.Resnap(1, kDwell + 6 * kMin, due, sPer, 3, true);
        Check(FarObjModel.State(1) == F && FarObjModel.ShadowDiff == 1 && FarObjModel.ShadowTicks == 6 * kMin, "shadow compare: timers changed with nothing due is counted");
        FarObjModel.Park(1, kDwell + 6 * kMin, kMinPark, far, sPer, 1, true, true, true);
        FarObjModel.Resnap(1, far[0] + 1, far, sPer, 0, true);
        Check(FarObjModel.State(1) == F && FarObjModel.ShadowDiff == 1 && FarObjModel.PromoteDue == 1, "shadow compare: past the first due the would-park ends, no diff");
        FarObjModel.Park(1, kDwell, kMinPark, far, sPer, 1, true, true, true);
        FarObjModel.Resnap(1, kDwell + kMin, far, sPer, 1, false);
        Check(FarObjModel.State(1) == F, "shadow switched off: the would-park ends at the next pass");
        Check(!FarObjModel.Park(1, kDwell, kMinPark, far, sPer, 1, true, false, true) && FarObjModel.BlockHold == 1, "shadow asks the same guards");
        for (ulong i = 2; i <= 6; i++) { Light(i); Pk(i, kDwell, far, 1); }
        long retry = kDwell + 40 * kMin;
        Check(FarObjModel.FlushParked(kDwell + 10 * kMin, retry) == 5 && FarHoldCore.Lots == 0 && FarObjModel.ParkedLots == 0 && FarObjModel.FlushLots == 5 && FarObjModel.State(2) == F && FarObjModel.FlushParked(kDwell + 10 * kMin, retry) == 0, "save flush: every parked lot leaves FarHold");
        Check(!FarObjModel.WantsPark(2, retry - 1, kDwell) && FarObjModel.WantsPark(2, retry, kDwell), "save flush: a lot parks again only after a dwell");

        long tick; ulong lot; int ti, from, to, why;
        ulong h1 = Mini(), h2 = Mini();
        Check(h1 == h2 && h1 != 0 && FarObjModel.TraceCount == 7 && FarObjModel.TraceAt(0, out tick, out lot, out ti, out from, out to, out why) && lot == 1 && tick == kDwell && ti == 1 && from == F && to == K && why == FarObjModel.WhyDwell, "trace: same inputs, same hash; first line");
        Check(FarObjModel.TraceAt(6, out tick, out lot, out ti, out from, out to, out why) && lot == 4 && from == K && to == F && why == FarObjModel.WhyScope && !FarObjModel.TraceAt(7, out tick, out lot, out ti, out from, out to, out why), "trace: last line, end");

        FarObjModel.Reset(); FarHoldCore.Reset();
        for (ulong i = 1; i <= 10000; i++) { Light(i); Pk(i, kDwell, far, 1); }
        Check(FarObjModel.ParkedLots == 10000 && FarHoldCore.ModelLots == 10000 && FarObjModel.TimerRows == 10000 && FarObjModel.ParkedHigh == 10000, "10,000 lots parked");
        for (ulong i = 1; i <= 10000; i++) { if (i % 2 == 0) FarObjModel.Due(i, far[0] + 1, 1); J(i, 3, far[0] + 2, 100f, 0, false, true); }
        Check(FarObjModel.Records == 0 && FarObjModel.ParkedLots == 0 && FarObjModel.LightLots == 0 && FarObjModel.TimerRows == 0 && FarHoldCore.Lots == 0 && FarHoldCore.ModelLots == 0 && FarObjModel.Orphans == 0 && FarObjModel.TraceCount == 20000, "10,000 promotes: sizes 0");
        for (int c = 0; c < 100; c++)
        {
            for (ulong i = 1; i <= 50; i++) { Light(i); Pk(i, kDwell, far, 1); }
            FarObjModel.DropAll();
        }
        Check(FarObjModel.Records == 0 && FarObjModel.ParkedLots == 0 && FarHoldCore.Lots == 0 && FarHoldCore.ForeignRelease == 0, "100 load / quit cycles with parked lots: sizes 0");
    }
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }
    const int L = FarObjModel.Live, P = FarObjModel.GoFarPending, F = FarObjModel.FarLight, X = FarObjModel.Excluded;
    const long kMin = 100, kDwell = 30 * kMin;  // test ticks per sim minute

    // Judge(lot, pass, now, dwell, edgeDist, excl, simNear, lightOn, x, y, z, r)
    static int J(ulong lot, int pass, long now, float dist, int excl, bool simNear, bool light) { return FarObjModel.Judge(lot, pass, now, kDwell, dist, excl, simNear, light, 1f, 2f, 3f, 20f); }
    // Pulse(lot, rec, now, frozen, scopeOk, hhLot, actors, edgeDist, live)
    static int Pu(ulong lot, long now, bool frozen, bool scopeOk, bool hhLot, int actors, float dist, bool live) { return FarObjModel.Pulse(lot, FarObjModel.Get(lot), now, frozen, scopeOk, hhLot, actors, dist, live); }

    static int Main()
    {
        FarObjModel.Reset(); FarHoldCore.Reset();
        // L1, dwell, L4
        Check(J(1, 1, 0, 180f, 0, false, true) == L && FarObjModel.Records == 0, "between the edges with no record: Live, no record");
        Check(J(1, 1, 0, 200f, 0, false, true) == L && FarObjModel.Records == 0, "exactly on the park edge: Live");
        Check(J(1, 1, 0, 250f, 0, true, true) == L && FarObjModel.Records == 0, "far but a Sim on or near it: Live");
        Check(J(1, 1, 0, 250f, 0, false, true) == P && FarObjModel.Records == 1, "L1: past the park edge");
        Check(J(1, 2, kDwell - 1, 250f, 0, false, true) == P && FarObjModel.LightLots == 0, "dwell not met");
        Check(J(1, 3, kDwell - 1, 170f, 0, false, true) == P, "between the edges: the dwell keeps running (hysteresis)");
        Check(Pu(1, kDwell - 1, false, true, false, 0, 250f, true) == FarObjModel.Run, "a pending lot never skips a pulse");
        Check(J(1, 4, kDwell, 250f, 0, false, true) == F && FarObjModel.LightLots == 1 && FarObjModel.LightIn == 1, "L4: dwell met, FarLight");
        FarObjModel.Rec rec = FarObjModel.Get(1);
        Check(rec != null && rec.X == 1f && rec.Y == 2f && rec.Z == 3f && rec.R == 20f && rec.Pass == 4, "the record keeps the lot's circle and the pass");

        // EP4 pulses
        Check(Pu(1, 5000, false, true, false, 0, 250f, true) == FarObjModel.Skip, "FarLight, all checks pass: skip");
        Check(Pu(1, 5000, false, false, true, 5, 0f, false) == FarObjModel.Skip, "same tick: the lot's three pulses share one answer");
        Check(Pu(1, 5001, false, true, false, 0, 250f, false) == FarObjModel.Would, "shadow: would");
        Check(Pu(1, 5002, true, true, false, 0, 250f, true) == FarObjModel.Run && FarObjModel.State(1) == F, "frozen: body runs, nothing changes");
        Check(Pu(1, 5004, false, true, false, 0, 250f, true) == FarObjModel.Skip && Pu(1, 5004, true, true, false, 0, 250f, true) == FarObjModel.Run,
            "frozen is tested before the cached answer of the tick (the sim tick stands still while paused)");
        // L6: the skipped zombie time is owed and handed to the caller when the lot leaves FarLight
        FarObjModel.OweZombie(FarObjModel.Get(1), 1.5f); FarObjModel.OweZombie(FarObjModel.Get(1), 2f); FarObjModel.OweZombie(FarObjModel.Get(1), -1f); FarObjModel.OweZombie(null, 1f);
        Check(FarObjModel.Get(1).Skipped && FarObjModel.Get(1).ZombieOwed == 3.5f && FarObjModel.LeftCount == 0, "skipped zombie time adds up on the record");
        Check(Pu(1, 5003, false, true, false, 1, 250f, true) == FarObjModel.Run && FarObjModel.State(1) == L && FarObjModel.SimArrive == 1 && FarObjModel.GoNear == 1 && FarObjModel.LightLots == 0, "a Sim arrived: body runs, record dropped (L6)");
        System.Collections.Generic.List<ulong> li = new System.Collections.Generic.List<ulong>(); System.Collections.Generic.List<float> lo = new System.Collections.Generic.List<float>();
        FarObjModel.TakeLeft(li, lo);
        Check(li.Count == 1 && li[0] == 1 && lo[0] == 3.5f && FarObjModel.LeftCount == 0, "L6 row: the lot and its owed zombie minutes, taken once");
        Check(Pu(1, 5003, false, true, false, 0, 250f, true) == FarObjModel.Run, "after the drop: runs");

        // household rows at a pulse: X1-X3 lot, scope unknown, viewer near
        for (int k = 0; k < 3; k++)
        {
            J(2, 1, 0, 300f, 0, false, true); J(2, 2, kDwell, 300f, 0, false, true);
            Check(FarObjModel.State(2) == F, "lot 2 FarLight again");
            int r = k == 0 ? Pu(2, 9000 + k, false, true, true, 0, 300f, true) : k == 1 ? Pu(2, 9000 + k, false, false, false, 0, 300f, true) : Pu(2, 9000 + k, false, true, false, 0, 149f, true);
            Check(r == FarObjModel.Run && FarObjModel.State(2) == L, "pulse check " + k + " (household lot / unknown scope / viewer near): body runs, lot leaves FarLight");
        }
        Check(FarObjModel.HhCaught == 2 && FarObjModel.NearCall == 1 && FarObjModel.LightLots == 0 && FarObjModel.Records == 0, "pulse leave counters");
        Check(FarObjModel.LeftCount == 0, "a lot that left FarLight with no pulse skipped (shadow, or caught on its first pulse) has no L6 row: it is as EA left it");
        // shadow never owes: would-skips leave Skipped false
        J(2, 1, 0, 300f, 0, false, true); J(2, 2, kDwell, 300f, 0, false, true);
        Check(Pu(2, 9100, false, true, false, 0, 300f, false) == FarObjModel.Would && !FarObjModel.Get(2).Skipped, "shadow would-skip does not mark the record");
        J(2, 3, kDwell + 1, 100f, 0, false, true);
        Check(FarObjModel.LeftCount == 0 && FarObjModel.Records == 0, "shadow go-near: no L6 row");

        // never-far rows in the pass (L11), household and other
        J(3, 1, 0, 300f, 0, false, true); J(3, 2, kDwell, 300f, 0, false, true);
        int gn = FarObjModel.GoNear;
        Check(J(3, 3, kDwell + 1, 300f, FarObjModel.X3, false, true) == X && FarObjModel.Records == 0 && FarObjModel.GoNear == gn + 1 && FarObjModel.ExclHousehold == 1, "L11: a household Sim on a FarLight lot excludes it");
        Check(J(3, 4, kDwell + 2, 300f, FarObjModel.X9, false, true) == X && FarObjModel.ExclOther == 1 && FarObjModel.Records == 0, "world lot: excluded, no record");
        Check(J(3, 4, kDwell + 2, 300f, FarObjModel.X8, false, true) == X && FarObjModel.ExclHousehold == 2, "X8 unknown scope counts as a household row");
        Check(J(3, 5, kDwell + 3, 300f, 0, false, true) == P, "L12: the row is gone, judged again from Live");
        Check(J(3, 6, kDwell + 4, 300f, 0, true, true) == L && FarObjModel.BlockSim == 1 && FarObjModel.Records == 0, "L2: a Sim near a pending lot");

        // L6 in the pass, farobjlight off, sweep, lot gone, drop all
        J(4, 1, 0, 300f, 0, false, true); J(4, 2, kDwell, 300f, 0, false, true);
        Check(J(4, 3, kDwell + 1, 149f, 0, false, true) == L && FarObjModel.Records == 0, "L6: a viewer inside the near edge");
        J(5, 1, 0, 300f, 0, false, false);
        Check(J(5, 2, kDwell, 300f, 0, false, false) == P && FarObjModel.LightLots == 0, "farobjlight off: stays GoFarPending");
        Check(J(5, 3, kDwell, 300f, 0, false, true) == F && Pu(5, 7000, false, true, false, 0, 300f, true) == FarObjModel.Skip, "light on: FarLight, a pulse skipped");
        FarObjModel.OweZombie(FarObjModel.Get(5), 4f);
        Check(J(5, 4, kDwell, 300f, 0, false, false) == P && FarObjModel.LightLots == 0 && FarObjModel.LeftCount == 1 && FarObjModel.Records == 1, "light off (the off arm of an A/B): back to pending with its record and its dwell kept, L6 row queued");
        li.Clear(); lo.Clear(); FarObjModel.TakeLeft(li, lo);
        Check(li[0] == 5 && lo[0] == 4f && !FarObjModel.Get(5).Skipped && FarObjModel.Get(5).ZombieOwed == 0f, "the L6 row carries the owed time; the record starts clean");
        Check(J(5, 4, kDwell, 300f, 0, false, true) == F && FarObjModel.LightLots == 1 && J(5, 4, kDwell, 300f, 0, false, false) == P, "light on again: FarLight on the next pass, no new dwell");
        Check(FarObjModel.NeedsNear(5, kDwell, kDwell) && !FarObjModel.NeedsNear(5, kDwell - 1, kDwell + 5000) && !FarObjModel.NeedsNear(99, 0, 0), "the slow near test is asked only for a lot at or past its dwell");
        J(6, 4, 0, 300f, 0, false, true);
        Check(FarObjModel.Records == 2 && FarObjModel.Sweep(4) == 0 && FarObjModel.Sweep(5) == 2 && FarObjModel.Records == 0 && FarObjModel.Gone == 2, "sweep: records the pass did not touch go (L13)");
        J(7, 1, 0, 300f, 0, false, true); FarHoldCore.ParkLot(7, FarHoldCore.OwnerFO);
        FarObjModel.LotGone(7);
        Check(FarObjModel.Records == 0 && FarHoldCore.IsLotParked(7) && FarHoldCore.ReleaseLot(7) && FarObjModel.Gone == 3, "lot gone: record dropped; a park without far-object state is its caller's (the hub releases it, FO-4)");
        for (ulong i = 10; i < 20; i++) { J(i, 1, 0, 300f, 0, false, true); J(i, 2, kDwell, 300f, 0, false, true); }
        Check(FarObjModel.LightLots == 10 && FarObjModel.DropAll() == 10 && FarObjModel.Records == 0 && FarObjModel.LightLots == 0 && FarObjModel.Drops == 10 && FarObjModel.DropAll() == 0, "L14: drop all");

        // bands (docs/322)
        Check(FarObjModel.Band(0f) == 0 && FarObjModel.Band(50f) == 1 && FarObjModel.Band(149f) == 1 && FarObjModel.Band(150f) == 2 && FarObjModel.Band(400f) == 3 && FarObjModel.Band(1000f) == 4 && FarObjModel.Band(-5f) == 0, "bands 50 / 150 / 400 / 1000 m");

        // leak churn (docs/350 §13.3): FarLight / go-near of 10,000 lots, 100 load / quit cycles, sizes back to 0
        FarObjModel.Reset();
        for (ulong i = 1; i <= 10000; i++) { J(i, 1, 0, 300f, 0, false, true); J(i, 2, kDwell, 300f, 0, false, true); }
        Check(FarObjModel.Records == 10000 && FarObjModel.LightLots == 10000 && FarObjModel.RecordsHigh == 10000, "10,000 lots FarLight");
        for (ulong i = 1; i <= 10000; i++) J(i, 3, kDwell + 1, 100f, 0, false, true);
        Check(FarObjModel.Records == 0 && FarObjModel.LightLots == 0 && FarObjModel.GoNear == 10000 && FarObjModel.LeftCount == 0, "10,000 go-nears: sizes 0");
        // L6 rows nobody takes are capped
        for (ulong i = 1; i <= (ulong)FarObjModel.kLeftMax + 10; i++) { J(i, 1, 0, 300f, 0, false, true); J(i, 2, kDwell, 300f, 0, false, true); Pu(i, 100, false, true, false, 0, 300f, true); J(i, 3, kDwell + 1, 100f, 0, false, true); }
        Check(FarObjModel.LeftCount == 10 && FarObjModel.LeftLost == FarObjModel.kLeftMax && FarObjModel.Records == 0, "L6 rows are capped at " + FarObjModel.kLeftMax + " (counted as lost)");
        FarObjModel.ClearLeft();
        for (int c = 0; c < 100; c++)
        {
            for (ulong i = 1; i <= 50; i++) { J(i, 1, 0, 300f, 0, false, true); J(i, 2, kDwell, 300f, 0, false, i % 2 == 0); }
            FarObjModel.DropAll();
        }
        Check(FarObjModel.Records == 0 && FarObjModel.LightLots == 0 && FarObjModel.Drops == 5000, "100 load / quit cycles: sizes 0");
        Parked();
        FarObjModel.Reset(); FarHoldCore.Reset();
        fails += FarObjClassTest.Run();  // FO-6 named models (FarObjClassTest.cs)
        fails += FarObjApplyTest.Run();  // FO-7 apply at promote, D12 (FarObjApplyTest.cs)
        fails += FarObjExposureTest.Run();  // FO-9 exposure tables (FarObjExposureTest.cs)
        fails += FarObjGuardTest.Run();  // FO-10 own-thread, door and Sim wake guards (FarObjGuardTest.cs)
        fails += FarTrafficTest.Run();   // FO-12 wake, X5 vehicles, block kinds (FarTrafficTest.cs)
        fails += FarWorldLotTest.Run();  // FO-15 world-lot census rules (FarWorldLotTest.cs)
        Console.WriteLine(fails == 0 ? "farobj selftest: ok" : "farobj selftest: " + fails + " failed");
        return fails == 0 ? 0 : 1;
    }
}

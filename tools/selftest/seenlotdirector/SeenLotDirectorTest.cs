using System;
using Ts3Fixes;
using C = Ts3Fixes.SeenLotDirectorCore;

// Offline checks of SeenLotDirectorCore (seenlotdirector, docs/898).
static class SeenLotDirectorTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // an idle unseen low-LOD NPC that passes every Sim test
    static C.SimPoll Ok(float now, long tick)
    {
        C.SimPoll p = new C.SimPoll();
        p.Why = 0; p.Plain = true; p.NeedsOk = true; p.NowMin = now; p.Tick = tick; p.OpenTick = tick - 100;
        return p;
    }

    // a lot seen at two scans in a row, under target, at scan tick 80
    static C.LotRec Dwelt()
    {
        C.LotRec r = new C.LotRec();
        C.LotStep(r, true, 40, 1f, 6f, 2, 10f);
        return r;
    }

    static int Main()
    {
        // --- EA's numbers
        Check(C.Current(3, 2, 1) == 6, "current = on the lot + coming + followers");
        Check(C.Current(-1, 2, 0) == 2 && C.Current(1, -5, -5) == 1, "negative parts count as zero");
        Check(C.Under(6f, 5) && !C.Under(6f, 6) && !C.Under(6f, 7), "under target only below it (EA: current >= desired wants nobody)");
        Check(C.Under(0.4f, 0), "a fractional target above an empty lot is under (EA's score decides the chance)");
        Check(!C.Under(0f, 0) && !C.Under(-1f, 0) && !C.Under(float.NaN, 0), "no target, a closed venue or NaN wants nobody");
        Check(!C.Under(6f, -1), "a count below zero is no count");
        Check(C.Wants(0.01f) && !C.Wants(0f) && !C.Wants(-1f) && !C.Wants(float.NaN), "EA's score above zero is the only yes");
        Check(C.Whole(5.4f) == 5 && C.Whole(5.5f) == 6 && C.Whole(-2f) == 0 && C.Whole(float.NaN) == 0 && C.Whole(1e9f) == 1000, "whole target for the sample counter");

        // --- lots
        C.LotRec r = new C.LotRec();
        Check(C.LotStep(r, false, 40, 1f, 6f, 0, 10f) == C.kLotUnseen && !r.Open, "an unseen lot never opens");
        Check(C.LotStep(r, true, 80, 2f, 6f, 0, 10f) == C.kLotDwell && !r.Open, "the first scan that sees a lot opens nothing (dwell)");
        Check(C.LotStep(r, true, 120, 3f, 6f, 0, 10f) == C.kLotOpen && r.Open && r.OpenTick == 120, "seen twice in a row and under target: open");
        Check(C.LotStep(r, false, 160, 4f, 6f, 0, 10f) == C.kLotUnseen && !r.Open && r.Streak == 0, "unseen again: closed, streak over");
        Check(C.LotStep(r, true, 200, 5f, 6f, 0, 10f) == C.kLotDwell, "seen again: dwell starts over");
        r = Dwelt();
        Check(C.LotStep(r, true, 40 + 2 * C.kScanTicks + 1, 3f, 6f, 2, 10f) == C.kLotDwell, "a missed scan breaks the streak");
        r = Dwelt();
        Check(C.LotStep(r, true, 40 + 2 * C.kScanTicks, 3f, 6f, 2, 10f) == C.kLotOpen, "one late scan keeps the streak");
        r = Dwelt();
        Check(C.LotStep(r, true, 10, 3f, 6f, 2, 10f) == C.kLotDwell, "a tick behind the last scan (a load) starts over");
        r = Dwelt();
        Check(C.LotStep(r, true, 80, 2f, 6f, 6, 10f) == C.kLotAtTarget && !r.Open, "a lot at EA's target does not open");
        Check(C.LotStep(r, true, 120, 3f, 6f, 9, 10f) == C.kLotAtTarget && !r.Open, "a lot over EA's target does not open");
        Check(C.LotStep(r, true, 160, 4f, 0f, 0, 10f) == C.kLotAtTarget, "a venue EA wants empty at this hour does not open");
        Check(C.LotStep(r, true, 200, 5f, 6f, 5, 10f) == C.kLotOpen, "one short of the target opens");

        // lot gap
        C.LotTaken(r, 5f);
        Check(!r.Open && r.LastDirectMin == 5f, "a taken lot closes and stamps the visit");
        Check(C.LotStep(r, true, 240, 14.9f, 6f, 2, 10f) == C.kLotGap && !r.Open, "inside the lot gap: closed");
        Check(C.LotStep(r, true, 280, 15f, 6f, 2, 10f) == C.kLotOpen, "at the lot gap: open again");
        C.LotTaken(r, 15f);
        Check(C.LotStep(r, true, 320, 14f, 6f, 2, 10f) == C.kLotOpen, "a clock behind the stamp (a load) does not hold the lot");
        C.LotTaken(r, 20f);
        Check(C.LotStep(r, true, 360, 21.9f, 6f, 2, 0f) == C.kLotGap, "the lot gap has a floor of 2 sim-minutes");
        Check(C.LotStep(r, true, 400, 22f, 6f, 2, float.NaN) == C.kLotOpen, "a NaN gap is the floor");
        Check(C.LotGap(10f) == 10f && C.LotGap(1f) == 2f && C.GlobalGap(0f) == 1f && C.GlobalGap(5f) == 5f && C.GlobalGap(float.NaN) == 1f, "gap floors");
        Check(C.kLotGapFloorMin == 2f && C.kGlobalGapFloorMin == 1f, "the floors are 2 and 1 sim-minutes");

        // failed visit hold
        r = Dwelt();
        Check(C.LotStep(r, true, 80, 2f, 6f, 2, 10f) == C.kLotOpen && r.Open, "open before the failure");
        C.LotFailed(r, 2f);
        Check(!r.Open && r.HoldUntilMin == 62f, "a failed visit closes the lot for 60 sim-min");
        r = Dwelt();
        C.LotFailed(r, 2f);
        Check(!r.Open && C.LotStep(r, true, 80, 30f, 6f, 2, 10f) == C.kLotHeld && !r.Open, "a lot whose visit failed is held");
        Check(C.LotStep(r, true, 120, 61.9f, 6f, 2, 10f) == C.kLotHeld, "still held just before the hold ends");
        Check(C.LotStep(r, true, 160, 62f, 6f, 2, 10f) == C.kLotOpen, "open when the hold is over");
        r = Dwelt();
        r.HoldUntilMin = 5000f;
        Check(C.LotStep(r, true, 80, 2f, 6f, 2, 10f) == C.kLotOpen, "a hold further ahead than its length (clock went back) is dropped");
        Check(C.kFailHoldMin == 60f && C.kDwellScans == 2 && C.kScanTicks == 40, "hold 60 sim-min, dwell 2 scans, scan 40 ticks");

        // global gap
        Check(!C.GlobalOk(10f, 9f, 2f) && C.GlobalOk(11f, 9f, 2f) && C.GlobalOk(5f, 9f, 2f), "one directed visit per global gap; a clock behind the stamp passes");
        Check(C.GlobalOk(0f, float.NegativeInfinity, 2f), "no visit yet: ok");
        Check(!C.GlobalOk(9.5f, 9f, 0f), "the global gap has a floor of 1 sim-minute");

        // --- Sims
        C.SimPoll p = Ok(100f, 1000);
        Check(C.SimStep(null, p) == C.kSimOk, "an idle unseen plain NPC is taken");
        p.Player = true; Check(C.SimStep(null, p) == C.kSimNever && C.Never(true, 0, false), "a household Sim is never directed");
        p = Ok(100f, 1000); p.Why = 3; Check(C.SimStep(null, p) == C.kSimNever, "why household is never directed");
        foreach (int w in new[] { -1, 1, 2 }) { p = Ok(100f, 1000); p.Why = w; Check(C.SimStep(null, p) == C.kSimNever && C.PlayerScope(false, w), "unknown scope " + w + " is never directed"); }
        foreach (int w in new[] { 4, 5, 6, 7, 8 }) { p = Ok(100f, 1000); p.Why = w; Check(C.SimStep(null, p) == C.kSimNever && !C.PlayerScope(false, w), "a seen NPC (" + w + ") is not directed"); }
        p = Ok(100f, 1000); p.HighLod = true; Check(C.SimStep(null, p) == C.kSimNever, "a high-LOD Sim is not directed");
        Check(C.CounterOf(C.kSimNever) == -1, "never has no counter");
        p = Ok(100f, 1000); p.Exempt = true; Check(C.SimStep(null, p) == C.kSimExempt, "a Sim in a situation, role or service is refused");
        p = Ok(100f, 1000); p.Plain = false; Check(C.SimStep(null, p) == C.kSimPlain, "a Sim that is not plain is refused");
        p = Ok(100f, 1000); p.NeedsOk = false; Check(C.SimStep(null, p) == C.kSimNeeds, "low needs are refused");
        p = Ok(100f, 1000); p.Exempt = true; p.Plain = false; p.NeedsOk = false; Check(C.SimStep(null, p) == C.kSimExempt, "exempt is named first");
        p.Exempt = false; Check(C.SimStep(null, p) == C.kSimPlain, "then not plain");

        // Sim gap
        C.SimRec sr = new C.SimRec();
        sr.LastDirectMin = 100f;
        p = Ok(279.9f, 1000); Check(C.SimStep(sr, p) == C.kSimGap, "a Sim directed under 180 sim-min ago is refused");
        p = Ok(280f, 1000); Check(C.SimStep(sr, p) == C.kSimOk, "at 180 sim-min it may go again");
        p = Ok(50f, 1000); Check(C.SimStep(sr, p) == C.kSimOk, "a clock behind the stamp does not refuse");
        Check(C.SimStep(new C.SimRec(), Ok(0f, 0)) == C.kSimOk, "a record with no visit does not refuse");
        Check(C.kSimGapMin == 180f, "Sim gap is 180 sim-min");

        // parked first
        p = Ok(100f, 1000); p.ParkPool = true; p.OpenTick = 1000;
        Check(C.SimStep(null, p) == C.kSimPrefer, "with parking on, a Sim that is not parked waits");
        p.Parked = true; Check(C.SimStep(null, p) == C.kSimOk, "a parked Sim is taken at once");
        p.Parked = false; p.Tick = 1007; Check(C.SimStep(null, p) == C.kSimPrefer, "still waiting at 7 ticks");
        p.Tick = 1008; Check(C.SimStep(null, p) == C.kSimOk, "after 8 ticks any unseen idle Sim is taken");
        p.Tick = 900; Check(C.SimStep(null, p) == C.kSimOk, "a tick behind the opening does not block");
        p = Ok(100f, 1000); p.OpenTick = 1000; Check(C.SimStep(null, p) == C.kSimOk, "with parking off nobody waits");
        p = Ok(100f, 1000); p.ParkPool = true; p.OpenTick = 1000; p.NeedsOk = false; Check(C.SimStep(null, p) == C.kSimNeeds, "needs are named before the wait");

        // retest
        Check(C.RetestDue(null, 5), "a Sim with no record is tested");
        sr = new C.SimRec(); Check(C.RetestDue(sr, 0), "a fresh record is tested");
        sr.LastTestTick = 1000;
        Check(!C.RetestDue(sr, 1039) && C.RetestDue(sr, 1040) && C.RetestDue(sr, 999), "a refused Sim is tested again after 40 ticks, or when the tick went back");

        Check(!C.Stamps(C.kSimPrefer), "a Sim waiting for the parked pool is asked again at its next request");
        foreach (int sv0 in new[] { C.kSimExempt, C.kSimPlain, C.kSimNeeds, C.kSimGap, C.kEndDirected, C.kEndWould, C.kEndNoWant, C.kEndTest, C.kEndPush }) Check(C.Stamps(sv0), "answer " + sv0 + " stands for the retest gap");
        // a Sim that is not parked, asking every 2 ticks from tick 2 after each scan, is taken inside one scan period
        {
            bool taken = false;
            C.SimRec wr = null;
            for (long t = 1002; t < 1040 && !taken; t += 2)
            {
                if (!C.RetestDue(wr, t)) continue;
                C.SimPoll wp = Ok(100f, t); wp.ParkPool = true; wp.OpenTick = 1000;
                int wv = C.SimStep(wr, wp);
                if (wv == C.kSimOk) taken = true;
                else if (C.Stamps(wv)) { wr = new C.SimRec(); wr.LastTestTick = t; }
            }
            Check(taken, "the wait for the parked pool ends inside the scan period");
        }

        // end
        Check(C.End(false, false, true, false) == C.kEndNoWant, "EA's score zero everywhere: no want");
        Check(C.End(true, false, true, false) == C.kEndTest, "EA's test failed");
        Check(C.End(true, true, true, true) == C.kEndDirected, "queued: directed");
        Check(C.End(true, true, true, false) == C.kEndPush, "the queue refused");
        Check(C.End(true, true, false, false) == C.kEndWould && C.End(true, true, false, true) == C.kEndWould, "switch off: would, never directed");
        Check(C.End(false, true, true, true) == C.kEndNoWant, "no directed visit without EA's want");

        // counters
        int[] sv = { C.kSimExempt, C.kSimPlain, C.kSimNeeds, C.kSimGap, C.kSimPrefer, C.kEndDirected, C.kEndWould, C.kEndNoWant, C.kEndTest, C.kEndPush };
        int[] sc = { C.kCRefExempt, C.kCRefPlain, C.kCRefNeeds, C.kCRefSimGap, C.kCRefPrefer, C.kCDirected, C.kCWould, C.kCRefNoWant, C.kCRefTest, C.kCRefPush };
        for (int i = 0; i < sv.Length; i++) Check(C.CounterOf(sv[i]) == sc[i], "Sim verdict " + sv[i] + " has its counter");
        Check(C.CounterOf(C.kSimOk) == -1, "ok alone counts nothing");
        Check(C.LotCounterOf(C.kLotOpen) == C.kCUnderLots && C.LotCounterOf(C.kLotGap) == C.kCLotGap && C.LotCounterOf(C.kLotHeld) == C.kCLotHeld && C.LotCounterOf(C.kLotDwell) == C.kCLotDwell, "lot verdict counters");
        Check(C.LotCounterOf(C.kLotUnseen) == -1 && C.LotCounterOf(C.kLotAtTarget) == -1, "unseen and at-target lots count nothing");
        int[] all = { C.kCScans, C.kCSeenLots, C.kCUnderLots, C.kCCamSamples, C.kCCamSims, C.kCCamDesired, C.kCDirected, C.kCDirectedParked, C.kCArrived, C.kCArrivedSeen,
            C.kCNoArrival, C.kCWould, C.kCRefExempt, C.kCRefPlain, C.kCRefNeeds, C.kCRefSimGap, C.kCRefNoWant, C.kCRefTest, C.kCRefPrefer, C.kCRefPush, C.kCLotGap, C.kCLotHeld,
            C.kCLeak, C.kCErrors, C.kCVenueArrivals, C.kCCamUnder, C.kCLotDwell, C.kCVisitEnded };
        bool[] used = new bool[C.kSlots];
        bool distinct = true;
        foreach (int k in all) { if (k < 0 || k >= C.kSlots || used[k]) distinct = false; else used[k] = true; }
        Check(distinct && all.Length == 28, "28 distinct counters inside the block");
        Check(C.kSlot == 9200 && C.kSlots == 30, "block 9200-9229");

        // review r3 M3: parked = held now. Hand mutants: Parked = hasRec -> 2nd and 3rd fail; stale dropped -> 2nd; UntilMin dropped -> 3rd; <= for < -> 3rd.
        Check(C.Parked(true, false, 10f, 20f), "live record before its time is up: parked");
        Check(!C.Parked(true, true, 10f, 20f), "stale record (back from a pushed interaction): not parked");
        Check(!C.Parked(true, false, 20f, 20f) && !C.Parked(true, false, 25f, 20f), "record at or past UntilMin: not parked");
        Check(!C.Parked(false, false, 10f, 20f) && !C.Parked(true, false, float.NaN, 20f), "no record / unknown time: not parked");

        // directed visits under way
        C.DirRec d = new C.DirRec();
        d.SimId = 7; d.LotId = 55; d.Min = 100f;
        Check(C.DirStep(d, 55, 130f) == C.kDirArrived, "the directed Sim reached its lot");
        Check(C.DirStep(d, 56, 130f) == C.kDirWait, "another lot on the way is not the arrival");
        Check(C.DirStep(d, 0, 130f) == C.kDirWait && C.DirStep(d, 0, 220f) == C.kDirWait, "inside the window the scan waits");
        Check(C.DirStep(d, 0, 220.1f) == C.kDirFailed, "past 120 sim-min with no arrival: failed");
        // review r3 M2: the scan looks at the Sim. Hand mutants: DirLook = DirStep -> the next 4 fail; hasVisit ignored -> "under way" fails;
        // onLot ignored -> "on the lot" fails; no early/late split -> one of the two "ended" checks fails; found ignored -> "gone" fails.
        Check(C.DirLook(d, true, true, false, 101f) == C.kDirWait && C.DirLook(d, true, true, false, 200f) == C.kDirWait, "visit under way: wait");
        Check(C.DirLook(d, true, false, false, 100f + C.kEarlyEndMin) == C.kDirFailed, "visit ended at once and not on the lot: failed now, lot held");
        Check(C.DirLook(d, true, false, false, 100.1f + C.kEarlyEndMin) == C.kDirDropped, "visit ended later on the way: dropped, no hold");
        Check(C.DirLook(d, true, false, true, 130f) == C.kDirArrived && C.DirLook(d, true, true, true, 101f) == C.kDirArrived, "on the lot: arrived");
        Check(C.DirLook(d, false, true, true, 130f) == C.kDirDropped, "Sim gone: dropped");
        Check(C.DirLook(d, true, true, false, 220.1f) == C.kDirFailed && C.DirLook(d, true, false, true, 50f) == C.kDirFailed, "the age rule still ends a record first");
        Check(C.DirStep(d, 55, 221f) == C.kDirFailed, "a late arrival is not counted as one");
        Check(C.DirStep(d, 0, 50f) == C.kDirFailed && C.DirStep(d, 55, 50f) == C.kDirFailed, "a clock behind the start (a load) drops the record");
        Check(C.kArriveMaxMin == 120f && C.kMaxOpen == 8 && C.kPreferTicks == 8 && C.kRetestTicks == 40, "window 120 sim-min, 8 open lots, prefer 8 ticks, retest 40 ticks");

        Console.WriteLine(sFail == 0 ? "seenlotdirector selftest: " + sRun + " checks ok" : "seenlotdirector selftest: " + sFail + " of " + sRun + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}

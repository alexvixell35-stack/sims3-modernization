using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of FarWalkCore (farwalk F3, farviewcars F6; docs/handoff/farsim-liveness-design-1218.md): view settle and
// close, walker want and caps, spot probes and acceptance, pick order and rule, leases, the empty-road trigger, taxi world,
// transit crossing, counter line.
static class FarWalkTest
{
    static int sFail;
    static void Eq(string what, object want, object got)
    {
        if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); }
    }
    const long S = 1000000;

    static int Main()
    {
        // view: settled after 2 real s within 15 m; a move of 15 m or more restarts; a clock going back restarts
        FarWalkCore.ViewTracker v = new FarWalkCore.ViewTracker();
        Eq("settle first sample", false, v.Sample(100, 100, 0));
        Eq("settle 1.9 s", false, v.Sample(105, 100, 19 * S / 10));
        Eq("settle 2 s", true, v.Sample(110, 100, 2 * S));
        Eq("settle anchor kept", 100f, v.X);
        Eq("move 15 m restarts", false, v.Sample(115, 100, 3 * S));
        Eq("moved, 1 s", false, v.Sample(115, 100, 4 * S));
        Eq("moved, 2 s", true, v.Sample(115, 100, 5 * S));
        Eq("clock back restarts", false, v.Sample(115, 100, 1 * S));
        v.Reset();
        Eq("reset", false, v.Sample(115, 100, 10 * S));
        Eq("settled us", 0L, v.SettledUs(10 * S));

        // close: camera less than 60 m above its target; below the target (odd camera) is not close
        Eq("close 30", true, FarWalkCore.Close(130f, 100f));
        Eq("close 60", false, FarWalkCore.Close(160f, 100f));
        Eq("close below", false, FarWalkCore.Close(90f, 100f));

        // want a walker: settled, close, under 2 on screen, under 3 ours, 20 s since the last make
        Eq("want", true, FarWalkCore.WantWalker(true, true, 1, 0, 100 * S, -1));
        Eq("want not settled", false, FarWalkCore.WantWalker(false, true, 0, 0, 100 * S, -1));
        Eq("want far", false, FarWalkCore.WantWalker(true, false, 0, 0, 100 * S, -1));
        Eq("want enough", false, FarWalkCore.WantWalker(true, true, 2, 0, 100 * S, -1));
        Eq("want cap", false, FarWalkCore.WantWalker(true, true, 0, 3, 100 * S, -1));
        Eq("want under cap", true, FarWalkCore.WantWalker(true, true, 0, 2, 100 * S, -1));
        Eq("want gap 19 s", false, FarWalkCore.WantWalker(true, true, 0, 0, 119 * S, 100 * S));
        Eq("want gap 20 s", true, FarWalkCore.WantWalker(true, true, 0, 0, 120 * S, 100 * S));

        // probes: on the far side of the centre from the entry, 60 / 90 m out, straight or 25 degrees off
        float px, pz;
        FarWalkCore.Probe(0, 0, 0, 50, 0, out px, out pz);
        Eq("probe 0 x", -60f, (float)Math.Round(px, 3));
        Eq("probe 0 z", 0f, (float)Math.Round(pz, 3));
        FarWalkCore.Probe(1, 0, 0, 50, 0, out px, out pz);
        Eq("probe 1 x", -90f, (float)Math.Round(px, 3));
        FarWalkCore.Probe(2, 0, 0, 50, 0, out px, out pz);
        Eq("probe 2 r", 60f, (float)Math.Round(Math.Sqrt(px * px + pz * pz), 3));
        Eq("probe 2 off axis", true, Math.Abs(pz) > 20f);
        float p2z; FarWalkCore.Probe(2, 0, 0, 50, 0, out px, out p2z); float p4z; FarWalkCore.Probe(4, 0, 0, 50, 0, out px, out p4z);
        Eq("probe 2 and 4 mirror", (float)Math.Round(p2z, 3), (float)Math.Round(-p4z, 3));
        FarWalkCore.Probe(0, 10, 10, 10, 10, out px, out pz);   // entry on the centre: any direction, still 60 m out
        Eq("probe degenerate", 60f, (float)Math.Round(Math.Sqrt((px - 10) * (px - 10) + (pz - 10) * (pz - 10)), 3));

        // reach: entry within 150 - 40 m of the centre
        Eq("reach 110", true, FarWalkCore.LotInReach(0, 0, 110, 0));
        Eq("reach 111", false, FarWalkCore.LotInReach(0, 0, 111, 0));

        // spot: 40-120 m from the centre, walk to the entry under 150 m, line through the centre within 25 m
        Eq("spot ok", true, FarWalkCore.SpotOk(-80, 0, 0, 0, 50, 0));
        Eq("spot too near", false, FarWalkCore.SpotOk(-39, 0, 0, 0, 50, 0));
        Eq("spot too far", false, FarWalkCore.SpotOk(-121, 0, 0, 0, 20, 0));
        Eq("spot walk too long", false, FarWalkCore.SpotOk(-110, 0, 0, 0, 50, 0));
        Eq("spot walk 150", true, FarWalkCore.SpotOk(-100, 0, 0, 0, 50, 0));
        Eq("spot misses the view", false, FarWalkCore.SpotOk(-60, 60, 0, 0, 50, 60));
        Eq("spot crosses within 25", true, FarWalkCore.SpotOk(-60, 20, 0, 0, 50, 20));
        Eq("seg end clamp", 10f, FarWalkCore.SegDist(0, 0, 10, 0, 20, 0));
        Eq("seg zero length", 5f, FarWalkCore.SegDist(0, 0, 0, 0, 3, 4));

        // order: venue, far, removed; nearest first; ties by id
        List<FarWalkCore.Cand> c = new List<FarWalkCore.Cand>();
        c.Add(new FarWalkCore.Cand(5, FarWalkCore.CRemoved, 10));
        c.Add(new FarWalkCore.Cand(4, FarWalkCore.CFar, 50));
        c.Add(new FarWalkCore.Cand(3, FarWalkCore.CFar, 100));
        c.Add(new FarWalkCore.Cand(2, FarWalkCore.CVenue, 5000));
        c.Add(new FarWalkCore.Cand(1, FarWalkCore.CFar, 100));
        List<FarWalkCore.Cand> o = FarWalkCore.Order(c);
        string ids = ""; foreach (FarWalkCore.Cand x in o) ids += x.Id;
        Eq("order", "24135", ids);

        // pick rule
        Eq("pick ok", true, FarWalkCore.PickOk(false, true, true, false, true, false));
        Eq("pick player", false, FarWalkCore.PickOk(true, true, true, false, true, false));
        Eq("pick animal", false, FarWalkCore.PickOk(false, false, true, false, true, false));
        Eq("pick teen or elder", false, FarWalkCore.PickOk(false, true, false, false, true, false));
        Eq("pick role", false, FarWalkCore.PickOk(false, true, true, true, true, false));
        Eq("pick busy", false, FarWalkCore.PickOk(false, true, true, false, false, false));
        Eq("pick ours", false, FarWalkCore.PickOk(false, true, true, false, true, true));

        // lease: gone before arrived before the 3 min maximum; a clock going back ends it
        Eq("lease keep", FarWalkCore.LKeep, FarWalkCore.Lease(false, false, 0, 179 * S));
        Eq("lease timeout", FarWalkCore.LTimeout, FarWalkCore.Lease(false, false, 0, 180 * S));
        Eq("lease arrived", FarWalkCore.LArrived, FarWalkCore.Lease(false, true, 0, 500 * S));
        Eq("lease gone", FarWalkCore.LGone, FarWalkCore.Lease(true, true, 0, 1 * S));
        Eq("lease clock back", FarWalkCore.LTimeout, FarWalkCore.Lease(false, false, 10 * S, 5 * S));

        // F6: no road, no trigger; a road and 30 s without a car on screen: one trigger, then 30 s again; a car resets
        FarWalkCore f = new FarWalkCore();
        Eq("road due first", true, f.RoadDue(true, 0));
        Eq("road due unsettled", false, f.RoadDue(false, 0));
        Eq("no road no trigger", false, f.CarTick(true, 0, 0));
        Eq("no road no trigger later", false, f.CarTick(true, 0, 40 * S));
        f.Road(true, 40 * S);
        Eq("road not due 9 s", false, f.RoadDue(true, 49 * S));
        Eq("road due 10 s", true, f.RoadDue(true, 50 * S));
        Eq("empty starts", false, f.CarTick(true, 0, 41 * S));
        Eq("empty 29 s", false, f.CarTick(true, 0, 70 * S));
        Eq("empty 30 s", true, f.CarTick(true, 0, 71 * S));
        Eq("empty again 1 s", false, f.CarTick(true, 0, 72 * S));
        Eq("car resets", false, f.CarTick(true, 1, 80 * S));
        Eq("after car 29 s", false, f.CarTick(true, 0, 81 * S));
        Eq("after car 30 s +", false, f.CarTick(true, 0, 110 * S));
        Eq("after car 30 s", true, f.CarTick(true, 0, 111 * S));
        Eq("unsettled resets", false, f.CarTick(false, 0, 112 * S));
        Eq("unsettled 30 s", false, f.CarTick(true, 0, 140 * S));
        f.ViewMoved();
        Eq("moved: no road", false, f.CarTick(true, 0, 200 * S));
        Eq("moved: road due", true, f.RoadDue(true, 200 * S));

        // city world (fact 3): Late Night installed and the world type Downtown, both
        Eq("city", true, FarWalkCore.CityWorld(true, true));
        Eq("city without Late Night", false, FarWalkCore.CityWorld(false, true));
        Eq("Late Night, not Downtown", false, FarWalkCore.CityWorld(true, false));
        Eq("neither", false, FarWalkCore.CityWorld(false, false));

        // transit: home -> lot line within 60 m of the view centre
        Eq("transit crosses", true, FarWalkCore.TransitCrosses(-500, 0, 500, 50, 0, 0));
        Eq("transit misses", false, FarWalkCore.TransitCrosses(-500, 100, 500, 100, 0, 0));

        // counters and line
        Eq("names", FarWalkCore.kK, FarWalkCore.kName.Length);
        f.K[FarWalkCore.Made] = 2;
        Eq("line", "x made=2 push=0", f.Line("x", FarWalkCore.Made, FarWalkCore.PushNo));
        f.Clear();
        Eq("clear", 0L, f.K[FarWalkCore.Made]);
        Eq("no-steer name", "no-steer", FarWalkCore.kName[FarWalkCore.CNoSteer]);

        // road search hold: counted from the END of a slow call
        long S1 = FarWalkCore.kRoadSlowUs, len = 0;
        Eq("fast call holds nothing", 0L, FarWalkCore.RoadHold(10 * S, 10 * S + S1 - 1, ref len, 0));
        Eq("fast call keeps a hold", 99L, FarWalkCore.RoadHold(10 * S, 10 * S, ref len, 99));
        long hold = FarWalkCore.RoadHold(10 * S, 22 * S, ref len, 0);
        Eq("slow call holds from its end", 22 * S + FarWalkCore.kRoadHoldUs, hold);
        Eq("held right after", true, FarWalkCore.RoadHeld(hold, 22 * S));
        Eq("held to the last us", true, FarWalkCore.RoadHeld(hold, hold - 1));
        Eq("free at the end", false, FarWalkCore.RoadHeld(hold, hold));
        Eq("free with no hold", false, FarWalkCore.RoadHeld(0, 1));
        Eq("clock back does not hold for ever", false, FarWalkCore.RoadHeld(hold, -500 * S));
        foreach (long want in new long[] { 120, 240, 480, 480 })
        {
            FarWalkCore.RoadHold(0, 1, ref len, 0);   // a fast answer the caller refused comes first (VfwRoadSpot: 30 m, then 200 m)
            hold = FarWalkCore.RoadHold(0, S1, ref len, 0);
            len = FarWalkCore.RoadTook(S1, len);      // a slow spot taken does not reset either
            Eq("hold doubles to the ceiling", want * S, len);
            Eq("the long hold is held", true, FarWalkCore.RoadHeld(hold, S1));
        }
        FarWalkCore.RoadHold(0, 1, ref len, 0);
        Eq("a fast ask with no spot taken keeps the length", 480 * S, len);
        len = FarWalkCore.RoadTook(S1 - 1, len);
        Eq("a fast taken spot resets", 0L, len);
        FarWalkCore.RoadHold(0, S1, ref len, 0);
        Eq("back to the first hold", FarWalkCore.kRoadHoldUs, len);
        Eq("road point at the radius is kept", true, FarWalkCore.RoadKeep(130f, 0f, 100f, 0f, 30f));
        Eq("road point past the radius is dropped", false, FarWalkCore.RoadKeep(100f, 30.5f, 100f, 0f, 30f));
        Eq("an unfilled (0,0) slot is dropped", false, FarWalkCore.RoadKeep(0f, 0f, 500f, 500f, 200f));

        Console.WriteLine(sFail == 0 ? "farwalk: all checks passed" : "farwalk: " + sFail + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}

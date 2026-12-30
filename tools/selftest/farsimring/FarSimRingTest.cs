using System;
using System.Collections.Generic;
using Ts3Fixes;
using FM = Ts3Fixes.FarSimModel;

// Offline self-check of FS-11 (mods/ts3fixes/src/FarSimRingCore.cs, docs/355 §2.1-2.7): ring and lead segment, the LeadMax
// cap (no near within GapM of R_far), jumps, near-scan trigger, place grid (no leak), TTV order, budgets, and a sweep of a
// viewer across the ring through the real machine: flap 0 with FS-6's clamp; the same sweep with the clamp skipped must flap
// (the counter detects it). Mutation cases: each rule broken on purpose must fail its check.
static class FarSimRingTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    sealed class In : FM.IInputs
    {
        public int Excl(ulong id) { return 0; }
        public int WakeMin(ulong id) { return 360; }
        public bool Shift(ulong id, int day, out int s, out int e, out ulong place, out bool school) { s = e = 0; place = 0; school = false; return false; }
        public int VenueCount(int day) { return 0; }
        public ulong Venue(int day, int i) { return 0; }
        public int TravelMin(ulong a, ulong b) { return 20; }
        public int VisitPermille(ulong id, int day) { return 0; }
        public bool VisitOk(ulong id, int day, int minute) { return false; }
    }

    const int Live = 15000, Far = 45000;

    // One viewer moving along +x at speed cm/s, sampled every 100 ms for 1 s, ending at x0.
    static FarSimRingCore Moving(long x0, long speed)
    {
        FarSimRingCore r = new FarSimRingCore();
        r.ResetViewers(1);
        for (int i = 10; i >= 0; i--) r.Sample(0, x0 - speed * i / 10, 0, 1000 - 100 * i);
        r.Lead(Live, Far);
        return r;
    }

    // Sweep through the machine: a Sim parked at 600 m; the viewer is near it for nearMin, away for awayMin, repeated for
    // `hours`. The far detector runs every pass minute; the ring restores the Sim at once when it is near. Returns flap count.
    static long Sweep(bool clamp, int nearMin, int awayMin, int hours, out long goFars)
    {
        FM.Cfg c = new FM.Cfg();
        c.WorldSeed = 7; c.FarDwellMin = 5; c.ParkedDwellMin = 5; c.BoundaryPassMin = 1; c.FlapWindowMin = 10; c.GoFarRetryMin = 5; c.RingCm = 2500;
        if (clamp) FarSimOwnCore.Clamp(c);
        FM.Machine m = new FM.Machine(c, new In());
        FarSimRingCore ring = new FarSimRingCore();
        ring.ResetViewers(1);
        const ulong id = 42; const long simX = 60000;
        long t = 0;
        for (int min = 0; min < hours * 60; min++)
        {
            t += c.Ticks(1);
            bool near = min % (nearMin + awayMin) < nearMin;
            long vx = near ? simX : 0;
            ring.Sample(0, vx, 0, min * 1000L);
            ring.Lead(c.LiveRadiusCm, c.FarRadiusCm);
            FM.Rec r = m.Find(id);
            if (r != null && r.State >= FM.FarHome && r.State <= FM.VisitProposed && ring.Near(simX, 0, c.LiveRadiusCm))
            {
                m.Forced(id, t, FM.WRing);
                m.GoLiveDone(id, t, true);  // the restore
            }
            FarSimOwnCore.Dwell(m.Find(id));
            m.Boundary(id, t, FM.XNone, (int)Math.Abs(simX - vx), false, false, true, 1);
        }
        goFars = m.N[FM.CGoFar];
        return m.N[FM.CFlap];
    }

    static int Main()
    {
        // ---- ring and lead (§2.3) ----
        FarSimRingCore s = Moving(0, 0);
        Check(s.Near(Live + 2500 - 1, 0, Live) && !s.Near(Live + 2500 + 1, 0, Live), "static viewer: near = R_live + RingMin");
        FarSimRingCore mv = Moving(0, 1000);  // 10 m/s, lead 20 m
        Check(mv.Near(Live + 2500 + 1900, 0, Live) && !mv.Near(-(Live + 2500 + 1900), 0, Live), "moving viewer: the ring leads ahead, not behind");
        Check(!mv.Near(Live + 2500 + 2100, 0, Live), "lead = speed x RingLeadS (20 m at 10 m/s)");
        Check(!mv.Near(3500, 17437, Live) && mv.Near(2000, 17499, Live), "past the segment end the distance is to the end point (clamp at t = 1), not to the line");
        FarSimRingCore fast = Moving(0, 100000);  // 1 km/s: capped
        long max = fast.LeadMax(Live, Far);
        Check(max == Far - 5000 - Live - 2500, "LeadMax = R_far - GapM - R_live - RingMin");
        Check(fast.Near(Far - 5000 - 1, 0, Live) && !fast.Near(Far - 5000 + 1, 0, Live), "near never reaches within GapM of R_far (hysteresis in space, §2.5)");
        // mutation: with the cap lifted (GapM far below 0) the same fast viewer's ring reaches past R_far - GapM
        fast.GapCm = -1000000; fast.Lead(Live, Far);
        Check(fast.Near(Far - 5000 + 1, 0, Live), "mutation: without the LeadMax cap the ring crosses R_far - GapM (the cap is load-bearing)");

        // ---- jump (§2.7) and near-scan trigger (§2.2) ----
        FarSimRingCore j = new FarSimRingCore();
        j.ResetViewers(1);
        Check(!j.Sample(0, 0, 0, 0) && !j.NeedScan(), "first sample: anchor set, no scan");
        Check(!j.Sample(0, 1000, 0, 100) && !j.NeedScan(), "10 m step: below NearStepM, no scan");
        Check(!j.Sample(0, 2100, 0, 200) && j.NeedScan() && !j.NeedScan(), "21 m from the anchor: one scan, anchor moved");
        Check(j.Sample(0, 2100 + 15000, 0, 300) && j.Jumps == 1, "150 m in one sample: jump");
        long jx, jz; j.Speed(0, out jx, out jz);
        Check(jx == 0 && jz == 0, "after a jump: speed 0 (no lead from a jump)");
        for (int i = 1; i <= 4; i++) j.Sample(0, 17100 + 100 * i, 0, 300 + 100 * i);
        j.Speed(0, out jx, out jz);
        Check(jx == 0, "no speed during the 4-sample hold");
        j.Sample(0, 17600, 0, 800); j.Speed(0, out jx, out jz);
        Check(jx > 0, "speed comes back after the 4-sample hold");

        // ---- place grid (§2.2 step 3) ----
        FarSimRingCore g = Moving(0, 0);
        g.Put(1, 10000, 0); g.Put(2, 30000, 0); g.Put(3, -16000, 5000); g.Put(4, 900000, 900000);
        List<ulong> hit = g.NearIds(Live);
        Check(hit.Count == 2 && hit[0] == 1 && hit[1] == 3, "grid: exact near test, id order (" + string.Join(",", hit.ConvertAll(x => x.ToString()).ToArray()) + ")");
        g.Put(2, 1000, 0);
        Check(g.Entries == 4 && g.NearIds(Live).Contains(2), "grid: a moved place changes cell, one entry per id");
        g.Remove(1); g.Remove(2); g.Remove(3); g.Remove(4); g.Remove(4);
        Check(g.Entries == 0 && g.Cells == 0, "grid: no leak after every remove (entries and cells 0)");
        g.Put(5, -1, -1); g.Put(6, 6400, 6400);
        Check(g.Cells == 2 && g.NearIds(Live).Count == 2, "grid: negative coordinates and cell edges");
        g.Clear();
        Check(g.Entries == 0 && g.Cells == 0, "grid: clear");

        // ---- TTV order (§2.6) ----
        FarSimRingCore tv = Moving(0, 1000);
        long ahead = tv.Ttv(40000, 0, Live), behind = tv.Ttv(-40000, 0, Live), close = tv.Ttv(16000, 0, Live);
        Check(close < ahead && ahead < behind, "TTV: closer first, approached before receding (" + close + " " + ahead + " " + behind + ")");
        Check(tv.Ttv(10000, 0, Live) == 0, "TTV 0 inside R_live");

        // ---- budgets (line 7) ----
        FarSimRingCore b = new FarSimRingCore();
        b.BeginFrame();
        int gf = 0, gl = 0;
        for (int i = 0; i < 10; i++) { if (b.TakeGoFar()) gf++; if (b.TakeGoLive()) gl++; }
        Check(gf == 4 && gl == 4 && b.BudgetOver == 0, "per-frame budgets: 4 parks, 4 restores");
        b.BeginFrame();
        Check(b.TakeGoFar() && b.TakeGoLive(), "budgets reset each frame");
        bool left = true;
        for (int i = 1; i < 4; i++) left &= b.GoLiveLeft() && b.GoLiveLeft() && b.TakeGoLive();
        Check(left && !b.GoLiveLeft() && b.BudgetOver == 0, "GoLiveLeft: yes until the restore budget is used up, and asking takes nothing");

        // ---- sweep through the machine (hysteresis, §2.5) ----
        long fars;
        long flap = Sweep(true, 1, 8, 6, out fars);
        Check(flap == 0, "sweep across the ring, clamp on: flap 0 (" + flap + ")");
        long flapSlow = Sweep(true, 1, 30, 6, out fars);
        Check(flapSlow == 0 && fars > 0, "slow sweep, clamp on: the Sim still goes far between visits, flap 0 (go-fars " + fars + ")");
        long flapBad = Sweep(false, 1, 8, 6, out fars);
        Check(flapBad > 0, "mutation: FS-6 dwell clamp skipped, the same sweep flaps (" + flapBad + "): the counter detects it");

        Console.WriteLine(fails == 0 ? "farsimring selftest: PASS" : "farsimring selftest: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}

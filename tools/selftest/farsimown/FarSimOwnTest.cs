// Offline self-check of FS-6 (mods/ts3fixes/src/FarSimOwnCore.cs with FarSimModel.cs; docs/340 §6.3, docs/355 §2.3-2.5,
// §2.9): ownership table (one owner, household never owned, only FS releases, never half built, leak churn), the dwell
// clock after a forced T2 and a T3, flap 0 by the clamp, the clamp bits, an edge change that causes no T15, the tier.
using System;
using Ts3Fixes;
using FM = Ts3Fixes.FarSimModel;

static class FarSimOwnTest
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

    static FM.Machine New(int dwell, int pass)
    {
        FM.Cfg c = new FM.Cfg();
        c.WorldSeed = 7; c.FarDwellMin = dwell; c.BoundaryPassMin = pass; c.GoFarRetryMin = 5;
        return new FM.Machine(c, new In());
    }

    // One boundary call per pass minute for a Sim far away and at a safe point; returns the first tick of state `want`, or -1.
    static long RunUntil(FM.Machine m, ulong id, ref long t, int dCm, bool dwellClock, int want, int minutes)
    {
        for (int i = 0; i < minutes; i += m.C.BoundaryPassMin)
        {
            t += m.C.Ticks(m.C.BoundaryPassMin);
            FM.Rec r = m.Find(id);
            if (dwellClock) FarSimOwnCore.Dwell(r);
            m.Boundary(id, t, FM.XNone, dCm, false, false, true, 1);
            r = m.Find(id);
            if (r != null && (want == FM.FarHome ? r.State >= FM.FarHome && r.State <= FM.FarVenue : r.State == want)) return t;
        }
        return -1;
    }

    static int Main()
    {
        // ---- ownership table ----
        FarSimOwnCore o = new FarSimOwnCore();
        Check(o.Claim(1, true) == FarSimOwnCore.kPlayer && o.Count == 0 && o.PlayerRefused == 1, "household / selected / unknown scope never owned");
        Check(o.Claim(2, false) == FarSimOwnCore.kOk && o.Owned(2) && o.Count == 1, "claim");
        Check(o.Claim(2, false) == FarSimOwnCore.kTwoOwners && o.TwoOwners == 1 && o.TwoOwnersId == 2 && o.Count == 1, "second claim: two owners, first keeps the row");
        Check(!o.Mark(3, FarSimOwnCore.MHide, true) && o.HalfBuilt == 1, "mark on a Sim we do not own is refused and counted");
        Check(o.Mark(2, FarSimOwnCore.MHide, true), "a mark on an owned row is set (returns true)"); o.Mark(2, FarSimOwnCore.MNoUpdate, true);
        Check(o.Release(2, FarHoldCore.OwnerFO) == FarSimOwnCore.kForeign && o.ForeignRefused == 1 && o.Owned(2), "another owner's tag never releases an FS row");
        Check(o.Release(2, FarHoldCore.OwnerFS) == FarSimOwnCore.kMarksLeft && o.HalfBuilt == 2 && o.Owned(2), "release with marks left is refused (never half built)");
        o.Mark(2, FarSimOwnCore.MHide, false); o.Mark(2, FarSimOwnCore.MNoUpdate, false);
        Check(o.Release(2, FarHoldCore.OwnerFS) == FarSimOwnCore.kOk && o.Count == 0 && o.Releases == 1, "release after the marks are undone");
        Check(o.Release(2, FarHoldCore.OwnerFS) == FarSimOwnCore.kNotOwned, "release of a Sim we do not own");
        o.Claim(5, false); o.Mark(5, FarSimOwnCore.MAsleep, true); o.Claim(6, false);
        Check(o.High == 2 && o.Ids().Count == 2 && o.Ids()[0] == 5 && o.Ids()[1] == 6, "high water kept, ids in id order");
        Check(o.Clear() == 1 && o.Count == 0 && o.HalfBuilt == 3, "clear counts rows with marks left");
        for (int i = 0; i < 10000; i++)
        {
            ulong id = (ulong)(i % 97) + 100;
            if (o.Claim(id, false) != FarSimOwnCore.kOk) continue;
            o.Mark(id, FarSimOwnCore.MHeld, true); o.Mark(id, FarSimOwnCore.MHeld, false);
            o.Release(id, FarHoldCore.OwnerFS);
        }
        Check(o.Count == 0 && o.TwoOwners == 1 && o.HalfBuilt == 3, "leak churn: 10,000 claim / mark / release, size back to 0");

        // ---- dwell start: both clocks move to the entry into Live, only for a live record ----
        FM.Rec dr = new FM.Rec(); dr.State = FM.Live; dr.Ti = 1; dr.EnteredAt = 100; dr.FarSince = 10; dr.ParkedSince = 20;
        Check(FarSimOwnCore.Dwell(dr) && dr.FarSince == 100 && dr.ParkedSince == 100, "dwell: both starts move to the entry into Live");
        dr.State = FM.FarHome; dr.FarSince = 10; dr.ParkedSince = 20;
        Check(!FarSimOwnCore.Dwell(dr) && dr.FarSince == 10 && dr.ParkedSince == 20, "dwell: a record that is not live keeps its starts");

        // ---- dwell clock after a forced T2 (docs/355 §2.4) ----
        foreach (bool clock in new bool[] { false, true })
        {
            FM.Machine m = New(30, 1);
            long t = 0; const ulong id = 42;
            long t1 = RunUntil(m, id, ref t, 60000, clock, FM.GoFarPending, 200);
            m.Forced(id, t, FM.WObserved);  // observed: T2, the Sim stays far away
            Check(t1 > 0 && m.Find(id).State == FM.Live, "forced T2 (" + clock + ")");
            long t0 = t;
            long again = RunUntil(m, id, ref t, 60000, clock, FM.GoFarPending, 200);
            if (clock) Check(again - t0 >= m.C.Ticks(30), "dwell clock: no T1 within FarDwellMin of a forced T2 (" + (again - t0) + " ticks)");
            else Check(again - t0 < m.C.Ticks(30), "control: without the clock the old dwell start re-arms T1 at once");
        }

        // ---- dwell clock after a T3 timeout ----
        foreach (bool clock in new bool[] { false, true })
        {
            FM.Machine m = New(30, 1);
            long t = 0; const ulong id = 43;
            RunUntil(m, id, ref t, 60000, false, FM.GoFarPending, 200);
            t += m.C.Ticks(m.C.GoFarTimeoutMin);
            m.Drain(t, 0);  // T3: no safe point within GoFarTimeoutMin
            Check(m.Find(id).State == FM.Live && m.N[FM.CNoSafePoint] == 1, "T3 (" + clock + ")");
            long t0 = t, again = -1;
            for (int i = 0; i < 200 && again < 0; i++)
            {
                t += m.C.Ticks(1);
                FM.Rec r = m.Find(id);
                if (clock) FarSimOwnCore.Dwell(r);
                m.Boundary(id, t, FM.XNone, 60000, false, false, false, 1);  // never safe: stays pending once armed
                if (m.Find(id).State == FM.GoFarPending) again = t;
            }
            if (clock) Check(again - t0 >= m.C.Ticks(30), "dwell clock: T1 after a T3 waits FarDwellMin");
            else Check(again - t0 < m.C.Ticks(30), "control: without the clock T1 follows the retry time");
        }

        // ---- flap 0 by the clamp (docs/355 §2.5): go-live, then far again at once, pass 1 min ----
        foreach (bool clamp in new bool[] { false, true })
        {
            FM.Machine m = New(2, 1);
            if (clamp) Check(FarSimOwnCore.Clamp(m.C) == 1 && m.C.FarDwellMin == 11 && m.C.ParkedDwellMin == 60, "clamp raises FarDwellMin to FlapWindowMin + BoundaryPassMin");
            long t = 0; const ulong id = 44;
            for (int cyc = 0; cyc < 5; cyc++)
            {
                RunUntil(m, id, ref t, 60000, true, FM.FarHome, 300);
                m.Forced(id, t, FM.WObserved);
                m.GoLiveDone(id, t, true);
            }
            if (clamp) Check(m.N[FM.CFlap] == 0 && m.N[FM.CGoFar] == 5, "flap 0 with the clamp (" + m.N[FM.CFlap] + ")");
            else Check(m.N[FM.CFlap] > 0, "control: FarDwellMin 2 below the window flaps");
        }

        // ---- clamp bits (§2.3) ----
        FM.Cfg k = new FM.Cfg();
        Check(FarSimOwnCore.Clamp(k) == 0, "defaults need no clamp");
        FM.Cfg kp = new FM.Cfg(); kp.ParkedDwellMin = 1;
        Check(FarSimOwnCore.Clamp(kp) == 2 && kp.ParkedDwellMin == kp.FlapWindowMin + kp.BoundaryPassMin, "clamp raises ParkedDwellMin too");
        k.RingCm = 2500; k.FarRadiusCm = 30000; k.LiveRadiusCm = 23000;
        Check(FarSimOwnCore.Clamp(k) == 4 && k.RingCm == 2000, "ring lowered to fit R_far - 50 m");
        k.LiveRadiusCm = 26000;
        Check(FarSimOwnCore.Clamp(k) == 8, "stand-down when R_live + 50 m does not fit");

        // ---- edge change (§2.9): never a T15 ----
        foreach (bool rule in new bool[] { false, true })
        {
            FM.Machine m = New(30, 5);
            m.C.RingCm = 2500;
            long t = 0; const ulong id = 45;
            RunUntil(m, id, ref t, 60000, true, FM.FarHome, 300);
            m.C.FarRadiusCm = 20000; FarSimOwnCore.Clamp(m.C);   // edge cut: ring 0
            m.C.FarRadiusCm = 45000;                              // and back
            if (rule) FarSimOwnCore.Clamp(m.C); else m.C.RingCm = 2500;
            t += m.C.Ticks(5);
            m.Boundary(id, t, FM.XNone, 16000, false, false, false, 1);  // place 160 m from a viewer: outside R_live, inside the old ring
            bool t15 = m.Find(id).State == FM.PendingLive;
            if (rule) Check(!t15 && m.C.RingCm == 0, "edge change: ring never raised, no T15");
            else Check(t15, "control: a ring raised back makes the edge change a T15");
        }

        // ---- tier ----
        FM.Cfg c = new FM.Cfg();
        Check(FarSimOwnCore.Tier(FM.Live, FM.XHousehold, 90000, false, c) == 0 && FarSimOwnCore.Tier(FM.FarHome, 0, 0, false, c) == 3
            && FarSimOwnCore.Tier(FM.PendingLive, 0, 0, false, c) == 3 && FarSimOwnCore.Tier(FM.Live, 0, 15000, false, c) == 1
            && FarSimOwnCore.Tier(FM.GoFarPending, 0, 30000, true, c) == 1 && FarSimOwnCore.Tier(FM.GoFarPending, 0, 30000, false, c) == 2,
            "tier H / T1 / T2 / T3");
        Check(FarSimOwnCore.Tier(FM.Live, FM.XSituation, 30000, false, c) == 1, "an excluded Sim beyond the hand-off radius stays T1");

        // ---- free will off for all Sims (docs/409 row 9): read live per probe; scope facts keep their reasons ----
        {
            bool off = true;   // the setting, changed between two asks: never cached
            Check(FarSimOwnCore.SituationFact(true, 0) && FarSimOwnCore.SituationFact(false, 1) && FarSimOwnCore.SituationFact(false, 2) && !FarSimOwnCore.SituationFact(false, 0), "situation fact: free will off or a situation");
            FarSimShadowCore.Probe sit = delegate(int f) { return f == FarSimShadowCore.FSituation && FarSimOwnCore.SituationFact(off, 0); };
            Check(FarSimShadowCore.Excl(sit) == FM.XSituation, "free will off: an NPC is excluded (no plan, none goes far)");
            off = false;
            Check(FarSimShadowCore.Excl(sit) == FM.XNone, "free will back on: the next ask lifts it (mid-game change)");
            off = true;
            int[] scope = { FarSimShadowCore.FNoScopeData, FarSimShadowCore.FInActive, FarSimShadowCore.FSelected, FarSimShadowCore.FPlayer };
            int[] want = { FM.XUnknownScope, FM.XHousehold, FM.XSelected, FM.XUnknownScope };
            for (int i = 0; i < scope.Length; i++)
            {
                int fi = scope[i];
                FarSimShadowCore.Probe pr = delegate(int f) { return f == fi || (f == FarSimShadowCore.FSituation && FarSimOwnCore.SituationFact(off, 0)); };
                Check(FM.ScopeExcl(FarSimShadowCore.Excl(pr)) && FarSimShadowCore.Excl(pr) == want[i], "free will off: household / selected / unknown scope keep their scope reason (" + i + ")");
            }
            // a far Sim whose exclusion turns XSituation leaves far through T15 (settled to now) and never plans again while it holds
            FM.Machine m = New(30, 5);
            long t = 0; const ulong id = 77;
            RunUntil(m, id, ref t, 60000, true, FM.FarHome, 300);
            m.Boundary(id, t + m.C.Ticks(5), FM.XSituation, 60000, false, false, false, 1);
            Check(m.Find(id).State == FM.PendingLive, "free will off: a far Sim goes live (PendingLive), not planned on");
        }

        Console.WriteLine(fails == 0 ? "farsimown selftest: PASS" : "farsimown selftest: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}

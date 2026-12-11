using System;
using Ts3Fixes;

// Offline self-check of IntoLotCacheCore (docs/892) on a model of Lot.PlanRouteIntoLot's per-lot entry cache (house path,
// decompiled Lot.cs ~9006: flag set before the plan, spot reset to Invalid when this Sim's plan to it fails, mailbox next).
// The fix and four hand mutants run the same scenarios; each mutant must fail at least one check the fix passes.
static class IntoLotCacheTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    enum Policy { Ea, Fix, MutClearNow, MutNeverRetry, MutDoorAlways, MutIgnoreOwnPlan }

    const int Inv = -1;
    class Lot { public bool Validated; public int Spot = Inv; public int Door = 1; public bool HhLot; }

    class Model
    {
        public Policy P; public Lot L = new Lot(); public float Now; public int Plans;
        bool mRecorded; float mErasedAt;
        public Model(Policy p) { P = p; }

        bool On { get { return P != Policy.Ea; } }

        // the door's inside slot is the candidate; "reach" says whether this Sim's plan to it succeeds
        public string GoHome(bool reach)
        {
            bool reopened = false;
            if (On && P != Policy.MutNeverRetry && mRecorded)
            {
                bool retry = P == Policy.MutClearNow ? (L.Validated && L.Spot == Inv)
                    : IntoLotCacheCore.Retry(true, L.Validated, L.Spot == Inv, Now, mErasedAt);
                if (retry && IntoLotCacheCore.Scope(true, false, L.HhLot) == IntoLotCacheCore.kAct) { L.Validated = false; mRecorded = false; reopened = true; }
            }
            bool atEntry = L.Validated;
            string r = EaPlan(reach);
            if (On && IntoLotCacheCore.Erased(atEntry, L.Validated, true, L.Spot == Inv)
                && IntoLotCacheCore.Scope(true, false, L.HhLot) == IntoLotCacheCore.kAct) { mRecorded = true; mErasedAt = Now; }
            return reopened && r == "inside" ? "inside*" : r;
        }

        string EaPlan(bool reach)
        {
            if (L.Validated && L.Spot != Inv) { Plans++; if (reach && L.Spot == L.Door) return "inside"; if (reach) return "olddoor"; }
            if (!L.Validated)
            {
                L.Validated = true; L.Spot = Inv;
                L.Spot = L.Door; Plans++;
                if (reach) return "inside";
                L.Spot = Inv;
            }
            return "mailbox";
        }

        // Lot.SetFrontDoor; inOwnPlan = called from FindFrontDoor inside this lot's PlanRouteIntoLot
        public void SetFrontDoor(int door, bool inOwnPlan)
        {
            int before = L.Door; L.Door = door;
            if (!On) return;
            bool stale = P == Policy.MutDoorAlways ? L.Validated
                : P == Policy.MutIgnoreOwnPlan ? IntoLotCacheCore.FrontDoorStale(L.Validated, false, (ulong)before, (ulong)door, 0, 0)
                : IntoLotCacheCore.FrontDoorStale(L.Validated, inOwnPlan, (ulong)before, (ulong)door, 0, 0);
            if (stale) { L.Validated = false; mRecorded = false; }
        }
    }

    // returns the list of failed check names for one policy
    static string Run(Policy p)
    {
        string bad = "";
        // 1. poisoning: a stranded Sim validates first and fails; a resident comes home 90 sim-min later
        Model m = new Model(p);
        m.GoHome(false);
        m.Now = 30; string early = m.GoHome(true);
        m.Now = 90; string late = m.GoHome(true);
        if (early != "mailbox") bad += " waits";              // EA's answer inside the wait
        if (late != "inside*") bad += " reopens";              // decided again after the wait
        // 2. a stranded Sim calling every 10 sim-min for 10 h: at most one extra plan an hour over EA's single plan
        m = new Model(p);
        for (int i = 0; i < 60; i++) { m.Now = i * 10; m.GoHome(false); }
        if (m.Plans > 1 + 600 / (int)IntoLotCacheCore.kRetryMinutes) bad += " bounded";
        // 3. player sets another front door: the next plan targets the new door
        m = new Model(p);
        m.GoHome(true);
        m.SetFrontDoor(2, false);
        if (m.GoHome(true) != "inside") bad += " newdoor";
        // 4. a recalculation that stores the same door keeps a decided entry (no plan churn)
        m = new Model(p);
        m.GoHome(true); int plans = m.Plans;
        m.SetFrontDoor(1, false); m.GoHome(true);
        if (m.Plans != plans + 1 || !m.L.Validated) bad += " samedoor";
        // 5. EA's own validation picks a door through FindFrontDoor: that SetFrontDoor must not undo the decision
        m = new Model(p);
        m.L.Validated = true; m.L.Spot = 1;
        m.SetFrontDoor(3, true);
        if (!m.L.Validated) bad += " ownplan";
        return bad;
    }

    static void Main()
    {
        // core rules
        Check(IntoLotCacheCore.Scope(false, true, false) == IntoLotCacheCore.kWould, "off: would");
        Check(IntoLotCacheCore.Scope(true, false, true) == IntoLotCacheCore.kHousehold, "household lot needs hh");
        Check(IntoLotCacheCore.Scope(true, true, true) == IntoLotCacheCore.kAct, "household lot with hh");
        Check(IntoLotCacheCore.Scope(false, true, true) == IntoLotCacheCore.kWould, "hh alone does nothing");
        Check(!IntoLotCacheCore.Erased(true, true, true, true), "an earlier decision is not this call's erase");
        Check(!IntoLotCacheCore.Erased(false, true, false, true), "pets and horses are lotentrypet's");
        Check(!IntoLotCacheCore.Erased(false, true, true, false), "a decided spot is no erase");
        Check(IntoLotCacheCore.Retry(true, true, true, 10, 50), "clock went back: retry");
        Check(!IntoLotCacheCore.Retry(true, false, true, 500, 0), "EA decided again already");
        Check(!IntoLotCacheCore.Retry(false, true, true, 500, 0), "a lot this fix did not see erased stays EA's");
        Check(!IntoLotCacheCore.Retry(true, true, false, 500, 0), "a lot with a point is not re-opened");
        Check(!IntoLotCacheCore.Retry(true, true, true, 59, 0), "inside the wait");
        Check(!IntoLotCacheCore.FrontDoorStale(true, false, 7, 7, 3, 3), "the same doors stored again");
        Check(IntoLotCacheCore.FrontDoorStale(true, false, 7, 7, 3, 4), "override door changed");
        Check(!IntoLotCacheCore.FrontDoorStale(false, false, 7, 8, 0, 0), "nothing decided, nothing stale");

        // the player's household lot without intolotcachehh keeps EA's state
        Model h = new Model(Policy.Fix); h.L.HhLot = true;
        h.GoHome(false); h.Now = 90;
        Check(h.GoHome(true) == "mailbox", "household lot left to EA without hh");

        string ea = Run(Policy.Ea), fix = Run(Policy.Fix);
        Check(fix == "", "fix passes every scenario:" + fix);
        Check(ea.Contains("reopens") && ea.Contains("newdoor"), "EA shows both defects:" + ea);
        Policy[] muts = { Policy.MutClearNow, Policy.MutNeverRetry, Policy.MutDoorAlways, Policy.MutIgnoreOwnPlan };
        foreach (Policy mu in muts)
        {
            string b = Run(mu);
            Check(b != "", "mutant " + mu + " is caught");
            Console.WriteLine("mutant " + mu + ":" + b);
        }
        Console.WriteLine("EA:" + ea);
        if (sFails > 0) { Console.WriteLine(sFails + " intolotcache check(s) failed"); Environment.Exit(1); }
        Console.WriteLine("intolotcache selftest ok");
    }
}

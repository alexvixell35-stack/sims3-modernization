using System;
using Ts3Fixes;

// Offline self-check of RepickMemoCore (docs/994).
static class RepickMemoTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    const long Min = 100, Win = 30 * Min, Block = 20 * Min;
    const int K = 2;
    static readonly object DefA = typeof(string), DefB = typeof(int);

    static int Rec(RepickMemoCore m, ulong sim, object def, ulong t, long stamp, long now)
    {
        int f;
        return m.Record(sim, def, t, stamp, now, Win, Block, K, out f);
    }

    static int Cls(bool autonomous = true, bool hidden = false, bool fromSearch = true, bool cancelled = false, bool cancelExternal = false,
        bool routeFailed = false, bool lockRecent = false, bool targetSim = false, bool targetWide = false, bool household = false, bool rolePush = false)
    {
        return RepickMemoCore.Classify(autonomous, hidden, fromSearch, cancelled, cancelExternal, routeFailed, lockRecent, targetSim, targetWide, household, rolePush);
    }

    static void Main()
    {
        RepickMemoCore m = new RepickMemoCore();
        int f;

        // bad input
        Check(Rec(m, 0, DefA, 9, 1, 100) == RepickMemoCore.kNotRecorded && Rec(m, 1, DefA, 0, 1, 100) == RepickMemoCore.kNotRecorded
            && Rec(m, 1, null, 9, 1, 100) == RepickMemoCore.kNotRecorded && m.Count == 0, "no ids / no definition: not recorded");
        Check(m.Record(1, DefA, 9, 1, 100, Win, Block, 0, out f) == RepickMemoCore.kNotRecorded, "K 0: not recorded");

        // K fails inside the window block the (Sim, definition, target) pick
        Check(Rec(m, 1, DefA, 9, 7, 100) == RepickMemoCore.kCounted && m.Test(1, DefA, 9, 7, 110) == RepickMemoCore.kPass, "one fail: not refused");
        Check(Rec(m, 1, DefA, 9, 7, 200) == RepickMemoCore.kBlocked && m.BlockedCount == 1, "second fail: blocked");
        Check(m.IsBlocked(1, DefA, 9) && m.Test(1, DefA, 9, 7, 250) == RepickMemoCore.kRefuse, "same pick: refused");
        Check(m.Test(1, DefB, 9, 7, 250) == RepickMemoCore.kPass, "another definition on the target: passes");
        Check(m.Test(1, DefA, 8, 7, 250) == RepickMemoCore.kPass, "another target: passes");
        Check(m.Test(2, DefA, 9, 7, 250) == RepickMemoCore.kPass, "another Sim: passes");
        Check(Rec(m, 1, DefA, 9, 7, 300) == RepickMemoCore.kNotRecorded && m.Test(1, DefA, 9, 7, 200 + Block - 1) == RepickMemoCore.kRefuse, "fail while blocked: not extended");
        Check(m.Test(1, DefA, 9, 7, 200 + Block) == RepickMemoCore.kPass && m.Count == 0 && m.BlockedCount == 0, "block over: passes, row gone");

        // window
        Check(Rec(m, 1, DefA, 9, 7, 5000) == RepickMemoCore.kCounted && Rec(m, 1, DefA, 9, 7, 5000 + Win) == RepickMemoCore.kCounted, "fail after the window: starts again");
        Check(Rec(m, 1, DefA, 9, 7, 5000 + Win + 1) == RepickMemoCore.kBlocked, "two inside the new window: blocked");
        Check(m.Test(1, DefA, 9, 7, 100) == RepickMemoCore.kPass && m.BlockedCount == 0, "clock went back: dropped");

        // target changed: a different picture drops the row and passes
        m.Clear();
        Rec(m, 1, DefA, 9, 7, 100); Rec(m, 1, DefA, 9, 7, 110);
        Check(m.Test(1, DefA, 9, 8, 120) == RepickMemoCore.kChanged && m.Count == 0 && m.BlockedCount == 0, "target moved / freed: row dropped");
        Check(Rec(m, 1, DefA, 9, 7, 100) == RepickMemoCore.kCounted && Rec(m, 1, DefA, 9, 8, 110) == RepickMemoCore.kCounted, "fails on two pictures of the target: no block");
        Check(Rec(m, 1, DefA, 9, 8, 120) == RepickMemoCore.kBlocked, "two on the same picture: blocked");
        Check(Rec(m, 1, DefA, 9, 5, 130) == RepickMemoCore.kCounted && m.BlockedCount == 0, "fail on a changed target during a block: block ends, counting restarts");

        // success, player order, build/buy
        m.Clear();
        Rec(m, 1, DefA, 9, 7, 100); Rec(m, 1, DefA, 9, 7, 110);
        Check(m.Ok(1, DefA, 9) && m.Count == 0 && m.BlockedCount == 0 && !m.Ok(1, DefA, 9), "success: row gone");
        Rec(m, 1, DefA, 9, 7, 100); Rec(m, 1, DefA, 9, 7, 110); Rec(m, 1, DefB, 9, 7, 100); Rec(m, 2, DefA, 9, 7, 100); Rec(m, 2, DefA, 9, 7, 101);
        Check(m.ClearSim(1) == 2 && m.Count == 1 && m.BlockedCount == 1 && m.Test(2, DefA, 9, 7, 120) == RepickMemoCore.kRefuse, "player order: only that Sim's rows go");
        m.Clear();
        Check(m.Count == 0 && m.BlockedCount == 0 && m.Test(2, DefA, 9, 7, 120) == RepickMemoCore.kPass, "build/buy: everything goes");

        // bounded
        for (ulong s = 1; s <= RepickMemoCore.kMax; s++) Rec(m, s, DefA, 7, 1, 100);
        Check(m.Count == RepickMemoCore.kMax, "table full");
        Rec(m, 9999, DefA, 7, 1, 100 + Win);
        Check(m.Count == 1, "full table of stale windows pruned");
        m.Clear();
        for (ulong s = 1; s <= RepickMemoCore.kMax; s++) { Rec(m, s, DefA, 7, 1, 100); Rec(m, s, DefA, 7, 1, 101); }
        Check(m.Count == RepickMemoCore.kMax && m.BlockedCount == RepickMemoCore.kMax, "table of live blocks");
        Rec(m, 9999, DefA, 7, 1, 102);
        Check(m.Count == 1 && m.BlockedCount == 0, "full table of live blocks wiped");

        // which failures count
        Check(Cls() == RepickMemoCore.kOther, "NPC non-route failure of a scored pick: counted");
        Check(Cls(household: true) == RepickMemoCore.kOther, "household non-route failure: counted (refused only with repickmemohh)");
        Check(Cls(routeFailed: true) == RepickMemoCore.kLeftToAfc, "NPC route failure: autonomyfailcooldown's");
        Check(Cls(routeFailed: true, household: true) == RepickMemoCore.kRoute, "household route failure: counted");
        Check(Cls(routeFailed: true, lockRecent: true, household: true) == RepickMemoCore.kSkip, "locked door to an object (toilet): never counted");
        Check(Cls(routeFailed: true, lockRecent: true) == RepickMemoCore.kSkip, "NPC locked door to an object: never counted");
        Check(Cls(routeFailed: true, lockRecent: true, targetSim: true) == RepickMemoCore.kRoute, "NPC social to a Sim behind a locked door: counted");
        Check(Cls(cancelled: true) == RepickMemoCore.kSkip && Cls(cancelExternal: true) == RepickMemoCore.kSkip, "cancel / higher-priority push: never counted");
        Check(Cls(hidden: true) == RepickMemoCore.kSkip, "hidden script push: never counted");
        Check(Cls(targetWide: true) == RepickMemoCore.kSkip, "Terrain / Lot target: never counted");
        Check(Cls(autonomous: false) == RepickMemoCore.kSkip, "player-directed: never counted");
        Check(Cls(fromSearch: false, autonomous: false) == RepickMemoCore.kSkip, "script push without a role: never counted");
        Check(Cls(fromSearch: false, autonomous: false, rolePush: true, routeFailed: true) == RepickMemoCore.kRolePush, "role push with a failed route: rolerepush");
        Check(Cls(fromSearch: false, autonomous: false, rolePush: true) == RepickMemoCore.kSkip, "role push failing without a route failure: left alone");
        Check(Cls(fromSearch: false, autonomous: false, rolePush: true, routeFailed: true, household: true) == RepickMemoCore.kSkip, "household role push: never counted");
        Check(Cls(fromSearch: false, autonomous: false, rolePush: true, routeFailed: true, lockRecent: true) == RepickMemoCore.kSkip, "role push behind a locked door: left alone");
        Check(RepickMemoCore.AutonomousOffer(true, false) && !RepickMemoCore.AutonomousOffer(true, true) && !RepickMemoCore.AutonomousOffer(false, false), "only autonomy's own offers are refused");

        // firereplanmemo (FireReplanMemoCore, docs/995)
        const int L = FireReplanMemoCore.kPortalLocked, Reuse = FireReplanMemoCore.kReuse, Plan = FireReplanMemoCore.kPlan;
        const long Age = 10 * Min;
        Check(FireReplanMemoCore.AfterPlan(10, 5, 6, 7, 3, 1, 100) == null, "no-destination failure: no row");
        Check(FireReplanMemoCore.AfterPlan(1, 5, 6, 7, 3, 1, 100) == null, "planned route: no row (dropped)");
        Check(FireReplanMemoCore.AfterPlan(L, 5, 0, 7, 3, 1, 100) == null, "no Fire object (a Sim on fire): no row");
        FireReplanMemoCore.Row fr = FireReplanMemoCore.AfterPlan(L, 5, 6, 7, 3, 1, 100);
        Check(fr != null && fr.Skips == 0, "locked failure: row");
        Check(FireReplanMemoCore.Decide(fr, true, 5, 6, 7, 3, 1, 150, Age) == Reuse, "nothing changed: reuse EA's failed result");
        Check(FireReplanMemoCore.Decide(fr, false, 5, 6, 7, 3, 1, 150, Age) == Plan, "switch off: plan");
        Check(FireReplanMemoCore.Decide(null, true, 5, 6, 7, 3, 1, 150, Age) == Plan, "no row: plan");
        Check(FireReplanMemoCore.Decide(fr, true, 5, 6, 7, 3, 2, 150, Age) == Plan, "door lock / fire spread (generation moved): plan");
        Check(FireReplanMemoCore.Decide(fr, true, 5, 6, 7, 4, 1, 150, Age) == Plan, "Sim changed room: plan");
        Check(FireReplanMemoCore.Decide(fr, true, 5, 6, 8, 3, 1, 150, Age) == Plan, "Sim changed lot: plan");
        Check(FireReplanMemoCore.Decide(fr, true, 5, 9, 7, 3, 1, 150, Age) == Plan, "another nearest fire: plan");
        Check(FireReplanMemoCore.Decide(fr, true, 4, 6, 7, 3, 1, 150, Age) == Plan, "another FireSource: plan");
        Check(FireReplanMemoCore.Decide(fr, true, 5, 0, 7, 3, 1, 150, Age) == Plan, "no Fire found now: plan");
        Check(FireReplanMemoCore.Decide(fr, true, 5, 6, 7, 3, 1, 100 + Age, Age) == Plan, "too old: plan");
        Check(FireReplanMemoCore.Decide(fr, true, 5, 6, 7, 3, 1, 50, Age) == Plan, "clock went back: plan");
        fr.Skips = FireReplanMemoCore.kMaxSkips;
        Check(FireReplanMemoCore.Decide(fr, true, 5, 6, 7, 3, 1, 150, Age) == Plan, "reuse ceiling: a real plan");
        fr.Skips = 0; fr.Result = 10;
        Check(FireReplanMemoCore.Decide(fr, true, 5, 6, 7, 3, 1, 150, Age) == Plan, "row of another result: plan");

        if (sFails > 0) { Console.WriteLine("repickmemo selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("repickmemo selftest: ok");
    }
}

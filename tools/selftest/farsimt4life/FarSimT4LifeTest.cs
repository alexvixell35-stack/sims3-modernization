using System;
using System.Collections.Generic;
using Ts3Fixes;
using C = Ts3Fixes.FarSimT4Core;

// Offline self-check of FS-18 (docs/355 §8.9): the build-spacing queue (FarSimT4Core.Space), the career drift of a placeholder
// stretch (FarSimLiveCore.CareerDrift over FarSimModel.CareerDriftDay) and the docs/343 E line of a demote / restore.
// Mutation cases: a queue that ignores the gap or the TTV order, a drift that counts a day twice or leaves its bounds, and an
// E line with a wrong field order, and an inventory restore that adds a destroyed or re-homed item, each fail a check.
static class FarSimT4LifeTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static C.Cand Cand(ulong id, bool on, int dist) { C.Cand c = new C.Cand(); c.Id = id; c.OnScreen = on; c.DistCm = dist; return c; }

    static List<C.Cand> Due() { return new List<C.Cand> { Cand(9, false, 30000), Cand(4, false, 20000), Cand(7, true, 40000), Cand(2, false, 20000) }; }

    static int Main()
    {
        // spacing: one a frame, three frames apart, on screen first, then nearest, then id
        C q = new C();
        List<ulong> go = q.Space(Due(), 100);
        Check(go.Count == 1 && go[0] == 7, "on screen first");
        Check(q.Space(Due(), 101).Count == 0 && q.Space(Due(), 102).Count == 0, "mutation guard: no build inside the gap");
        go = q.Space(new List<C.Cand> { Cand(9, false, 30000), Cand(4, false, 20000), Cand(2, false, 20000) }, 103);
        Check(go.Count == 1 && go[0] == 2, "then nearest, ties by id (2 before 4)");
        Check(q.SpacedOut == 3 + 4 + 4 + 2, "every waiting candidate counted per frame: " + q.SpacedOut);
        C q2 = new C();
        q2.PerFrame = 2;
        go = q2.Space(Due(), 5);
        Check(go.Count == 2 && go[0] == 7 && go[1] == 2, "per-frame cap 2 takes the first two in TTV order");
        Check(q2.Space(new List<C.Cand>(), 9).Count == 0, "empty queue");
        // order does not depend on the input order (determinism)
        List<C.Cand> rev = Due(); rev.Reverse();
        Check(new C().Space(rev, 0)[0] == 7 && new C().Space(Due(), 0)[0] == 7, "input order does not change the pick");

        // career drift: per day -10..+10, the same answer on a rerun, the last max days only
        const ulong seed = 0x9c41d2e07b53a611UL;
        const long tpd = 1440 * 5;  // any ticks per day
        bool bounded = true, varied = false;
        for (uint day = 0; day < 200; day++)
        {
            int v = FarSimModel.CareerDriftDay(seed, 77, 3, day);
            bounded &= v >= -10 && v <= 10;
            varied |= v != FarSimModel.CareerDriftDay(seed, 77, 3, 0);
        }
        Check(bounded && varied, "per-day step inside -10..+10 and not constant");
        Check(FarSimModel.CareerDriftDay(seed, 77, 3, 5) == FarSimModel.CareerDriftDay(seed, 77, 3, 5), "deterministic");
        int days;
        long since = 10 * tpd + 100;
        int sum = FarSimLiveCore.CareerDrift(seed, 77, 3, since, 13 * tpd + 5, tpd, 14, out days);
        int want = 0;
        for (uint d = 11; d <= 13; d++) want += FarSimModel.CareerDriftDay(seed, 77, 3, d);
        Check(days == 3 && sum == want, "three midnights (days 11..13), each once: " + days + " / " + sum + " vs " + want);
        Check(FarSimLiveCore.CareerDrift(seed, 77, 3, since, 10 * tpd + 900, tpd, 14, out days) == 0 && days == 0, "no midnight: no drift");
        FarSimLiveCore.CareerDrift(seed, 77, 3, 0, 40 * tpd, tpd, 14, out days);
        Check(days == 14, "capped at DriftDaysMax");
        int a = FarSimLiveCore.CareerDrift(seed, 77, 3, since, 12 * tpd, tpd, 14, out days);
        int b = FarSimLiveCore.CareerDrift(seed, 77, 3, 12 * tpd + 1, 13 * tpd + 5, tpd, 14, out days);
        Check(a + b == want, "mutation guard: two stretches split at a restore count each midnight once");
        Check(FarSimModel.CareerDriftDay(seed, 78, 3, 5) != FarSimModel.CareerDriftDay(seed, 77, 3, 5) || FarSimModel.CareerDriftDay(seed, 78, 3, 6) != FarSimModel.CareerDriftDay(seed, 77, 3, 6), "per-Sim seed");

        // docs/343 E lines: ids and ticks as decimal strings, fields in order, lot optional
        Check(C.ELine(1834100, 7215113988226514UL, 40, "FarHome", "T4", "far", 12345) == "{\"t\":\"E\",\"ticks\":\"1834100\",\"id\":\"7215113988226514\",\"ti\":40,\"from\":\"FarHome\",\"to\":\"T4\",\"why\":\"far\",\"lot\":\"12345\"}", "demote line");
        Check(C.ELine(5, 9, 41, "T4", "Live", C.kKWhy[C.KNear], 0) == "{\"t\":\"E\",\"ticks\":\"5\",\"id\":\"9\",\"ti\":41,\"from\":\"T4\",\"to\":\"Live\",\"why\":\"near\"}", "restore line, no lot");
        Check(C.kKWhy.Length == C.kK, "a why name per wake kind");

        // held inventory restore (InvPlace): the Sim first, then the family inventory; a destroyed or re-homed item is never added
        int simN = 0, famN = 0;
        C.AddFn simOk = delegate { simN++; return true; }, simNo = delegate { simN++; return false; };
        C.AddFn famOk = delegate { famN++; return true; }, famNo = delegate { famN++; return false; };
        Check(C.InvPlace(true, false, simOk, famOk) == C.IBack && simN == 1 && famN == 0, "back to the Sim, family untouched");
        Check(C.InvPlace(true, false, simNo, famOk) == C.IFamily && famN == 1, "Sim refuses: family inventory");
        Check(C.InvPlace(true, false, null, famOk) == C.IFamily && famN == 2, "no Sim (failed rebuild): family inventory");
        Check(C.InvPlace(true, false, null, null) == C.ILost && C.InvPlace(true, false, simNo, famNo) == C.ILost, "fits nowhere: lost");
        simN = 0; famN = 0;
        Check(C.InvPlace(false, false, simOk, famOk) == C.IGone && simN + famN == 0, "mutation guard: a destroyed item is not added");
        Check(C.InvPlace(true, true, simOk, famOk) == C.ITaken && simN + famN == 0, "mutation guard: an item in another inventory is not added twice");

        // fresh startup items (2026-12-04, bp-fs18-life: 7 items for 6 held): destroyed first only on a Sim our own rebuild made
        Check(C.ClearFresh(true, false, true), "our rebuild of an NPC: EA's startup grants go before the held items return");
        Check(!C.ClearFresh(true, true, true), "mutation guard: a household or unknown-scope Sim keeps every item it has");
        Check(!C.ClearFresh(false, false, true), "mutation guard: a Sim another path built (P4) keeps every item it has");
        Check(!C.ClearFresh(true, false, false), "no inventory: nothing to clear");
        var heldIds = new Dictionary<ulong, bool> { { 7, true }, { 9, true } };
        var keep = new List<ulong>();
        Check(C.SplitFresh(new List<ulong> { 5, 7 }, heldIds, keep) == 1 && keep.Count == 1 && keep[0] == 7,
            "fresh clear: a held item already back in the inventory is kept, the phone goes");
        keep.Clear();
        Check(C.SplitFresh(new List<ulong> { 5 }, heldIds, keep) == 1 && keep.Count == 0, "fresh clear: only fresh grants");
        keep.Clear();
        Check(C.SplitFresh(new List<ulong> { 7 }, null, keep) == 1 && keep.Count == 0, "no held list: everything is fresh");
        keep.Clear();
        Check(C.SplitFresh(new List<ulong> { 7 }, heldIds, keep) == 0, "mutation guard: the held car counted fresh (destroyed by the clear)");

        // one restore's tally, and the life check of one Sim (the same run: 8 placeholders rebuilt, 5 drifts, 1 of the armed Sim)
        C.Tally t = new C.Tally();
        foreach (int r in new int[] { C.IBack, C.IBack, C.IFamily, C.ITaken, C.IGone, C.ILost }) t.Count(r);
        Check(t.Back == 2 && t.Family == 1 && t.Taken == 1 && t.Lost == 2 && t.Gone == 1, "tally: gone and fits-nowhere are both lost, taken is not");
        C.Tally one = new C.Tally();
        for (int i = 0; i < 6; i++) one.Count(C.IBack);
        one.Drifts = 1;
        Check(C.LifeOk(one, 3, 0), "6 back, own drift once: as expected, whatever the other Sims' drifts are");
        C.Tally all = one; all.Drifts = 5;
        Check(!C.LifeOk(all, 3, 0), "mutation guard: the all-Sims drift count (5) read as this Sim's fails");
        C.Tally none = one; none.Drifts = 0;
        Check(!C.LifeOk(none, 3, 0) && C.LifeOk(none, 0, 0) && !C.LifeOk(one, 0, 0), "drift once when the model gives one, none when it gives none");
        C.Tally lost = one; lost.Count(C.ILost);
        Check(!C.LifeOk(lost, 3, 0) && !C.LifeOk(one, 3, 2), "mutation guard: a lost item fails, this Sim's or any other Sim's");

        // reserved vehicle (2026-12-05, bp-fs18-life: two held cars destroyed): back on the rebuilt Sim only when it is safe
        Check(C.CarBack(true, true, false), "the reservation returns to the rebuilt Sim");
        Check(!C.CarBack(false, true, false), "mutation guard: no reservation before, none after");
        Check(!C.CarBack(true, false, false), "mutation guard: a destroyed vehicle is never reserved again");
        Check(!C.CarBack(true, true, true), "mutation guard: a Sim that reserved another vehicle keeps it");

        Console.WriteLine(fails == 0 ? "farsimt4life selftest: all checks passed" : "farsimt4life selftest: " + fails + " check(s) FAILED");
        return fails == 0 ? 0 : 1;
    }
}

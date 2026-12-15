// Offline self-check of FS-9 (mods/ts3fixes/src/FarSimLiveCore.cs with FarSimModel.cs; docs/340 §6.3, docs/345 §4.2,
// §6.4): (1) the observation queue collapses duplicates, keeps its cap, counts drops and drains in id order whatever the
// hook order; (2) drift days: random pairs with far stretches and restores, the pair applied at the first restore and then
// removed from the other side's snapshot: no midnight is ever counted twice for a pair, at most DriftDaysMax per apply;
// (3) KeepState keeps the state and is the largest such step toward 0; (4) PairDrift is symmetric in (a, b), within the
// stretch cap and the same on a second run. Mutation cases: the shadow's inclusive first day (day(from), FsDriftCompare)
// must double count some midnight in (2); an unclamped step must cross a threshold in (3).
using System;
using System.Collections.Generic;
using Ts3Fixes;
using C = Ts3Fixes.FarSimLiveCore;

static class FarSimLiveTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    const long Tpd = 1440 * 25;  // ticks per day of the test (any positive value)

    static int Days(long farA, long farB, long now, int max, bool mutant, out int day0)
    {
        if (!mutant) return C.DriftDays(farA, farB, now, Tpd, max, out day0);
        long from = farA > farB ? farA : farB;  // the shadow's rule: the go-far day counts too
        day0 = (int)(from / Tpd);
        int day1 = (int)(now / Tpd);
        if (day1 - day0 + 1 > max) day0 = day1 - max + 1;
        return day1 >= day0 ? day1 - day0 + 1 : 0;
    }

    // One pair, both sides going far and live at random; returns the midnights counted twice.
    static int PairRun(int seed, bool mutant, int max, out int applies)
    {
        Random rnd = new Random(seed);
        long t = rnd.Next(0, (int)Tpd);
        long[] farSince = { -1, -1 };
        bool[] hasPair = { false, false };
        Dictionary<int, int> counted = new Dictionary<int, int>();
        int twice = 0;
        applies = 0;
        for (int step = 0; step < 400; step++)
        {
            t += rnd.Next(1, (int)(Tpd / 3));
            int s = rnd.Next(2), o = 1 - s;
            if (farSince[s] < 0) { farSince[s] = t; hasPair[s] = true; continue; }  // go-far: a fresh snapshot holds the pair
            // restore of side s: applied when the other side is far and s still holds the pair
            if (farSince[o] >= 0 && hasPair[s])
            {
                int day0, n = Days(farSince[s], farSince[o], t, max, mutant, out day0);
                Check(n <= max, "seed " + seed + ": " + n + " days above the cap " + max);
                for (int d = day0; d < day0 + n; d++) { int c; counted.TryGetValue(d, out c); if (c > 0) twice++; counted[d] = c + 1; }
                if (n > 0) applies++;
                hasPair[o] = false;  // the pair leaves the other side's snapshot
            }
            farSince[s] = -1; hasPair[s] = false;
        }
        return twice;
    }

    static int Main()
    {
        // (1) observation queue
        {
            C.Seen q = new C.Seen(4);
            Check(q.Add(30) && q.Add(10) && !q.Add(30) && q.Add(20), "adds and a duplicate");
            Check(q.Add(5) && !q.Add(6) && q.Dropped == 1 && q.Count == 4, "cap 4: the fifth new id is dropped and counted");
            List<ulong> l = q.Take();
            Check(l.Count == 4 && l[0] == 5 && l[1] == 10 && l[2] == 20 && l[3] == 30 && q.Count == 0, "drained in id order, then empty");
            C.Seen a = new C.Seen(64), b = new C.Seen(64);
            for (ulong i = 1; i <= 40; i++) { a.Add(i * 7919 % 101); b.Add((41 - i) * 7919 % 101); }
            Check(string.Join(",", Array.ConvertAll(a.Take().ToArray(), x => x.ToString())) == string.Join(",", Array.ConvertAll(b.Take().ToArray(), x => x.ToString())), "same ids in another hook order drain the same");
        }

        // (2) drift days: fixed cases, then random pairs; the mutant double counts
        {
            int day0;
            Check(C.DriftDays(Tpd * 3 + 5, Tpd * 2, Tpd * 3 + 9, Tpd, 14, out day0) == 0, "same day, no midnight: 0 days");
            Check(C.DriftDays(Tpd * 2 + 5, Tpd * 2, Tpd * 3 + 1, Tpd, 14, out day0) == 1 && day0 == 3, "one midnight: 1 day (boundary day1 >= day0)");
            Check(C.DriftDays(0, 0, Tpd * 20, Tpd, 14, out day0) == 14 && day0 == 7, "more midnights than max: the last max");
            Check(C.DriftDays(Tpd * 3 + 5, Tpd * 2, Tpd * 5 + 1, Tpd, 14, out day0) == 2 && day0 == 4, "midnights of day 4 and 5");
            Check(C.DriftDays(0, 0, Tpd * 40, Tpd, 14, out day0) == 14 && day0 == 27, "capped to the last 14 days");
            int twice = 0, mtwice = 0, applies = 0, a;
            for (int seed = 1; seed <= 300; seed++)
            {
                twice += PairRun(seed, false, 14, out a); applies += a;
                mtwice += PairRun(seed, true, 14, out a);
            }
            Check(twice == 0, twice + " midnights counted twice");
            Check(applies > 100, "only " + applies + " applies in 300 runs (the run tests nothing)");
            Check(mtwice > 0, "mutation case: the inclusive first day counted no midnight twice (the check would not catch it)");
        }

        // (3) KeepState against thresholds at -20, 0, 35, 60 (a state per band)
        int[] th = { -20, 0, 35, 60 };
        Func<float, int> band = v => { int b = 0; while (b < th.Length && v >= th[b]) b++; return b; };
        int crossMutant = 0;
        Random r3 = new Random(7);
        for (int i = 0; i < 2000; i++)
        {
            float cur = r3.Next(-100, 101);
            int delta = r3.Next(-15, 16), s0 = band(cur);
            int step = C.KeepState(delta, d => band(cur + d) == s0);
            Check(band(cur + step) == s0, "keep: state changed at " + cur + " + " + step);
            Check(Math.Abs(step) <= Math.Abs(delta) && (step == 0 || Math.Sign(step) == Math.Sign(delta)), "keep: step " + step + " not toward 0 from " + delta);
            if (step != delta) Check(band(cur + step + Math.Sign(delta)) != s0, "keep: not the largest step at " + cur + " + " + delta);
            if (band(cur + delta) != s0) crossMutant++;  // what an unclamped write would do
        }
        Check(crossMutant > 0, "mutation case: no unclamped step crossed a threshold (the check would not catch it)");

        // (4) PairDrift: symmetric, capped, repeatable
        for (int i = 0; i < 300; i++)
        {
            ulong ws = (ulong)(i * 2654435761L), a = (ulong)(1000 + i), b = (ulong)(5000 - i * 3);
            C.SharedFn sh = d => (d * 7 + i) % 4;
            int m1 = C.PairDrift(ws, a, b, 3, 10, 1 + i % 14, i % 2 == 0 ? 20 : -20, 15, sh);
            int m2 = C.PairDrift(ws, b, a, 3, 10, 1 + i % 14, i % 2 == 0 ? 20 : -20, 15, sh);
            Check(m1 == m2, "pair drift not symmetric: " + m1 + " vs " + m2);
            Check(m1 >= -15 && m1 <= 15, "pair drift " + m1 + " above the stretch cap");
            Check(m1 == C.PairDrift(ws, a, b, 3, 10, 1 + i % 14, i % 2 == 0 ? 20 : -20, 15, sh), "pair drift differs on a second run");
            int want = 0;   // reference: the per-day model drift summed under the stretch cap, days [10, 10 + n)
            for (int d = 10; d < 10 + 1 + i % 14; d++) want += FarSimModel.CapStretch(want, FarSimModel.RelDriftDay(ws, a, b, 3, (uint)d, sh(d), i % 2 == 0 ? 20 : -20), 15);
            Check(m1 == want, "pair drift equals the per-day reference: " + m1 + " vs " + want);
            Check(C.PairDrift(ws, a, b, 3, 10, 0, 20, 15, sh) == 0, "no day: no drift");
        }

        Console.WriteLine(fails == 0 ? "farsimlive selftest: PASS" : "farsimlive selftest: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}

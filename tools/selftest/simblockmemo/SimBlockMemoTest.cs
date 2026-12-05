using System;
using Ts3Fixes;

// Offline checks of SimBlockMemoCore (simblockmemo) and SimDetourCore (simdetour), docs/977.
static class SimBlockMemoTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // a stand-and-wait of the game: one replan per cycle of 3.7 sim-min for 50 sim-min, the scene still until `moveAt`
    // (cycle index) and moving every cycle after it. Returns the real plans run.
    static int Wait(bool memoOn, int moveAt, int maxSkips, out int answered)
    {
        object route = new object();
        SimBlockMemoCore.Entry e = null;
        answered = 0;
        int real = 0;
        long scene = 1234;
        float lastReal = 0f;
        for (int cycle = 0; cycle * 3.7f < 50f; cycle++)
        {
            float now = cycle * 3.7f;
            if (cycle >= moveAt) scene += 7;
            int d = SimBlockMemoCore.Decide(e, route, true, e != null, 3, 99UL, scene, 5L, false, now - lastReal, maxSkips, 15f);
            if (memoOn && d == SimBlockMemoCore.kAnswer) { e.Skips++; answered++; continue; }
            real++;
            lastReal = now;
            e = SimBlockMemoCore.Note(e, route, true, true, 3, 99UL, scene, 5L, 0u, 40);
        }
        return real;
    }

    static int Main()
    {
        // ---- simblockmemo ----
        int ans;
        int ea = Wait(false, 1000, 2, out ans);
        Check(ea == 14 && ans == 0, "EA: 14 replans in a 50 sim-min wait (" + ea + ")");
        int memo = Wait(true, 1000, 2, out ans);
        Check(memo == 5 && ans == 9, "memo, still scene: a real plan every third cycle (" + memo + " real, " + ans + " answered)");
        memo = Wait(true, 0, 2, out ans);
        Check(memo == 14 && ans == 0, "memo, scene moving every cycle: every replan is real");
        memo = Wait(true, 1000, 0, out ans);
        Check(memo == 14 && ans == 0, "max skips 0: the memo never answers");
        memo = Wait(true, 4, 2, out ans);
        Check(memo == 12 && ans == 2, "memo, scene moves from cycle 4: answers stop at once (" + memo + ")");

        object r = new object(), r2 = new object();
        SimBlockMemoCore.Entry en = SimBlockMemoCore.Note(null, r, true, true, 3, 5UL, 77, 9L, 0u, 12);
        Check(en != null && en.Skips == 0 && en.Ms == 12, "a people-blocked failure is remembered");
        Check(SimBlockMemoCore.Note(null, r, false, true, 3, 5UL, 77, 9L, 0u, 12).People == false, "a plan without people is remembered for replanmemo");
        Check(SimBlockMemoCore.Note(en, r, true, false, 3, 5UL, 77, 9L, 0u, 12) == null, "a success forgets");
        en = SimBlockMemoCore.Note(null, r, true, true, 3, 5UL, 77, 9L, 0u, 12);
        Check(SimBlockMemoCore.Decide(en, r, true, true, 3, 5UL, 77, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kAnswer, "same ask, same scene: answer");
        Check(SimBlockMemoCore.Decide(en, r2, true, true, 3, 5UL, 77, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kNo, "another route object: plan");
        Check(SimBlockMemoCore.Decide(en, r, false, true, 3, 5UL, 77, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kNo, "people option differs from the memo: plan");
        Check(SimBlockMemoCore.Decide(en, r, true, false, 3, 5UL, 77, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kNo, "the route holds a success now: plan");
        Check(SimBlockMemoCore.Decide(en, r, true, true, 4, 5UL, 77, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kNo, "another result type on the route: plan");
        Check(SimBlockMemoCore.Decide(en, r, true, true, 3, 6UL, 77, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kNo, "another blocker: plan");
        Check(SimBlockMemoCore.Decide(en, r, true, true, 3, 5UL, 78, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kChanged, "scene moved: plan");
        Check(SimBlockMemoCore.Decide(en, r, true, true, 3, 5UL, 77, 9L, false, 16f, 2, 15f) == SimBlockMemoCore.kOld, "too old: plan");
        Check(SimBlockMemoCore.Decide(en, r, true, true, 3, 5UL, 77, 9L, false, -1f, 2, 15f) == SimBlockMemoCore.kOld, "clock went back: plan");
        Check(SimBlockMemoCore.Decide(en, r, true, true, 3, 5UL, 77, 9L, false, float.NaN, 2, 15f) == SimBlockMemoCore.kOld, "no time known: plan");
        Check(SimBlockMemoCore.Decide(null, r, true, true, 3, 5UL, 77, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kNo, "no memo: plan");
        en.Skips = 2;
        Check(SimBlockMemoCore.Decide(en, r, true, true, 3, 5UL, 77, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kCapped, "cap reached: plan");

        // scene hash: order-free sum, a still Sim keeps its cell, a step of 6 cm or more is seen
        long a = SimBlockMemoCore.Mix(10UL, 1.01f, 0f, 2.01f), b = SimBlockMemoCore.Mix(11UL, 3f, 0f, 4f);
        Check(unchecked(a + b) == unchecked(b + a), "hash is order-free");
        Check(SimBlockMemoCore.Mix(10UL, 1.01f, 0f, 2.01f) == a, "a still Sim hashes the same");
        Check(SimBlockMemoCore.Mix(10UL, 1.07f, 0f, 2.01f) != a, "a 6 cm step changes the hash");
        Check(SimBlockMemoCore.Mix(12UL, 1.01f, 0f, 2.01f) != a, "another Sim on the same spot changes the hash");
        Check(SimBlockMemoCore.Cell(float.NaN) == long.MinValue, "NaN position has its own cell");
        Random rnd = new Random(977);
        int collisions = 0;
        for (int i = 0; i < 20000; i++)
        {
            ulong id = (ulong)rnd.Next(1, 1000);
            float x = (float)rnd.NextDouble() * 100f, z = (float)rnd.NextDouble() * 100f;
            if (SimBlockMemoCore.Mix(id, x, 0f, z) == SimBlockMemoCore.Mix(id, x + 0.2f, 0f, z)) collisions++;
        }
        Check(collisions == 0, "a 20 cm step never hashes the same (" + collisions + ")");

        // ---- replanmemo: the route signature, the kind and the world change log ----
        en = SimBlockMemoCore.Note(null, r, false, true, 2, 0UL, 77, 9L, 0u, 30);
        Check(SimBlockMemoCore.Decide(en, r, false, true, 2, 0UL, 77, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kAnswer, "replanmemo: no blocker, nothing changed: answer");
        Check(SimBlockMemoCore.Decide(en, r, true, true, 2, 0UL, 77, 9L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kNo, "replanmemo entry never answers a people-blocked ask");
        Check(SimBlockMemoCore.Decide(en, r, false, true, 2, 0UL, 77, 10L, false, 3.7f, 2, 15f) == SimBlockMemoCore.kChanged, "route signature changed (option, destination, ignore list): plan");
        Check(SimBlockMemoCore.Decide(en, r, false, true, 2, 0UL, 77, 9L, true, 3.7f, 2, 15f) == SimBlockMemoCore.kWorld, "world change near: plan");
        Check(SimBlockMemoCore.Step(SimBlockMemoCore.Step(17, 1), 2) != SimBlockMemoCore.Step(SimBlockMemoCore.Step(17, 2), 1), "signature is ordered");

        SimBlockMemoCore.Changes ch = new SimBlockMemoCore.Changes();
        uint since = ch.Epoch;
        Check(!ch.Near(since, 0f, 0f, true, 10f, 0f, 6f), "no change: nothing near");
        ch.At(20f, 20f);
        Check(!ch.Near(since, 0f, 0f, true, 10f, 0f, 6f), "a change 20 m away: not near");
        ch.At(14f, 0f);
        Check(ch.Near(since, 0f, 0f, true, 10f, 0f, 6f), "a change 4 m from the goal: near");
        Check(!ch.Near(since, 0f, 0f, false, 10f, 0f, 6f), "no goal: only the walker counts");
        since = ch.Epoch;
        ch.At(5f, 0f);
        Check(ch.Near(since, 0f, 0f, false, 0f, 0f, 6f), "a change 5 m from the walker: near");
        since = ch.Epoch;
        ch.Anywhere();
        Check(ch.Near(since, 100f, 100f, false, 0f, 0f, 6f), "build/buy or a lot-wide door rule: near everybody");
        since = ch.Epoch;
        ch.At(float.NaN, 0f);
        Check(ch.Near(since, 100f, 100f, false, 0f, 0f, 6f), "a change with no place: anywhere");
        since = ch.Epoch;
        for (int i = 0; i < SimBlockMemoCore.Changes.kRing; i++) ch.At(500f, 500f);
        Check(ch.Near(since, 0f, 0f, false, 0f, 0f, 6f), "more changes than the ring holds: plan");
        since = ch.Epoch;
        for (int i = 0; i < SimBlockMemoCore.Changes.kRing - 1; i++) ch.At(500f, 500f);
        Check(!ch.Near(since, 0f, 0f, false, 0f, 0f, 6f), "a full ring of far changes: not near");
        // a door 3 m from the walker unlocks while a no-path route waits: the next ask plans
        SimBlockMemoCore.Changes ch2 = new SimBlockMemoCore.Changes();
        en = SimBlockMemoCore.Note(null, r, false, true, 2, 0UL, 77, 9L, ch2.Epoch, 30);
        ch2.At(3f, 0f);
        bool near = ch2.Near(en.Epoch, 0f, 0f, true, 8f, 0f, SimBlockMemoCore.kSceneRadiusM);
        Check(SimBlockMemoCore.Decide(en, r, false, true, 2, 0UL, 77, 9L, near, 3.7f, 2, 15f) == SimBlockMemoCore.kWorld, "door unlocked near the walker: real plan");

        // ---- simdetour ----
        Check(!SimDetourCore.IsLong(5f, 7f, 2f, 8f), "a 2 m side-step is no long detour");
        Check(!SimDetourCore.IsLong(10f, 19f, 2f, 8f), "+9 m but under twice the route: kept as the game chose");
        Check(SimDetourCore.IsLong(6f, 22f, 2f, 8f), "6 m route, 22 m detour: long");
        Check(!SimDetourCore.IsLong(2f, 9f, 2f, 8f), "+7 m: short of the extra metres");
        Check(!SimDetourCore.IsLong(float.NaN, 30f, 2f, 8f) && !SimDetourCore.IsLong(0f, 30f, 2f, 8f), "no known route length: no hold");
        Check(SimDetourCore.SameRoute(6f, 6.4f) && SimDetourCore.SameRoute(6f, 7.1f) && !SimDetourCore.SameRoute(6f, 8f), "the kept route is the one the Sim was on");
        Check(SimDetourCore.MayHold(1, 0, 0) && !SimDetourCore.MayHold(0, 0, 0) && !SimDetourCore.MayHold(1, 1, 0) && !SimDetourCore.MayHold(2, 0, 1),
            "hold only for Sims alone, none at the route's end");
        Check(SimDetourCore.Held(true, false, 1, 0, 0f, 2.5f) == SimDetourCore.kExitEa, "push or cancel first");
        Check(SimDetourCore.Held(true, true, 0, 1, 9f, 2.5f) == SimDetourCore.kExitEa, "push or cancel beats everything");
        Check(SimDetourCore.Held(false, true, 1, 0, 0f, 2.5f) == SimDetourCore.kClear, "already ignoring obstacles: walk on");
        Check(SimDetourCore.Held(false, false, 1, 1, 9f, 2.5f) == SimDetourCore.kDrop, "an object in the way: back to the game, never through it");
        Check(SimDetourCore.Held(false, false, 0, 0, 0f, 2.5f) == SimDetourCore.kClear, "way clear: walk on");
        Check(SimDetourCore.Held(false, false, 2, 0, 1f, 2.5f) == SimDetourCore.kWait, "inside the grace: wait and push");
        Check(SimDetourCore.Held(false, false, 2, 0, 2.5f, 2.5f) == SimDetourCore.kGrace, "grace over: walk through the Sims");
        Check(SimDetourCore.Held(false, false, 2, 0, float.NaN, 2.5f) == SimDetourCore.kGrace, "unknown stood time: no endless hold");
        // a held wait ends within one cycle after the grace: cycles of 3.7 sim-min, Sims never move
        int cycles = 0;
        for (float t = 0f; ; t += 3.7f) { cycles++; if (SimDetourCore.Held(false, false, 1, 0, t, 2.5f) != SimDetourCore.kWait) break; if (cycles > 20) break; }
        Check(cycles == 2, "a hold lasts one wait cycle when nobody moves (" + cycles + ")");

        Console.WriteLine(sFail == 0 ? "simblockmemo/simdetour selftest: " + sRun + " checks PASS" : "simblockmemo/simdetour selftest: " + sFail + " of " + sRun + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}

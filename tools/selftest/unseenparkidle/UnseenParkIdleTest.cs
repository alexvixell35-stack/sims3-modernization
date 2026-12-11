using System;
using System.Collections.Generic;
using Ts3Fixes;
using C = Ts3Fixes.UnseenParkIdleCore;

// Offline checks of UnseenParkIdleCore (unseenparkidle, docs/897).
static class UnseenParkIdleTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // an idle unseen low-LOD NPC asking at minute now, tick t
    static C.Poll Unseen(float now, long t)
    {
        C.Poll p = new C.Poll();
        p.Why = 0; p.NowMin = now; p.Tick = t;
        return p;
    }
    static C.Rec Rec(float start, float until, long tick)
    {
        C.Rec r = new C.Rec();
        r.StartMin = start; r.UntilMin = until; r.LastTick = tick;
        return r;
    }

    static int Main()
    {
        // --- no record
        C.Poll p = Unseen(100f, 1000);
        Check(C.Step(null, p) == C.kAdmit, "an unseen low-LOD NPC with no record goes to admission");
        p.Player = true; Check(C.Step(null, p) == C.kThroughPlayer, "a household Sim is never admitted");
        p = Unseen(100f, 1000); p.Why = 3; Check(C.Step(null, p) == C.kThroughPlayer, "why household is never admitted");
        foreach (int w in new[] { -1, 1, 2 }) { p = Unseen(100f, 1000); p.Why = w; Check(C.Step(null, p) == C.kThroughPlayer, "unknown scope " + w + " is never admitted"); }
        foreach (int w in new[] { 4, 5, 6, 7, 8 }) { p = Unseen(100f, 1000); p.Why = w; Check(C.Step(null, p) == C.kThroughSeen, "a seen NPC (" + w + ") goes through"); }
        p = Unseen(100f, 1000); p.HighLod = true; Check(C.Step(null, p) == C.kThroughSeen, "a high-LOD Sim goes through");
        p = Unseen(100f, 1000); p.Exempt = true; Check(C.Step(null, p) == C.kThroughExempt, "an exempt Sim goes through");

        // --- admission
        Check(C.Admit(true, true, 30f) == C.kStart, "plain Sim, needs fine: a park starts");
        Check(C.Admit(false, true, 30f) == C.kThroughExempt, "not plain: no park");
        Check(C.Admit(true, false, 30f) == C.kThroughNeeds, "needs low: no park");
        Check(C.Admit(true, true, 0f) == C.kThroughExempt, "length 0: no park");
        Check(C.Admit(true, true, 0.5f) == C.kThroughExempt, "length under the floor: no park");

        // --- live record
        C.Rec r = Rec(100f, 140f, 1000);
        Check(C.Step(r, Unseen(110f, 1002)) == C.kHold, "inside the park: held");
        Check(C.Step(r, Unseen(139.9f, 1002)) == C.kHold, "just before the end: held");
        Check(C.Step(r, Unseen(140f, 1002)) == C.kWakeTimed, "at the end: woken");
        Check(C.Step(r, Unseen(99f, 1002)) == C.kWakeTimed, "a clock behind the start ends the park");
        p = Unseen(110f, 1002); p.Why = 5; Check(C.Step(r, p) == C.kWakeSeen, "on screen: woken at once");
        p = Unseen(110f, 1002); p.Why = 6; Check(C.Step(r, p) == C.kWakeSeen, "near viewers: woken at once");
        p = Unseen(110f, 1002); p.Why = 8; Check(C.Step(r, p) == C.kWakeSeen, "talking to a seen Sim: woken at once");
        p = Unseen(110f, 1002); p.Why = 4; Check(C.Step(r, p) == C.kWakeLot, "lot seen: woken at once");
        p = Unseen(110f, 1002); p.HighLod = true; Check(C.Step(r, p) == C.kWakeLod, "high LOD: woken");
        p = Unseen(110f, 1002); p.Exempt = true; Check(C.Step(r, p) == C.kWakeExempt, "newly in a situation: woken");
        p = Unseen(110f, 1002); p.Player = true; Check(C.Step(r, p) == C.kWakeLeak, "a household Sim with a record is let go and counted");
        p = Unseen(110f, 1002); p.Why = -1; Check(C.Step(r, p) == C.kWakeLeak, "a failed check with a record is let go");
        Check(C.Step(r, Unseen(110f, 1000 + C.kPollGapTicks)) == C.kHold, "a gap at the limit is still the same park");
        Check(C.Step(r, Unseen(110f, 1001 + C.kPollGapTicks)) == C.kWakeBusy, "a longer gap: the Sim was busy, the ask goes through");
        Check(C.Step(r, Unseen(110f, 999)) == C.kWakeBusy, "a tick behind the record: stale");
        p = Unseen(110f, 5000); p.Player = true; Check(C.Step(r, p) == C.kWakeLeak, "household wins over stale");

        // --- which verdicts keep the request
        for (int v = C.kThroughPlayer; v <= C.kWakeLeak; v++) Check(C.Holds(v) == (v == C.kHold || v == C.kStart), "only hold and start keep a request: " + v);

        // --- counters: every verdict but player / seen / admit has one slot, all inside the reserved run, no two verdict groups share
        Check(C.kSlot == 6988 && C.kSlots == 12, "reserved run 6988-6999");
        Check(C.CounterOf(C.kThroughPlayer) == -1 && C.CounterOf(C.kThroughSeen) == -1 && C.CounterOf(C.kAdmit) == -1, "EA's own path is not counted");
        Check(C.CounterOf(C.kStart) == C.kCStarted && C.CounterOf(C.kHold) == C.kCHoldPolls && C.CounterOf(C.kWakeTimed) == C.kCWakeTimed
            && C.CounterOf(C.kWakeSeen) == C.kCWakeSeen && C.CounterOf(C.kWakeLot) == C.kCWakeLot && C.CounterOf(C.kWakeBusy) == C.kCWakeBusy
            && C.CounterOf(C.kWakeLod) == C.kCWakeLodExempt && C.CounterOf(C.kWakeExempt) == C.kCWakeLodExempt && C.CounterOf(C.kWakeLeak) == C.kCHouseholdLeak
            && C.CounterOf(C.kThroughExempt) == C.kCNotExempt && C.CounterOf(C.kThroughNeeds) == C.kCNotNeeds, "verdict -> counter");
        int[] offs = { C.kCStarted, C.kCHoldPolls, C.kCWakeTimed, C.kCWakeSeen, C.kCWakeLot, C.kCWakeBusy, C.kCWakeLodExempt, C.kCNotExempt, C.kCNotNeeds, C.kCHeldMinutes, C.kCHouseholdLeak, C.kCErrors };
        bool[] seen = new bool[C.kSlots]; bool distinct = offs.Length == C.kSlots;
        foreach (int o in offs) { if (o < 0 || o >= C.kSlots || seen[o]) distinct = false; else seen[o] = true; }
        Check(distinct, "12 distinct counter offsets inside the run");

        // --- length
        float lo = float.MaxValue, hi = 0f; bool inRange = true;
        for (ulong id = 1; id <= 4000; id++)
        {
            float len = C.Length(id * 7919UL, id % 1440, 30f, 60f);
            if (len < 30f || len > 60f) inRange = false;
            lo = Math.Min(lo, len); hi = Math.Max(hi, len);
        }
        Check(inRange, "every length inside 30-60");
        Check(lo < 31f && hi > 59f, "lengths use the whole range");
        Check(C.Length(5, 10f, 30f, 60f) == C.Length(5, 10f, 30f, 60f), "length is stable for a Sim and start");
        Check(C.Length(5, 10f, 45f, 45f) == 45f && C.Length(5, 10f, 45f, 30f) == 45f, "max at or under min: min");
        Check(C.Length(5, 10f, 0f, 60f) == 0f && C.Length(5, 10f, -1f, 60f) == 0f && C.Length(5, 10f, 0.5f, 60f) == 0f, "min under the floor: no park");
        Check(C.Length(5, 10f, 90f, 500f) == 60f, "both over the cap: the cap");
        bool capped = true; for (ulong id = 1; id <= 500; id++) if (C.Length(id, 3f, 30f, 500f) > C.kLenCapMin) capped = false;
        Check(capped, "no length over 60 whatever the tunable");
        Check(C.Length(5, 10f, float.NaN, 60f) == 0f, "NaN: no park");
        Check(C.kLenCapMin == 60f && C.kLenFloorMin == 1f && C.kPollGapTicks == 40 && C.kMotiveFloor == -50f && C.kMaxSims == 1024, "constants");

        // --- motives
        Check(C.MotivesOk(new[] { 0f, 10f, -50f, 100f }, C.kMotiveFloor), "at the floor: fine");
        Check(!C.MotivesOk(new[] { 0f, 10f, -50.5f, 100f }, C.kMotiveFloor), "one under the floor: not parked");
        Check(!C.MotivesOk(new[] { float.NaN }, C.kMotiveFloor), "NaN: not parked");
        Check(C.MotivesOk(new float[0], C.kMotiveFloor), "no motives listed: fine");

        // --- held minutes
        Check(C.HeldMinutes(Rec(100f, 140f, 0), 125.7f, C.kWakeSeen) == 25, "seen at 25.7: 25 minutes");
        Check(C.HeldMinutes(Rec(100f, 140f, 0), 141f, C.kWakeTimed) == 40, "timed: the park's length, not the late ask");
        Check(C.HeldMinutes(Rec(100f, 140f, 0), 300f, C.kWakeBusy) == 0, "busy: nothing counted");
        Check(C.HeldMinutes(Rec(100f, 140f, 0), 90f, C.kWakeTimed) == 0, "clock behind: nothing counted");

        // --- scope helpers
        Check(C.PlayerScope(true, 0) && C.PlayerScope(false, 3) && C.PlayerScope(false, -1) && C.PlayerScope(false, 1) && C.PlayerScope(false, 2), "household / unknown scope");
        Check(!C.PlayerScope(false, 0) && !C.PlayerScope(false, 4) && !C.PlayerScope(false, 8), "NPC scope");

        // --- simulation: 200 idle unseen NPCs asking every 2 ticks for 600 sim-minutes (37.5 ticks a minute)
        Dictionary<ulong, C.Rec> table = new Dictionary<ulong, C.Rec>();
        int searches = 0, parks = 0; float longest = 0f; bool everPlayerHeld = false, throughAfterWake = true;
        float[] lastSearch = new float[200];
        long[] busyUntil = new long[200];
        for (long tick = 0; tick < 22500; tick += 2)
        {
            float now = 1000f + tick / 37.5f;
            for (int i = 0; i < 200; i++)
            {
                if (tick < busyUntil[i]) continue;  // in the queue or running a pick
                ulong id = (ulong)(i + 1) * 104729UL;
                C.Rec rec; table.TryGetValue(id, out rec);
                C.Poll q = Unseen(now, tick);
                q.Player = i < 8;  // 8 household Sims ask too
                int v = C.Step(rec, q);
                if (v == C.kAdmit)
                {
                    v = C.Admit(true, true, C.Length(id, now, 30f, 60f));
                    if (v == C.kStart) { rec = Rec(now, now + C.Length(id, now, 30f, 60f), tick); table[id] = rec; parks++; }
                }
                if (C.Holds(v)) { rec.LastTick = tick; if (q.Player) everPlayerHeld = true; longest = Math.Max(longest, now - rec.StartMin); continue; }
                if (rec != null) table.Remove(id);
                if (i >= 8 && v != C.kWakeTimed) throughAfterWake = false;
                if (i >= 8) searches++;
                lastSearch[i] = now;
                busyUntil[i] = tick + 20;  // the search itself; no pick, so the Sim asks again
            }
        }
        Check(!everPlayerHeld, "sim: no household Sim was ever held");
        Check(throughAfterWake, "sim: an NPC's ask goes through only when its park timed out");
        Check(longest <= 60.1f, "sim: no park longer than 60 sim-minutes (" + longest + ")");
        int npcSearches = searches;
        Check(parks >= 192 * 9 && parks <= 192 * 20, "sim: each NPC parks 10-20 times in 600 minutes (" + parks + ")");
        bool allServed = true; for (int i = 8; i < 200; i++) if (lastSearch[i] < 1000f + 600f - 61f) allServed = false;
        Check(allServed, "sim: every NPC searched inside the last 61 minutes (no starvation)");
        Check(npcSearches > 0 && npcSearches <= parks, "sim: one search per finished park (" + npcSearches + " / " + parks + ")");

        // a Sim whose asks come more than the gap apart (overloaded thread) is never starved: every second ask goes through
        C.Rec slow = null; int slowThrough = 0;
        for (int n = 0; n < 20; n++)
        {
            long t = 100000 + n * 100L;
            int v = C.Step(slow, Unseen(2000f + n, t));
            if (v == C.kAdmit) { v = C.kStart; slow = Rec(2000f + n, 2060f + n, t); }
            if (C.Holds(v)) { slow.LastTick = t; continue; }
            slow = null; slowThrough++;
        }
        Check(slowThrough == 10, "slow asker: every second ask goes through (" + slowThrough + ")");

        Console.WriteLine(sFail == 0 ? "unseenparkidle selftest ok: " + sRun + " checks" : "unseenparkidle selftest FAILED: " + sFail + " of " + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

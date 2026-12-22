using System;
using Ts3Fixes;

// Offline self-check of SituWatchCore (docs/964): the watch acts only after kNeedTicks idle ticks in a row while the
// watched state is still current, its key Sims are there and nothing it pushed is still queued or running.
static class SituWatchTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    const int Stop = SituWatchCore.kStop, Wait = SituWatchCore.kWait, Idle = SituWatchCore.kIdle, Act = SituWatchCore.kAct;

    static int D(bool exited = false, bool current = true, bool gone = false, int pending = 0, int idle = 0)
    {
        return SituWatchCore.Decide(exited, current, gone, pending, idle);
    }

    // drives the watch like SwTick does: returns the tick (1-based) at which it acts, 0 if it stops or never acts
    static int Run(int[] pendingPerTick, int stateChangesAt)
    {
        int idle = 0;
        for (int t = 0; t < pendingPerTick.Length; t++)
        {
            int d = D(current: stateChangesAt == 0 || t + 1 < stateChangesAt, pending: pendingPerTick[t], idle: idle);
            if (d == Stop) return 0;
            if (d == Act) return t + 1;
            idle = d == Idle ? idle + 1 : 0;
        }
        return 0;
    }

    static void Main()
    {
        Check(SituWatchCore.kNeedTicks == 2, "two idle ticks (6 sim-minutes) before acting");
        Check(D(pending: 1) == Wait, "visit / reaction / lecture still queued: wait");
        Check(D() == Idle, "first idle tick: only counted");
        Check(D(idle: 1) == Act, "second idle tick in a row: EA's next step");
        Check(D(exited: true) == Stop, "situation exited: stop");
        Check(D(current: false) == Stop, "EA moved the state on (success callback): stop");
        Check(D(gone: true) == Stop, "key Sim gone: EA's OnParticipantDeleted owns it, stop");
        Check(D(current: false, idle: 5) == Stop, "state moved on: never act, whatever the count");
        Check(D(pending: 3, idle: 9) == Wait, "pending beats any idle count");
        // sequences
        Check(Run(new[] { 1, 1, 1, 1 }, 0) == 0, "interaction runs for the whole window: no act");
        Check(Run(new[] { 1, 0, 0 }, 0) == 3, "push fails after the first tick: acts on the second idle tick");
        Check(Run(new[] { 0, 1, 0, 1, 0, 0 }, 0) == 6, "idle ticks must be in a row (a pending tick resets)");
        Check(Run(new[] { 1, 0, 0 }, 2) == 0, "success callback moved the state: stop, no act");
        Check(Run(new[] { 0, 0 }, 0) == 2, "push failed at once (test failed at insert): acts after two ticks");
        for (int m = 0; m < 16; m++)
        {
            bool ex = (m & 1) != 0, cur = (m & 2) != 0, gone = (m & 4) != 0; int pend = (m & 8) != 0 ? 1 : 0;
            int d = D(ex, cur, gone, pend, 1);
            Check((d == Act) == (!ex && cur && !gone && pend == 0), "mask " + m + ": acts only when current, present and idle");
        }
        // wagon whose wagoners were all gone at load (EA's OnParticipantDeleted rule never ran): exit at once
        Check(SituWatchCore.Decide(false, true, true, true, 0, 0) == Act, "all wagoners gone, EA exits on empty Wagon: act at once");
        Check(SituWatchCore.Decide(false, true, true, true, 2, 0) == Act, "all gone beats a stale pending count");
        Check(SituWatchCore.Decide(false, false, true, true, 0, 0) == Stop, "all gone but state moved on: stop");
        Check(SituWatchCore.Decide(true, true, true, true, 0, 0) == Stop, "all gone but already exited: stop");
        Check(SituWatchCore.Decide(false, true, true, false, 0, 5) == Stop, "key Sim gone, no EA exit rule (burglar, cop): stop");
        Check(SituWatchCore.Decide(false, true, false, true, 0, 0) == Idle, "goneExits does not change the idle path");
        // household rule (review of #917): a household, selected or unknown-scope key Sim is never acted on
        Check(SituWatchCore.Guard(Act, true) == Stop, "act on a player-scope key Sim: dropped");
        Check(SituWatchCore.Guard(Act, false) == Act, "act on an NPC key Sim: kept");
        Check(SituWatchCore.Guard(Wait, true) == Wait && SituWatchCore.Guard(Idle, true) == Idle && SituWatchCore.Guard(Stop, true) == Stop, "only an act is dropped");
        Check(SituWatchCore.Name(Act) == "act" && SituWatchCore.Name(Stop) == "stop", "names");
        Console.WriteLine(sFails == 0 ? "situwatch self-check: ok" : "situwatch self-check: " + sFails + " failures");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}

using System;
using System.Collections.Generic;
using Ts3Fixes;

static class Test
{
    static string Join(List<ulong> l) { return string.Join(",", l.ConvertAll(delegate(ulong x) { return x.ToString(); }).ToArray()); }
    static int bad;
    static void Check(bool ok, string what) { if (!ok) { Console.WriteLine("FAIL " + what); bad++; } }

    // the mod's driver (CloudedRecSkipPlayer RsGateId): the caller sleeps, the core only holds the state
    static bool Gate(RecSkipEnsureCore.IntFn step, RecSkipEnsureCore.IntFn pagedIn, RecSkipEnsureCore.BoolFn canYield, RecSkipEnsureCore.VoidFn yield,
        RecSkipEnsureCore.LongFn clockMs, RecSkipEnsureCore.BoolFn cancelled, ulong lot = 0, RecSkipEnsureCore.IntFn peek = null, RecSkipEnsureCore.IntFn joined = null)
    {
        long t = RecSkipEnsureCore.Begin(step, pagedIn, canYield, clockMs, cancelled, lot, peek, joined);
        try { while (RecSkipEnsureCore.Pending(t, lot)) { yield(); RecSkipEnsureCore.Slept(t, lot); } return RecSkipEnsureCore.End(t, lot); }
        finally { if (RecSkipEnsureCore.Has(t, lot)) RecSkipEnsureCore.End(t, lot); }
    }

    // a gate left asleep, as a save would write it: only the token and the lot
    static long Sleeper(ulong lot, long now)
    {
        return RecSkipEnsureCore.Begin(delegate { return -6; }, delegate { return 0; }, delegate { return true; }, delegate { return now; }, delegate { return false; }, lot, delegate { return 0; });
    }

    static void Tokens()
    {
        RecSkipEnsureCore.Clear();
        long t = Sleeper(5, 1000);
        Check(RecSkipEnsureCore.Pending(t, 5) && RecSkipEnsureCore.Count == 1, "normal path: a busy gate is pending");
        Check(t > DateTime.UtcNow.Ticks - TimeSpan.TicksPerDay, "tokens start at this process's clock");
        Check(!RecSkipEnsureCore.Pending(t, 6) && !RecSkipEnsureCore.End(t, 6) && RecSkipEnsureCore.Count == 1, "another lot's token matches nothing");
        Check(!RecSkipEnsureCore.Pending(t - 1000, 5) && !RecSkipEnsureCore.End(t - 1000, 5), "a token from an earlier process matches nothing");
        long second = Sleeper(6, 1000);   // while one waits, the second answers at once
        Check(second != t && !RecSkipEnsureCore.Pending(second, 6) && RecSkipEnsureCore.End(second, 6) && RecSkipEnsureCore.Pending(t, 5), "a second gate does not disturb the first");
        long late = Sleeper(7, 1000 + RecSkipEnsureCore.TimeoutMs * 3 / 2);
        Check(!RecSkipEnsureCore.Pending(late, 7), "a waiting lot blocks a repeat until the stamp is stale");
        RecSkipEnsureCore.End(late, 7);
        RecSkipEnsureCore.Clear();   // world quit / load with a gate pending
        Check(RecSkipEnsureCore.Count == 0 && !RecSkipEnsureCore.Waiting(1000) && !RecSkipEnsureCore.Pending(t, 5), "world quit drops what is pending");
        Gate(delegate { return -7; }, delegate { return 0; }, delegate { return true; }, delegate { }, delegate { return 0; }, delegate { return false; });
        Check(!RecSkipEnsureCore.End(t, 5) && !RecSkipEnsureCore.Failed, "token missing after load: refused, not a failure");
        long after = Sleeper(5, 1000);
        Check(after > t && !RecSkipEnsureCore.Pending(t, 5), "a token is never reused");
        // the first one's Sim is destroyed: never resumed. A later gate drops it
        long next = Sleeper(8, 1000 + 2 * RecSkipEnsureCore.TimeoutMs);
        Check(RecSkipEnsureCore.Count == 1 && RecSkipEnsureCore.Pending(next, 8) && !RecSkipEnsureCore.Pending(after, 5), "an abandoned entry does not stay");
        RecSkipEnsureCore.Clear();
        long a = Sleeper(5, 1000), b = Sleeper(6, 1000 + 2 * RecSkipEnsureCore.TimeoutMs - 1);
        Check(a != b && RecSkipEnsureCore.Count == 2, "two entries at once");
        RecSkipEnsureCore.End(b, 6);
        Check(RecSkipEnsureCore.Pending(a, 5) && RecSkipEnsureCore.Count == 1, "ending one leaves the other");
        RecSkipEnsureCore.Clear();
    }

    // rcs: what each step call returns (the last repeats); pages: page-ins added by each step call
    static bool Run(int[] rcs, int pages, bool yields, out int steps, out int yielded, int cancelAt = 0, long tick = 10, bool nested = false)
    {
        int s = 0, y = 0, paged = 0; long now = 1000000;
        bool inner = true;
        bool r = Gate(
            delegate { int rc = rcs[Math.Min(s, rcs.Length - 1)]; s++; paged += pages; return rc; },
            delegate { return paged; },
            delegate { return yields; },
            delegate
            {
                y++; now += tick;
                if (nested && y == 1) inner = Gate(delegate { return 0; }, delegate { return 0; }, delegate { return true; }, delegate { }, delegate { return now; }, delegate { return false; });
                if (y > 100000) throw new NeverTimesOut();
            },
            delegate { return now; },
            delegate { return cancelAt != 0 && y >= cancelAt; });
        steps = s; yielded = y;
        if (nested) Check(!inner, "a second call while one waits is blocked");
        return r;
    }

    class NeverTimesOut : Exception { public NeverTimesOut() : base("never times out") { } }   // the test's own hang guard
    // the hang guard stops the play: a FAIL line and exit 1 (any other throw stays a crash, never a kill)
    static int Main() { try { return Play(); } catch (NeverTimesOut x) { Console.WriteLine("FAIL " + x.Message); return 1; } }

    static int Play()
    {
        int s, y;
        Check(Run(new[] { 0 }, 0, false, out s, out y) && y == 0, "complete and nothing paged: allowed at once, even where it cannot yield");
        Check(Run(new[] { 0 }, 3, true, out s, out y) && y == 1, "paged in: one tick before the change");
        Check(!Run(new[] { 0 }, 3, false, out s, out y), "paged in but cannot yield: blocked");
        Check(!Run(new[] { -7 }, 0, true, out s, out y) && s == 1, "page-in fails: blocked, no retry");
        Check(!Run(new[] { 4 }, 0, true, out s, out y), "records left out: blocked");
        Check(Run(new[] { -6, -6, 0 }, 0, true, out s, out y) && s == 3, "busy then complete: allowed");
        Check(!Run(new[] { -6 }, 0, true, out s, out y) && s > 10 && s < 1000, "busy until the timeout: blocked");
        Check(!Run(new[] { -6, 0 }, 0, false, out s, out y) && s == 1, "busy and cannot yield: blocked");
        Check(!Run(new[] { -6, 0 }, 0, true, out s, out y, 1) && s == 1, "world changed during a busy wait: blocked, no further page-in");
        Check(!Run(new[] { 0 }, 1, true, out s, out y, 1), "world changed during the join tick: blocked");
        Check(Run(new[] { -6, 0 }, 0, true, out s, out y, 0, 10, true), "the first caller still completes");
        Check(Run(new[] { 0 }, 0, true, out s, out y), "no wait stays marked after a run");
        Check(During(5, 6, 0), "a complete lot passes while another lot waits");
        Check(!During(5, 6, 2), "an incomplete lot is blocked while another waits");
        Check(!During(5, 5, 0), "the waiting lot itself is blocked");
        Check(!During(0, 6, 0), "while all lots page in, one lot is blocked");
        Check(!During(5, 0, 0), "while one waits, an all-lots gate is blocked");
        // the drain paged in earlier this tick: nothing left out, nothing paged by this step, but 3 not joined
        int ys = 0;
        Check(Gate(delegate { return 0; }, delegate { return 3; }, delegate { return true; }, delegate { ys++; }, delegate { return 10; }, delegate { return false; }, joined: delegate { return 0; }) && ys == 1,
            "unjoined page-ins: one tick before the change");
        Check(!Gate(delegate { return 0; }, delegate { return 3; }, delegate { return false; }, delegate { }, delegate { return 10; }, delegate { return false; }, joined: delegate { return 0; }),
            "unjoined page-ins and cannot yield: blocked");
        Check(Second(0, 0, false, false), "while one waits, the waiter's own page-ins do not block another complete lot");
        Check(!Second(0, 1, false, false), "a page-in after the waiter's step blocks another lot");
        Check(!Second(3, 0, false, false), "page-ins not joined before the waiter's step block another lot");
        Check(Second(3, 0, true, false), "all joined: another complete lot passes");
        Check(!Second(0, 1, false, true), "a drain page-in during a busy wait blocks another lot");
        Check(!Gate(delegate { throw new InvalidOperationException(); }, delegate { return 0; }, delegate { return true; }, delegate { }, delegate { return 0; }, delegate { return false; }), "a throw blocks");
        // the refresh ahead of EA's read of the lot, in the two states where the drain's own refresh skips
        bool waiting = false; var got = "";
        var listed = new List<ulong> { 6 };
        int n5 = 0, y5 = 0;
        Gate(delegate { return n5++ == 0 ? -6 : 0; }, delegate { return 0; }, delegate { return true; },
            delegate
            {
                if (!Gate(delegate { return 0; }, delegate { return 0; }, delegate { return true; }, delegate { }, delegate { return 10; }, delegate { return false; }, 6, delegate { return 0; })) return;
                waiting = RecSkipEnsureCore.Waiting(10);
                got = Join(RecSkipEnsureCore.Gated(6, 0, listed, delegate { return 0; }));
            },
            delegate { return 10; }, delegate { return false; }, 5, delegate { return 0; });
        Check(waiting && got == "6" && listed.Count == 0, "second caller: a lot the drain completed is refreshed while another gate waits");
        int paged = 0, joined = 0;
        bool allowed = Gate(delegate { paged += 2; return 0; }, delegate { return paged; }, delegate { return true; },
            delegate { joined = paged; paged += 1; y5++; },   // the drain pages lot 7 during the waiter's yield
            delegate { return 10; }, delegate { return false; }, 5, delegate { return 0; }, delegate { return joined; });
        listed = new List<ulong>();
        Check(allowed && y5 == 1 && paged != joined && Join(RecSkipEnsureCore.Gated(5, 3, listed, delegate { return 0; })) == "5",
            "waiter: its lot is refreshed though the drain paged another during the yield");
        Check(RecSkipEnsureCore.Gated(5, 0, listed, delegate { return 0; }).Count == 0, "a lot that had nothing out is not refreshed");
        listed = new List<ulong> { 5, 7, 8 };
        Check(Join(RecSkipEnsureCore.Gated(0, 4, listed, delegate(ulong l) { return l == 7 ? 1 : 0; })) == "8,5" && Join(listed) == "7",
            "all lots: each listed lot with nothing out is refreshed, the rest stay listed");
        // which message a refusal gets
        Check(!Run(new[] { -3 }, 0, true, out s, out y) && !RecSkipEnsureCore.Failed, "world not ready is not a failure");
        Resort();
        Tokens();
        foreach (int rc in new[] { -2, -4, -5, -20, 4 }) Check(!Run(new[] { rc }, 0, true, out s, out y) && RecSkipEnsureCore.Failed, "failed, not busy: " + rc);
        Check(!Run(new[] { -6 }, 0, true, out s, out y) && !RecSkipEnsureCore.Failed, "busy until the timeout is not a failure");
        Check(!Run(new[] { -6 }, 0, false, out s, out y) && !RecSkipEnsureCore.Failed, "busy and cannot yield is not a failure");
        Check(!Run(new[] { 0 }, 3, false, out s, out y) && !RecSkipEnsureCore.Failed, "paged in but not joined is not a failure");
        Run(new[] { -7 }, 0, true, out s, out y);
        Check(!Run(new[] { -6 }, 0, true, out s, out y, 1) && !RecSkipEnsureCore.Failed, "the failure does not stick to a later cancelled wait");
        Check(!Gate(delegate { throw new InvalidOperationException(); }, delegate { return 0; }, delegate { return true; }, delegate { }, delegate { return 0; }, delegate { return false; }) && RecSkipEnsureCore.Failed, "a throw is a failure");
        // a task that died with its world left its stamp: the next world is not locked out
        try { Gate(delegate { return -6; }, delegate { return 0; }, delegate { return true; }, delegate { Stuck(); }, delegate { return 50; }, delegate { return false; }); } catch (Exception) { }
        Check(stuckOk, "a stale wait stamp is ignored after twice the timeout");
        Console.WriteLine(bad == 0 ? "recskipensure cases ok" : "recskipensure cases failed: " + bad);
        return bad == 0 ? 0 : 1;
    }

    static void Resort()
    {
        Check(RecSkipEnsureCore.Target(false, true, true, false) && RecSkipEnsureCore.Target(false, false, false, false) && RecSkipEnsureCore.Target(false, false, true, true),
            "community lots, vacant lots and the free resort are loaded");
        Check(!RecSkipEnsureCore.Target(true, true, false, false) && !RecSkipEnsureCore.Target(true, false, false, true) && !RecSkipEnsureCore.Target(false, false, true, false),
            "owned and occupied lots are not loaded");
        List<ulong> targets = new List<ulong> { 5, 6, 7 }, failed = new List<ulong>(), asked = new List<ulong>();
        int busy = 1;
        RecSkipEnsureCore.LotFn page = delegate(ulong l) { asked.Add(l); if (l == 5) return -7; if (l == 6 && busy-- > 0) return RecSkipEnsureCore.Busy; return 0; };
        Check(Gate(delegate { return RecSkipEnsureCore.Several(targets, page, failed); }, delegate { return 0; }, delegate { return true; }, delegate { }, delegate { return 10; }, delegate { return false; }),
            "a failing lot does not refuse the purchase");
        Check(Join(asked) == "5,6,6,7" && Join(failed) == "5", "busy is retried, the failed lot is not, the others load");
        Check(RecSkipEnsureCore.Several(targets, delegate { return -3; }, new List<ulong>()) == -3, "world not ready refuses the whole purchase");
        RecSkipEnsureCore.Block(failed, 1);
        Check(RecSkipEnsureCore.Blocked(5, 1) && !RecSkipEnsureCore.Blocked(6, 1), "only the failed lot is blocked");
        Check(!RecSkipEnsureCore.Blocked(5, 2), "a block does not outlive its world");
        RecSkipEnsureCore.Unblock(failed);
        Check(!RecSkipEnsureCore.Blocked(5, 1), "the block is cleared after the purchase");
        RecSkipEnsureCore.LotFn none = delegate { return 0; };
        Check(!RecSkipEnsureCore.Passed(5, 1, none), "no lot is cleared before a gate clears it");
        RecSkipEnsureCore.Pass(5, 1);
        Check(RecSkipEnsureCore.Passed(5, 1, none) && !RecSkipEnsureCore.Passed(6, 1, none), "only the cleared lot passes the later gate");
        Check(!RecSkipEnsureCore.Passed(5, 1, delegate { return 2; }), "records out again: the later gate runs");
        Check(!RecSkipEnsureCore.Passed(5, 2, none), "a pass does not outlive its world");
        RecSkipEnsureCore.Unpass(5);
        Check(!RecSkipEnsureCore.Passed(5, 1, none), "the pass ends with the action");
    }

    // the answer a gate for lot "second" gets while a gate for lot "first" waits
    static bool During(ulong first, ulong second, int secondOut)
    {
        bool inner = false; int n = 0;
        Gate(delegate { return n++ == 0 ? -6 : 0; }, delegate { return 0; }, delegate { return true; },
            delegate { inner = Gate(delegate { return 0; }, delegate { return 0; }, delegate { return true; }, delegate { }, delegate { return 10; }, delegate { return false; }, second, delegate { return secondOut; }); },
            delegate { return 10; }, delegate { return false; }, first, delegate { return 0; });
        return inner;
    }

    // the answer a complete lot 6 gets while lot 5 waits. paged0: unjoined page-ins before; the waiter's last step adds 2; drain: added
    // by the drain during the wait (busy: during a busy wait, ahead of the step that completes); caughtUp: all joined at the second call
    static bool Second(int paged0, int drain, bool caughtUp, bool busy)
    {
        bool inner = false; int paged = paged0, joined = 0, steps = 0, yields = 0;
        Gate(
            delegate { if (busy && ++steps < 3) return RecSkipEnsureCore.Busy; paged += 2; return 0; },
            delegate { return paged; },
            delegate { return true; },
            delegate
            {
                if (++yields == 1) paged += drain;
                if (yields != (busy ? 3 : 1)) return;
                if (caughtUp) joined = paged;
                inner = Gate(delegate { return 0; }, delegate { return paged; }, delegate { return true; }, delegate { }, delegate { return 10; }, delegate { return false; }, 6, delegate { return 0; }, delegate { return joined; });
            },
            delegate { return 10; }, delegate { return false; }, 5, delegate { return 0; }, delegate { return joined; });
        return inner;
    }

    static bool stuckOk;
    static void Stuck()   // runs inside a waiting call: the stamp is set on the second yield
    {
        if (++stucks < 2) return;
        stuckOk = !Gate(delegate { return 0; }, delegate { return 0; }, delegate { return true; }, delegate { }, delegate { return 9999; }, delegate { return false; })
            && Gate(delegate { return 0; }, delegate { return 0; }, delegate { return true; }, delegate { }, delegate { return 50 + 2 * RecSkipEnsureCore.TimeoutMs; }, delegate { return false; });
        throw new Exception("done");
    }
    static int stucks;
}

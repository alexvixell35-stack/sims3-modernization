using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of WatchWaitDeadCore: a small model of EA's watcher wait (the performer sleeps while the event has
// listeners, up to the cap). Dead listeners must go, live ones must stay, and nothing happens outside the wait or scope.
static class WatchWaitDeadTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    sealed class L { public bool Watcher = true, SimGone, Queued = true; public int DoneAt = 5; }

    // minutes the performer waits; cap = EA's LongestWatcherWaitTimeMinutes. fix = the pass runs each 10 minutes.
    static int Wait(List<L> ls, bool playing, bool stopPending, bool player, bool on, bool hh, out int removed)
    {
        removed = 0;
        int m = 0;
        for (; m < 120 && ls.Count > 0; m++)
        {
            ls.RemoveAll(l => l.Watcher && !l.SimGone && l.Queued && m >= l.DoneAt);  // a live watcher's own removal
            if (m % 10 == 0 && WatchWaitDeadCore.InWait(true, playing, stopPending, ls.Count)
                && WatchWaitDeadCore.Scope(player, on, hh) == WatchWaitDeadCore.kGo)
                removed += ls.RemoveAll(l => WatchWaitDeadCore.Dead(l.Watcher, l.SimGone, l.Queued));
        }
        return m;
    }

    static int Main()
    {
        int r;
        Check(Wait(new List<L> { new L(), new L { Queued = false } }, false, false, false, false, false, out r) == 120 && r == 0, "off: EA waits the cap for a lost watcher");
        Check(Wait(new List<L> { new L(), new L { Queued = false } }, false, false, false, true, false, out r) < 20 && r == 1, "on: lost watcher removed, live one finishes itself");
        Check(Wait(new List<L> { new L { SimGone = true } }, false, false, false, true, false, out r) < 20 && r == 1, "on: destroyed Sim's listener removed");
        Check(Wait(new List<L> { new L { SimGone = true, Queued = false } }, false, false, false, true, false, out r) < 20 && r == 1, "on: gone and unqueued");
        Check(Wait(new List<L> { new L { DoneAt = 60 } }, false, false, false, true, false, out r) > 55 && r == 0, "on: a live slow watcher is waited for");
        Check(Wait(new List<L> { new L { Watcher = false, Queued = false } }, false, false, false, true, false, out r) == 120 && r == 0, "unknown listener kind is never removed");
        Check(Wait(new List<L> { new L { Queued = false } }, false, false, true, true, false, out r) == 120 && r == 0, "household performer untouched without hh");
        Check(Wait(new List<L> { new L { Queued = false } }, false, false, true, true, true, out r) < 20 && r == 1, "household performer with hh");
        Check(Wait(new List<L> { new L { Queued = false } }, false, false, true, false, true, out r) == 120 && r == 0, "hh alone does nothing (gated by the base)");
        Check(Wait(new List<L> { new L { Queued = false } }, false, false, false, false, true, out r) == 120 && r == 0, "hh alone does nothing for an NPC");
        Check(!WatchWaitDeadCore.InWait(true, true, true, 2), "playing: not the wait");
        Check(!WatchWaitDeadCore.InWait(true, true, false, 2), "starting: not the wait");
        Check(!WatchWaitDeadCore.InWait(true, false, true, 2), "stop pending (jam leave wait): not the wait");
        Check(!WatchWaitDeadCore.InWait(true, false, false, 0), "no listeners: not the wait");
        Check(!WatchWaitDeadCore.InWait(false, false, false, 2), "not an instrument");
        Check(WatchWaitDeadCore.InWait(true, false, false, 1), "the wait");
        Check(WatchWaitDeadCore.Scope(false, false, false) == WatchWaitDeadCore.kWould && WatchWaitDeadCore.Scope(true, false, true) == WatchWaitDeadCore.kWould, "off = would");
        Check(WatchWaitDeadCore.Scope(true, true, false) == WatchWaitDeadCore.kNone, "player without hh = none");
        Console.WriteLine(sFails == 0 ? "watchwaitdead selftest ok (18 checks)" : "watchwaitdead selftest FAILED: " + sFails);
        return sFails == 0 ? 0 : 1;
    }
}

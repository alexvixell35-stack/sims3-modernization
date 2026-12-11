using System;
using Ts3Fixes;

// Offline self-check of the groupwaitbound rules (mods/ts3fixes/src/GroupWaitCore.cs, docs/602).
static class GroupWaitTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static void Main()
    {
        // dead follower: only after the whole grace, clock resets when it is seen alive
        long g = -1;
        Check(!GroupWaitCore.DropFollower(false, 0, 10, ref g) && g == -1, "live follower: never dropped, no clock");
        Check(!GroupWaitCore.DropFollower(true, 5, 10, ref g) && g == 5, "gone: clock starts, not dropped");
        Check(!GroupWaitCore.DropFollower(true, 14, 10, ref g), "one tick before the grace: kept");
        Check(GroupWaitCore.DropFollower(true, 15, 10, ref g), "gone for the grace: dropped");
        g = -1; GroupWaitCore.DropFollower(true, 0, 10, ref g);
        Check(!GroupWaitCore.DropFollower(false, 8, 10, ref g) && g == -1, "seen alive mid-grace: clock reset");
        Check(!GroupWaitCore.DropFollower(true, 12, 10, ref g), "gone again: a fresh grace");
        for (long t = 0; t < 100000; t += 777) { long a = -1; Check(!GroupWaitCore.DropFollower(false, t, 10, ref a), "live follower at t " + t); }

        long h = -1;
        Check(!GroupWaitCore.HeldFor(false, 0, 10, ref h) && h == -1, "leader alive: nothing");
        Check(!GroupWaitCore.HeldFor(true, 2, 10, ref h) && !GroupWaitCore.HeldFor(true, 11, 10, ref h), "leader gone, inside the grace: waits");
        Check(GroupWaitCore.HeldFor(true, 12, 10, ref h), "leader gone for the grace: ends");
        Check(!GroupWaitCore.HeldFor(false, 13, 10, ref h) && h == -1 && !GroupWaitCore.HeldFor(true, 20, 10, ref h), "seen again: a fresh grace");

        // EA's limit
        Check(GroupWaitCore.EaTimeout(60f, 3f, false) == 60f, "plain group: EA's 60");
        Check(GroupWaitCore.EaTimeout(60f, 3f, true) == 180f, "mummy / horse / swim group: EA's multiplier");

        // situation step
        Check(GroupWaitCore.Step(false, 9999, 60, 15, 9999, 0, 240) == GroupWaitCore.kDone, "situation not running: nothing");
        Check(GroupWaitCore.Step(true, 0, 60, 15, 10, 0, 240) == GroupWaitCore.kWait, "fresh stamp: waits");
        Check(GroupWaitCore.Step(true, 60, 60, 15, 60, 0, 240) == GroupWaitCore.kWait, "at EA's limit: EA's alarm goes first");
        Check(GroupWaitCore.Step(true, 74, 60, 15, 74, 0, 240) == GroupWaitCore.kWait, "one tick before the slack ends: waits");
        Check(GroupWaitCore.Step(true, 75, 60, 15, 75, 0, 240) == GroupWaitCore.kOverdue, "EA's limit plus the slack: overdue");
        Check(GroupWaitCore.Step(true, 5, 60, 15, 239, 0, 240) == GroupWaitCore.kWait, "stamp keeps being reset, one tick before the cap: waits");
        Check(GroupWaitCore.Step(true, 5, 60, 15, 240, 0, 240) == GroupWaitCore.kCap, "stamp keeps being reset, cap reached: cap");
        Check(GroupWaitCore.Step(true, 5, 60, 15, 340, 100, 240) == GroupWaitCore.kCap && GroupWaitCore.Step(true, 5, 60, 15, 339, 100, 240) == GroupWaitCore.kWait, "cap counts from first seen");
        Check(GroupWaitCore.Step(true, 5, 60, 15, 1000000, 0, 0) == GroupWaitCore.kWait, "cap 0: no cap");
        Check(GroupWaitCore.Step(true, 1000000, 0, 15, 0, 0, 0) == GroupWaitCore.kWait, "EA limit unknown: never overdue");
        Check(GroupWaitCore.Step(true, 80, 60, 15, 300, 0, 240) == GroupWaitCore.kOverdue, "both hold: EA's own limit named first");

        // stale count
        long s = -1;
        Check(!GroupWaitCore.ClearCount(0, 0, 0, 10, ref s) && s == -1, "count 0: EA goes on by itself");
        Check(!GroupWaitCore.ClearCount(2, 1, 0, 10, ref s) && s == -1, "a pushed interaction still queued: its callback can come, wait");
        Check(!GroupWaitCore.ClearCount(2, 0, 3, 10, ref s) && s == 3, "count held, nothing queued: clock starts");
        Check(!GroupWaitCore.ClearCount(2, 0, 12, 10, ref s), "one tick before the grace: waits");
        Check(GroupWaitCore.ClearCount(2, 0, 13, 10, ref s), "stale for the grace: cleared");
        s = -1; GroupWaitCore.ClearCount(1, 0, 0, 10, ref s);
        Check(!GroupWaitCore.ClearCount(1, 1, 5, 10, ref s) && s == -1, "an interaction is queued again mid-grace: clock reset");
        Check(!GroupWaitCore.ClearCount(1, 0, 11, 10, ref s), "stale again: a fresh grace");
        s = 0;
        Check(!GroupWaitCore.ClearCount(-1, 0, 100, 10, ref s) && s == -1, "negative count: not touched");

        // scope: player groups only with the hh switch, and hh never without the base
        Check(GroupWaitCore.InScope(false, true, false), "NPC group, base on: in scope");
        Check(!GroupWaitCore.InScope(false, false, true), "NPC group, base off: out (hh alone does nothing)");
        Check(!GroupWaitCore.InScope(true, true, false), "player in the group, hh off: out");
        Check(!GroupWaitCore.InScope(true, false, true), "player in the group, hh without the base: out");
        Check(GroupWaitCore.InScope(true, true, true), "player in the group, both on: in scope");
        Check(!GroupWaitCore.InScope(false, false, false) && !GroupWaitCore.InScope(true, false, false), "all off: out");

        if (sFails > 0) { Console.WriteLine("groupwait selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("groupwait selftest: ok");
    }
}

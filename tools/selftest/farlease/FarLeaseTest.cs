using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of FarLeaseCore and FarGroupCore (farscenelease F4, farscenegroup F5 of the far-Sim liveness design
// 2026-12-18): the lease clock and its drops, the cap with leases and groups, the back list, the member rules, the member
// spot, the group wait, the candidate order, counter lines.
static class FarLeaseTest
{
    static int sFail;
    static void Eq(string what, object want, object got)
    {
        if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); }
    }
    const long S = 1000000;
    const int Far = 20000;   // cm: no household Sim near

    static int Step(FarLeaseCore.Clock c, bool seen, int hh, bool safe, long us)
    {
        return FarLeaseCore.Step(c, false, false, false, false, false, false, seen, hh, safe, us);
    }

    static int Main()
    {
        // once a real second; a clock going back does not block
        FarLeaseCore k = new FarLeaseCore();
        Eq("due first", true, k.Due(0));
        Eq("due 0.5 s", false, k.Due(S / 2));
        Eq("due 1 s", true, k.Due(S));
        Eq("due clock back", true, k.Due(S / 4));

        // the lease ends after 20 real s unseen with no household Sim within 80 m, at a safe point
        FarLeaseCore.Clock c = new FarLeaseCore.Clock();
        Eq("seen keeps", FarLeaseCore.Keep, Step(c, true, Far, true, 0));
        Eq("unseen starts", FarLeaseCore.Keep, Step(c, false, Far, true, 1 * S));
        Eq("unseen 19 s", FarLeaseCore.Keep, Step(c, false, Far, true, 20 * S));
        Eq("unseen 20 s ends", FarLeaseCore.End, Step(c, false, Far, true, 21 * S));
        c = new FarLeaseCore.Clock();
        Step(c, false, Far, true, 0);
        Eq("seen again restarts", FarLeaseCore.Keep, Step(c, true, Far, true, 15 * S));
        Eq("restarted, 0 s", FarLeaseCore.Keep, Step(c, false, Far, true, 16 * S));
        Eq("restarted, 19 s", FarLeaseCore.Keep, Step(c, false, Far, true, 35 * S));
        Eq("restarted, 20 s", FarLeaseCore.End, Step(c, false, Far, true, 36 * S));
        // a household Sim within 80 m holds the clock; at 80 m it does not
        c = new FarLeaseCore.Clock();
        Step(c, false, Far, true, 0);
        Eq("hh near at 15 s", FarLeaseCore.Keep, Step(c, false, 7999, true, 15 * S));
        Eq("hh near at 25 s", FarLeaseCore.Keep, Step(c, false, 7999, true, 25 * S));
        Eq("hh gone, restarts", FarLeaseCore.Keep, Step(c, false, 8000, true, 26 * S));
        Eq("the hold is F2's (80 m)", FarSceneCore.kHhNearCm, FarLeaseCore.kHhNearCm);
        Eq("hh gone, 20 s", FarLeaseCore.End, Step(c, false, 8000, true, 46 * S));
        // clock going back restarts the unseen clock
        c = new FarLeaseCore.Clock();
        Step(c, false, Far, true, 30 * S);
        Eq("clock back", FarLeaseCore.Keep, Step(c, false, Far, true, 10 * S));
        Eq("clock back, 20 s from there", FarLeaseCore.End, Step(c, false, Far, true, 30 * S));
        // due but unsafe: waits for a safe point at most 30 real s, then dropped
        c = new FarLeaseCore.Clock();
        Step(c, false, Far, false, 0);
        Eq("due unsafe waits", FarLeaseCore.Keep, Step(c, false, Far, false, 20 * S));
        Eq("due unsafe marks", 20 * S, c.DueUs);
        Eq("unsafe 29 s", FarLeaseCore.Keep, Step(c, false, Far, false, 49 * S));
        Eq("safe in time ends", FarLeaseCore.End, Step(c, false, Far, true, 49 * S + 1));
        c = new FarLeaseCore.Clock();
        Step(c, false, Far, false, 0);
        Step(c, false, Far, false, 20 * S);
        Eq("unsafe 30 s drops", FarLeaseCore.DUnsafe, Step(c, false, Far, false, 50 * S));
        c = new FarLeaseCore.Clock();
        Step(c, false, Far, false, 0);
        Step(c, false, Far, false, 20 * S);
        Eq("seen while waiting resets", FarLeaseCore.Keep, Step(c, true, Far, false, 25 * S));
        Eq("waiting cleared", -1L, c.DueUs);

        // drops in order: gone, scope, parked by the ring, a household link, a far exclusion, a click
        c = new FarLeaseCore.Clock();
        Eq("gone", FarLeaseCore.DGone, FarLeaseCore.Step(c, true, true, true, true, true, true, false, Far, true, 0));
        Eq("scope", FarLeaseCore.DScope, FarLeaseCore.Step(c, false, true, true, true, true, true, false, Far, true, 0));
        Eq("ring", FarLeaseCore.DRing, FarLeaseCore.Step(c, false, false, true, true, true, true, false, Far, true, 0));
        Eq("household link", FarLeaseCore.DHh, FarLeaseCore.Step(c, false, false, false, true, true, true, true, Far, true, 0));
        Eq("exclusion", FarLeaseCore.DExcl, FarLeaseCore.Step(c, false, false, false, false, true, true, true, 0, true, 0));
        Eq("click", FarLeaseCore.DClick, FarLeaseCore.Step(c, false, false, false, false, false, true, true, 0, true, 0));
        Eq("counter scope", FarLeaseCore.Scope, FarLeaseCore.Counter(FarLeaseCore.DScope));
        Eq("counter hh", FarLeaseCore.Hh, FarLeaseCore.Counter(FarLeaseCore.DHh));
        Eq("counter unsafe", FarLeaseCore.Unsafe, FarLeaseCore.Counter(FarLeaseCore.DUnsafe));
        Eq("counter keep", -1, FarLeaseCore.Counter(FarLeaseCore.Keep));

        // cap: F2 alone 4 hidden or fading; with F4 leased scene Sims count; 8 once groups are on
        Eq("room 3", true, FarLeaseCore.Room(3, 9, false, false));
        Eq("room 4", false, FarLeaseCore.Room(4, 0, false, false));
        Eq("room lease 2+1", true, FarLeaseCore.Room(2, 1, true, false));
        Eq("room lease 2+2", false, FarLeaseCore.Room(2, 2, true, false));
        Eq("room group 7", true, FarLeaseCore.Room(7, 0, false, true));
        Eq("room group 4+4", false, FarLeaseCore.Room(4, 4, true, true));
        Eq("room group 5+2", true, FarLeaseCore.Room(5, 2, true, true));

        // back list: per lot, newest first, one entry per Sim, at most 32
        FarLeaseCore.Back b = new FarLeaseCore.Back();
        b.Note(1, 10); b.Note(2, 20); b.Note(1, 11);
        List<ulong> l1 = b.Of(1);
        Eq("back lot 1 count", 2, l1.Count);
        Eq("back newest first", 11UL, l1[0]);
        Eq("back other lot", 1, b.Of(2).Count);
        b.Note(2, 10);
        Eq("back moved", 1, b.Of(1).Count);
        Eq("back once", 3, b.Count);
        b.Forget(20);
        Eq("back forget", 1, b.Of(2).Count);
        for (ulong i = 100; i < 140; i++) b.Note(3, i);
        Eq("back capped", FarLeaseCore.kBackMax, b.Count);
        Eq("back cap keeps newest", 139UL, b.Of(3)[0]);
        Eq("back cap drops oldest", 0, b.Of(1).Count);
        b.Clear();
        Eq("back clear", 0, b.Count);

        // member rules: scope first, then kind, role, far, away, school (children and teens), busy
        Eq("member ok", FarGroupCore.ROk, R(false, FarGroupCore.AAdult, false, false));
        Eq("member scope", FarGroupCore.RScope, FarGroupCore.Refuse(true, true, FarGroupCore.AAdult, false, false, false, false, true, false, false, false, false, false));
        Eq("member toddler", FarGroupCore.RKind, R(false, FarGroupCore.ABabyToddler, false, false));
        Eq("member pet", FarGroupCore.RKind, FarGroupCore.Refuse(false, false, FarGroupCore.AAdult, false, false, false, false, true, false, false, false, false, false));
        Eq("member occult", FarGroupCore.RKind, FarGroupCore.Refuse(false, true, FarGroupCore.AAdult, true, false, false, false, true, false, false, false, false, false));
        Eq("member role", FarGroupCore.RRole, FarGroupCore.Refuse(false, true, FarGroupCore.AAdult, false, true, false, false, true, false, false, false, false, false));
        Eq("member body", FarGroupCore.RFar, FarGroupCore.Refuse(false, true, FarGroupCore.AAdult, false, false, true, false, true, false, false, false, false, false));
        Eq("member odd", FarGroupCore.RFar, FarGroupCore.Refuse(false, true, FarGroupCore.AAdult, false, false, false, true, true, false, false, false, false, false));
        Eq("member not far", FarGroupCore.RFar, FarGroupCore.Refuse(false, true, FarGroupCore.AAdult, false, false, false, false, false, false, false, false, false, false));
        Eq("member away", FarGroupCore.RAway, FarGroupCore.Refuse(false, true, FarGroupCore.AAdult, false, false, false, false, true, true, false, false, false, false));
        Eq("member home pages in", FarGroupCore.RAway, FarGroupCore.Refuse(false, true, FarGroupCore.AAdult, false, false, false, false, true, false, true, false, false, false));
        Eq("child at school", FarGroupCore.RSchool, R(true, FarGroupCore.AChild, false, false));
        Eq("teen at school", FarGroupCore.RSchool, R(true, FarGroupCore.ATeen, false, false));
        Eq("child after school", FarGroupCore.ROk, R(false, FarGroupCore.AChild, false, false));
        Eq("adult school flag ignored", FarGroupCore.ROk, R(true, FarGroupCore.AAdult, false, false));
        Eq("elder ok", FarGroupCore.ROk, R(false, FarGroupCore.AElder, false, false));
        Eq("member busy", FarGroupCore.RBusy, R(false, FarGroupCore.AAdult, true, false));
        Eq("member used", FarGroupCore.RBusy, R(false, FarGroupCore.AAdult, false, true));

        // member spot: on the lead's lot, not the household's home lot, 1-4 m from the lead, 3 m clear of household Sims
        Eq("spot ok", true, FarGroupCore.SpotOk(true, false, 200, int.MaxValue));
        Eq("spot off lot", false, FarGroupCore.SpotOk(false, false, 200, int.MaxValue));
        Eq("spot home lot", false, FarGroupCore.SpotOk(true, true, 200, int.MaxValue));
        Eq("spot too near", false, FarGroupCore.SpotOk(true, false, 99, int.MaxValue));
        Eq("spot 1 m", true, FarGroupCore.SpotOk(true, false, 100, int.MaxValue));
        Eq("spot 4 m", true, FarGroupCore.SpotOk(true, false, 400, int.MaxValue));
        Eq("spot too far", false, FarGroupCore.SpotOk(true, false, 401, int.MaxValue));
        Eq("spot beside household", false, FarGroupCore.SpotOk(true, false, 200, 299));
        Eq("spot 3 m from household", true, FarGroupCore.SpotOk(true, false, 200, 300));

        // a pending group asks while its lead is F2's, for 6 real s, up to 2 members, while candidates are left
        Eq("asks", true, FarGroupCore.StillAsks(true, 0, 0, true));
        Eq("asks 5.9 s", true, FarGroupCore.StillAsks(true, 59 * S / 10, 1, true));
        Eq("expired 6 s", false, FarGroupCore.StillAsks(true, 6 * S, 0, true));
        Eq("lead gone", false, FarGroupCore.StillAsks(false, 0, 0, true));
        Eq("two built", false, FarGroupCore.StillAsks(true, 0, 2, true));
        Eq("no candidates", false, FarGroupCore.StillAsks(true, 0, 0, false));
        Eq("clock back", false, FarGroupCore.StillAsks(true, -1, 0, true));

        // order: household first, then friends by liking, then id; one entry per Sim (household wins)
        List<FarGroupCore.Cand> cs = new List<FarGroupCore.Cand>();
        cs.Add(new FarGroupCore.Cand(5, FarGroupCore.RFriend, 40));
        cs.Add(new FarGroupCore.Cand(6, FarGroupCore.RFriend, 90));
        cs.Add(new FarGroupCore.Cand(9, FarGroupCore.RHousehold, 0));
        cs.Add(new FarGroupCore.Cand(7, FarGroupCore.RFriend, 90));
        cs.Add(new FarGroupCore.Cand(9, FarGroupCore.RFriend, 10));
        List<ulong> o = FarGroupCore.Order(cs);
        Eq("order count", 4, o.Count);
        Eq("order household first", 9UL, o[0]);
        Eq("order liking", 6UL, o[1]);
        Eq("order tie by id", 7UL, o[2]);
        Eq("order last", 5UL, o[3]);
        Eq("age counter child", FarGroupCore.Child, FarGroupCore.AgeCounter(FarGroupCore.AChild));
        Eq("age counter adult", -1, FarGroupCore.AgeCounter(FarGroupCore.AAdult));

        // lines
        k.K[FarLeaseCore.Taken] = 3;
        string ll = k.Line("sum", 2);
        Eq("lease line", true, ll.StartsWith("farscenelease: sum leased=0 walkers=0 taken=3 ") && ll.EndsWith(" live=2"));
        FarGroupCore g = new FarGroupCore();
        g.K[FarGroupCore.Groups2] = 1;
        string gl = g.Line("sum", 1);
        Eq("group line", true, gl.StartsWith("farscenegroup: sum pending=1 groups=0 members=0 groups2=1 ") && gl.Contains(" schoolCast=0 player=0 errors=0"));
        k.Clear(); g.Clear();
        Eq("clear", 0L, k.K[FarLeaseCore.Taken] + g.K[FarGroupCore.Groups2]);

    {
        FarLeaseCore core = new FarLeaseCore();
        FarLeaseCore.Clock p = new FarLeaseCore.Clock();
        Eq("first round is no gap", false, core.Resumed(0));
        Step(p, false, Far, false, 0);
        Eq("1 s later is no gap", false, core.Resumed(1 * S));
        Eq("after a 60 s pause", true, core.Resumed(61 * S));
        p.Reset();
        Eq("pause not counted as unseen", FarLeaseCore.Keep, Step(p, false, Far, true, 61 * S));
    }

        Console.WriteLine(sFail == 0 ? "farlease selftest: PASS" : "farlease selftest: " + sFail + " FAILED");
        return sFail == 0 ? 0 : 1;
    }

    static int R(bool school, int age, bool busy, bool used)
    {
        return FarGroupCore.Refuse(false, true, age, false, false, false, false, true, false, false, school, busy, used);
    }
}

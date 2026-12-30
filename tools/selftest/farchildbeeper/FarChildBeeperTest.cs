// Offline self-check of the far take of children and beeper careers (mods/ts3fixes/src/FarChildBeeperCore.cs, docs/1041 §3-§4).
using System;
using Ts3Fixes;
using C = Ts3Fixes.FarChildBeeperCore;

static class FarChildBeeperTest
{
    static int fails, n;
    static void Check(bool ok, string what) { n++; if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // ChildBase: switch, age, human, ghost, Hook A
        Check(C.ChildBase(true, true, true, false, true) == C.COk, "child: taken with the switch, human, no ghost, Hook A");
        Check(C.ChildBase(false, true, true, false, true) == C.CNo, "child: switch off refuses (today's rule)");
        Check(C.ChildBase(true, false, true, false, true) == C.CNo, "child: not a child is not this term's");
        Check(C.ChildBase(true, true, false, false, true) == C.CNo, "child: not human (or plumbot) refused");
        Check(C.ChildBase(true, true, true, true, true) == C.CGhost, "child: ghost refused");
        Check(C.ChildBase(true, true, true, false, false) == C.CNoHook, "child: refused without Hook A");
        Check(C.ChildBase(true, true, true, true, false) == C.CGhost, "child: ghost named before Hook A");

        // ChildTies: C4 classmate friend, C8 daycare, C9 service, home school
        Check(C.ChildTies(false, false, false, false) == C.COk, "ties: none");
        Check(C.ChildTies(true, false, false, false) == C.CClassmate, "ties: classmate friend of a household child");
        Check(C.ChildTies(false, true, false, false) == C.CDaycare, "ties: active-household daycare");
        Check(C.ChildTies(false, false, true, false) == C.CService, "ties: service Sim on the home lot");
        Check(C.ChildTies(false, false, false, true) == C.CSchoolModded, "ties: home school (another assembly)");
        Check(C.ChildTies(true, true, true, true) == C.CClassmate && C.ChildTies(false, true, true, true) == C.CDaycare
            && C.ChildTies(false, false, true, true) == C.CService, "ties: first reason named");

        // C10 curfew, EA tuning 22 -> 6 across midnight
        Check(C.InCurfew(23f, 22f, 6f) && C.InCurfew(22f, 22f, 6f) && C.InCurfew(0f, 22f, 6f) && C.InCurfew(5.9f, 22f, 6f), "curfew: 22..6 inside");
        Check(!C.InCurfew(6f, 22f, 6f) && !C.InCurfew(12f, 22f, 6f) && !C.InCurfew(21.9f, 22f, 6f), "curfew: 22..6 outside, end hour outside");
        Check(C.InCurfew(1f, 1f, 5f) && C.InCurfew(4.9f, 1f, 5f) && !C.InCurfew(5f, 1f, 5f) && !C.InCurfew(0.5f, 1f, 5f) && !C.InCurfew(23f, 1f, 5f), "curfew: same-day window");
        Check(!C.InCurfew(3f, 4f, 4f), "curfew: empty window");
        Check(C.CurfewHome(true, true, true, false), "curfew home: child, curfew, spot off home");
        Check(!C.CurfewHome(false, true, true, false), "curfew home: switch off keeps its spot");
        Check(!C.CurfewHome(true, false, true, false), "curfew home: not a child");
        Check(!C.CurfewHome(true, true, false, false), "curfew home: outside curfew keeps its spot");
        Check(!C.CurfewHome(true, true, true, true), "curfew home: spot already at home");

        // BeeperTake
        Check(C.BeeperTake(true, true, true, false, false) == C.BOk && C.BeeperTake(true, true, true, false, true) == C.BOk, "beeper: no page, taken anywhere");
        Check(C.BeeperTake(false, true, true, false, true) == C.BOff, "beeper: switch off refuses (today's rule)");
        Check(C.BeeperTake(true, false, true, false, true) == C.BFields, "beeper: a field not resolved refuses");
        Check(C.BeeperTake(true, true, false, false, true) == C.BNoHook, "beeper: refused without Hook A");
        Check(C.BeeperTake(true, true, true, true, true) == C.BOk, "beeper: page at a take site: taken (B1 closes it)");
        Check(C.BeeperTake(true, true, true, true, false) == C.BPage, "beeper: page held at load / save: refused");
        Check(C.BeeperTake(true, false, false, true, false) == C.BFields, "beeper: fields named first");

        // AtTake (B1 + B6)
        Check(C.AtTake(false, true, true, true, true, true) == C.WMust0, "at take: household / selected / unknown scope: nothing written");
        Check(C.AtTake(true, true, false, false, false, false) == 0, "at take: idle doctor, nothing to write");
        Check(C.AtTake(true, false, true, false, false, false) == C.WFlags, "at take: cop page running: flags closed");
        Check(C.AtTake(true, false, false, true, false, false) == C.WFlags, "at take: punish alone: flags closed");
        Check(C.AtTake(true, false, false, false, true, true) == 0, "at take: a cop has no lot listener or emergency handle");
        Check(C.AtTake(true, true, false, false, true, false) == C.WListener, "at take: doctor lot listener removed");
        Check(C.AtTake(true, true, false, false, false, true) == C.WHandle, "at take: doctor emergency handle cleared");
        Check(C.AtTake(true, true, true, true, true, true) == (C.WFlags | C.WListener | C.WHandle), "at take: doctor, all three");

        // B5, B4 / C1
        Check(C.BeeperLost(true, true, true), "beeper lost: taken, field set, object destroyed");
        Check(!C.BeeperLost(true, true, false), "beeper lost: object alive");
        Check(!C.BeeperLost(false, true, true), "beeper lost: not one of our takes");
        Check(!C.BeeperLost(true, false, true), "beeper lost: no beeper (level without one)");
        Check(C.LeaveToEa(true, true) && !C.LeaveToEa(false, true) && !C.LeaveToEa(true, false), "nosim: switch and list both needed");

        Console.WriteLine(fails == 0 ? "farchildbeeper selftest: all " + n + " checks passed" : "farchildbeeper selftest: " + fails + " of " + n + " check(s) FAILED");
        return fails == 0 ? 0 : 1;
    }
}

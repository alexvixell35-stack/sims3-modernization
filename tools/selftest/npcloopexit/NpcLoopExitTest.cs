using System;
using Ts3Fixes;

// Offline self-check of NpcLoopExitCore (docs/719).
static class NpcLoopExitTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    const int Zero = 0, Auto = 1, NonCrit = 2, User = 3;  // InteractionPriorityLevel order

    static void Main()
    {
        // EA's 3 h test without its local-autonomy term
        Check(NpcLoopExitCore.EaTimeoutDue(true, User, Auto, true, false, 3.1, 3.0), "autonomous flag, FunExit, past 3 h: due");
        Check(NpcLoopExitCore.EaTimeoutDue(false, Auto, Auto, false, true, 3.1, 3.0), "priority Autonomous, StressExit: due");
        Check(NpcLoopExitCore.EaTimeoutDue(false, Zero, Auto, true, true, 5, 3.0), "priority Zero: due");
        Check(!NpcLoopExitCore.EaTimeoutDue(false, NonCrit, Auto, true, false, 9, 3.0), "situation push (NonCriticalNPCBehavior): EA keeps it");
        Check(!NpcLoopExitCore.EaTimeoutDue(false, User, Auto, true, false, 9, 3.0), "user directed: EA keeps it");
        Check(!NpcLoopExitCore.EaTimeoutDue(true, Auto, Auto, false, false, 9, 3.0), "no FunExit / StressExit: EA keeps it");
        Check(!NpcLoopExitCore.EaTimeoutDue(true, Auto, Auto, true, false, 3.0, 3.0), "exactly 3 h: not yet (EA's >)");

        // npcloopexit decision
        Check(NpcLoopExitCore.Decide(true, true, false, true) == NpcLoopExitCore.kRefresh, "due, flag local, NPC, on: re-read");
        Check(NpcLoopExitCore.Decide(true, true, true, true) == NpcLoopExitCore.kExempt, "household / selected: EA's flag");
        Check(NpcLoopExitCore.Decide(true, true, false, false) == NpcLoopExitCore.kEa, "switch off: EA");
        Check(NpcLoopExitCore.Decide(true, false, false, true) == NpcLoopExitCore.kEa, "flag already off: EA's exit fires by itself");
        Check(NpcLoopExitCore.Decide(false, true, false, true) == NpcLoopExitCore.kEa, "not due: untouched");

        // npcstallend diagnostic
        Check(NpcLoopExitCore.Why(false, true, Auto, Auto, true, true, 4, 3, true, false) == NpcLoopExitCore.kWhyNoTuning, "no tuning first");
        Check(NpcLoopExitCore.Why(true, false, NonCrit, Auto, true, false, 4, 3, true, false) == NpcLoopExitCore.kWhyPriority, "situation priority");
        Check(NpcLoopExitCore.Why(true, true, Auto, Auto, false, false, 4, 3, true, false) == NpcLoopExitCore.kWhyNoExit, "no exit flags");
        Check(NpcLoopExitCore.Why(true, true, Auto, Auto, true, false, 2, 3, true, false) == NpcLoopExitCore.kWhyYoung, "instance under 3 h");
        Check(NpcLoopExitCore.Why(true, true, Auto, Auto, true, false, 4, 3, false, false) == NpcLoopExitCore.kWhyFlagOff, "flag off: loop skips UpdateLoop");
        Check(NpcLoopExitCore.Why(true, true, Auto, Auto, true, false, 4, 3, true, true) == NpcLoopExitCore.kWhyOnScreen, "on screen now");
        Check(NpcLoopExitCore.Why(true, true, Auto, Auto, true, false, 4, 3, true, false) == NpcLoopExitCore.kWhyStale, "stale flag (the fix's case)");
        Check(NpcLoopExitCore.WhyName(NpcLoopExitCore.kWhyStale).Contains("stale") && NpcLoopExitCore.WhyName(99) == "?", "names");

        // posturecastguard
        Check(NpcLoopExitCore.SeatCase(true, false), "sitting, not a SittingPosture (pool bar): the cast would be null");
        Check(!NpcLoopExitCore.SeatCase(true, true), "chair: EA");
        Check(!NpcLoopExitCore.SeatCase(false, false), "standing: EA's other branch");
        Check(NpcLoopExitCore.BrainCase(false, false, true, false), "brain power at a pool bar: the cast branch");
        Check(!NpcLoopExitCore.BrainCase(true, false, true, false), "relaxing first: EA");
        Check(!NpcLoopExitCore.BrainCase(false, true, true, false), "lounging first: EA");
        Check(NpcLoopExitCore.Scope(true, false, true, false) == NpcLoopExitCore.kGuard, "NPC, on: guard");
        Check(NpcLoopExitCore.Scope(true, true, true, false) == NpcLoopExitCore.kExempt, "household, hh off: EA");
        Check(NpcLoopExitCore.Scope(true, true, true, true) == NpcLoopExitCore.kGuard, "household, hh on: guard");
        Check(NpcLoopExitCore.Scope(true, true, false, true) == NpcLoopExitCore.kEa, "hh alone does nothing");
        Check(NpcLoopExitCore.Scope(false, false, true, true) == NpcLoopExitCore.kEa, "case not seen: EA");

        Console.WriteLine(sFails == 0 ? "npcloopexit selftest: ok" : "npcloopexit selftest: " + sFails + " failures");
        if (sFails != 0) Environment.Exit(1);
    }
}

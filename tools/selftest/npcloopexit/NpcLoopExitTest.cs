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

        // npcstallendlog (docs/719 §9): EA's CancelNthInteraction path, the Default mask, the follow-up verdict, tokens.
        // Hand mutants (each makes at least one line below FAIL): CancelPath `&&` -> `||` (a running unlocked head reads as
        // deferred); dropping `transitionOpen`; kExitDefault without the `~` (CanceledByScript unseen); StepVerdict `<` -> `<=`
        // (10.0 min still waits); KeepToken without the cap test.
        Check(NpcLoopExitCore.CancelPath(true, true, true, false) == NpcLoopExitCore.kCancelDeferred, "running head, lock held: deferred");
        Check(NpcLoopExitCore.CancelPath(true, true, false, true) == NpcLoopExitCore.kCancelDeferred, "running head, transition open: deferred");
        Check(NpcLoopExitCore.CancelPath(true, true, false, false) == NpcLoopExitCore.kCancelRemoved, "running head, no lock, no transition: removed");
        Check(NpcLoopExitCore.CancelPath(true, false, true, true) == NpcLoopExitCore.kCancelRemoved, "queued, not running: removed");
        Check(NpcLoopExitCore.CancelPath(false, false, false, false) == NpcLoopExitCore.kCancelNotQueued, "not queued");
        Check(NpcLoopExitCore.LoopSees(0x200), "CanceledByScript is in ExitReason.Default");
        Check(NpcLoopExitCore.LoopSees(0x20) && NpcLoopExitCore.LoopSees(0x40), "UserCanceled, Finished are in Default");
        Check(!NpcLoopExitCore.LoopSees(0x4000 | 0x20000 | 0x40000 | 0x100000 | 0x400000), "the five bits Default leaves out");
        Check(!NpcLoopExitCore.LoopSees(0), "no exit reason");
        Check(NpcLoopExitCore.StepVerdict(false, 1, 10, 0) == NpcLoopExitCore.kStepTook, "head changed: took");
        Check(NpcLoopExitCore.StepVerdict(true, 9.9, 10, 0x200) == NpcLoopExitCore.kStepWait, "same head before the window: wait");
        Check(NpcLoopExitCore.StepVerdict(true, 10, 10, 0x200) == NpcLoopExitCore.kStepStuckSet, "same head at 10 min, reason set");
        Check(NpcLoopExitCore.StepVerdict(true, 10, 10, 0) == NpcLoopExitCore.kStepStuckCleared, "same head at 10 min, reason cleared");
        Check(NpcLoopExitCore.StepVerdict(true, 10, 10, 0x40000) == NpcLoopExitCore.kStepStuckCleared, "only a bit Default ignores: cleared");
        Check(NpcLoopExitCore.KeepToken("a", "b", 0, 12) && !NpcLoopExitCore.KeepToken("a", "a", 0, 12), "keep changes only");
        Check(!NpcLoopExitCore.KeepToken("a", "b", 12, 12) && !NpcLoopExitCore.KeepToken("a", null, 0, 12), "cap, null");

        // npcstallendlog late follow (docs/719 §10): the phase of EA's Run after the loop, the late verdict.
        // Hand mutants (each makes at least one line below FAIL): WorkOutPhase `switches > 0` -> `switches >= 0` (the entry
        // reads as the exit request); WorkOutPhase without the `started` test; InstrumentPhase `stopPending ? "play" : "start"`
        // swapped; InstrumentPhase `listeners > 0` -> `>= 0`; LateVerdict `<` -> `<=` (the cap minute still waits);
        // LateVerdict without the `!sameHead` test.
        Check(NpcLoopExitCore.WorkOutPhase(false, false, 0, false) == "pre", "work out: before StandardEntry (line, route)");
        Check(NpcLoopExitCore.WorkOutPhase(true, false, 0, false) == "enter", "work out: entered, clock not started, no switch");
        Check(NpcLoopExitCore.WorkOutPhase(true, true, 0, false) == "loop" && NpcLoopExitCore.WorkOutPhase(true, true, 18, false) == "loop", "work out: loop");
        Check(NpcLoopExitCore.WorkOutPhase(true, false, 18, false) == "exitanim", "work out: clock back to 0 after switches = the exit request");
        Check(NpcLoopExitCore.WorkOutPhase(true, false, 18, true) == "exiting" && NpcLoopExitCore.WorkOutPhase(true, true, 1, true) == "exiting", "work out: StandardExit called");
        Check(NpcLoopExitCore.InstrumentPhase(true, true, 0) == "play" && NpcLoopExitCore.InstrumentPhase(true, true, 3) == "play", "instrument: playing");
        Check(NpcLoopExitCore.InstrumentPhase(true, false, 0) == "start", "instrument: before StartPlaying");
        Check(NpcLoopExitCore.InstrumentPhase(false, true, 2) == "stopwait", "instrument: inside StopPlaying (RemoveJammer)");
        Check(NpcLoopExitCore.InstrumentPhase(false, false, 2) == "watcherwait", "instrument: waiting for the watchers");
        Check(NpcLoopExitCore.InstrumentPhase(false, false, 0) == "idle", "instrument: no listeners left");
        Check(NpcLoopExitCore.LateVerdict(false, 11, 1440) == NpcLoopExitCore.kLateLeft && NpcLoopExitCore.LateVerdict(false, 2000, 1440) == NpcLoopExitCore.kLateLeft, "late: head changed");
        Check(NpcLoopExitCore.LateVerdict(true, 1439.9, 1440) == NpcLoopExitCore.kLateWait, "late: same head under the cap");
        Check(NpcLoopExitCore.LateVerdict(true, 1440, 1440) == NpcLoopExitCore.kLateStill, "late: same head at the cap");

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

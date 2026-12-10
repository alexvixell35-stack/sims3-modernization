using System;
using Ts3Fixes;

// Offline self-check of TendSkipCore and TendClipCore (docs/895): tendskip, tendclip, fridgeskip, rakeskip.
static class TendSkipTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // scope: hh gated by the base switch
        Check(TendSkipCore.Decide(false, false, false) == TendSkipCore.kWould, "both off: would");
        Check(TendSkipCore.Decide(false, true, true) == TendSkipCore.kWould, "hh alone does nothing: would");
        Check(TendSkipCore.Decide(true, false, false) == TendSkipCore.kGo, "base on: NPC goes");
        Check(TendSkipCore.Decide(true, false, true) == TendSkipCore.kExempt, "base on, hh off: household exempt");
        Check(TendSkipCore.Decide(true, true, true) == TendSkipCore.kGo, "both on: household goes");

        TendSkipCore m = new TendSkipCore();
        Check(!m.Skip(1, 7, 9), "nothing remembered: no skip");
        Check(!m.Failed(0, 7, 9) && !m.Failed(1, 0, 9) && !m.Failed(1, 7, 0) && m.Count == 0, "no ids: not stored");
        Check(m.Failed(1, 7, 9) && m.Count == 1, "failure stored");
        Check(m.Skip(1, 7, 9), "same run, same plant: skipped");
        Check(m.Skip(1, 7, 9), "a third chore on it: skipped again");
        Check(!m.Skip(1, 7, 10), "same run, another plant: planned");
        Check(!m.Skip(2, 7, 9), "another Sim: planned");
        Check(!m.Skip(1, 8, 9) && m.Count == 0, "another run: planned, record dropped");
        m.Failed(1, 7, 9);
        m.Reached(1, 7, 10);
        Check(m.Skip(1, 7, 9), "reaching another plant keeps the record");
        m.Reached(1, 7, 9);
        Check(!m.Skip(1, 7, 9) && m.Count == 0, "reached (our rules rescued it): forgotten");
        m.Failed(1, 7, 9);
        m.Failed(1, 7, 11);
        Check(m.Skip(1, 7, 9) && m.Skip(1, 7, 11) && m.Count == 1, "two failures of one Sim and run: both remembered");
        ulong[] f = new ulong[TendSkipCore.kPerSim];
        Check(m.Failures(1, 7, f) == 2 && f[0] == 9 && f[1] == 11 && m.Failures(1, 8, f) == 0 && m.Failures(2, 7, f) == 0, "failures listed per Sim and run");
        for (ulong o = 20; o < 20 + TendSkipCore.kPerSim; o++) m.Failed(1, 7, o);
        Check(!m.Skip(1, 7, 9) && !m.Skip(1, 7, 11) && m.Skip(1, 7, 20 + TendSkipCore.kPerSim - 1), "bounded per Sim: the oldest goes first");
        Check(m.Failed(1, 7, 20 + TendSkipCore.kPerSim - 1) && m.Failures(1, 7, f) == TendSkipCore.kPerSim, "a repeat failure is not stored twice");
        m.Failed(1, 9, 5);
        Check(m.Skip(1, 9, 5) && !m.Skip(1, 9, 20) && m.Failures(1, 9, f) == 1, "a new run starts an empty list");

        // rakeskip keys and scope
        Check(TendSkipCore.TileKey(0, 0, 0, 0) != 0, "tile key never 0");
        Check(TendSkipCore.TileKey(5, 1, 2, 0) != TendSkipCore.TileKey(5, 2, 1, 0) && TendSkipCore.TileKey(5, 1, 2, 0) != TendSkipCore.TileKey(5, 1, 2, 1)
            && TendSkipCore.TileKey(5, 1, 2, 0) != TendSkipCore.TileKey(6, 1, 2, 0) && TendSkipCore.TileKey(5, 1, 2, 0) == TendSkipCore.TileKey(5, 1, 2, 0), "tile keys differ by tile, level and lot");
        Check(TendSkipCore.HourScope(0, 100) == 1 && TendSkipCore.HourScope(99, 100) == 1 && TendSkipCore.HourScope(100, 100) == 2 && TendSkipCore.HourScope(5, 0) == 1, "hour scope, 1-based");

        // tendclip rules
        Check(TendClipCore.Scope(true, false, false, false) == HhSharedCore.kWould && TendClipCore.Scope(true, true, false, true) == HhSharedCore.kWould, "tendclip off (hh alone too): would");
        Check(TendClipCore.Scope(true, false, true, false) == HhSharedCore.kGo && TendClipCore.Scope(true, true, true, false) == HhSharedCore.kExempt
            && TendClipCore.Scope(true, true, true, true) == HhSharedCore.kGo && TendClipCore.Scope(false, false, true, true) == HhSharedCore.kExempt, "tendclip scope: NPC, household with hh, humans only");
        Check(TendClipCore.Ignorable(false, false, false, false, true, false, 0), "a plain object may be ignored");
        Check(!TendClipCore.Ignorable(true, false, false, false, true, false, 0) && !TendClipCore.Ignorable(false, true, false, false, true, false, 0)
            && !TendClipCore.Ignorable(false, false, true, false, true, false, 0) && !TendClipCore.Ignorable(false, false, false, true, true, false, 0)
            && !TendClipCore.Ignorable(false, false, false, false, false, false, 0) && !TendClipCore.Ignorable(false, false, false, false, true, true, 0)
            && !TendClipCore.Ignorable(false, false, false, false, true, false, TendClipCore.kMaxIgnored), "never a Sim, the plant, a portal, a crib, an object out of the world, twice or past the cap");
        Check(TendClipCore.EndOk(0.8f, 0.1f, false, false) && TendClipCore.EndOk(TendClipCore.kEndMax, -0.5f, false, false), "an end on the tending ring");
        Check(!TendClipCore.EndOk(TendClipCore.kEndMax + 0.1f, 0f, false, false) && !TendClipCore.EndOk(0.8f, 1.5f, false, false) && !TendClipCore.EndOk(0.8f, 0f, true, false)
            && !TendClipCore.EndOk(0.8f, 0f, false, true), "never off the ring, another level, on a Sim or in a crib");
        Check(TendClipCore.Step(true, false, false) == TendClipCore.kGrace && TendClipCore.Step(false, true, true) == TendClipCore.kClip
            && TendClipCore.Step(false, true, false) == TendClipCore.kKeep && TendClipCore.Step(false, false, true) == TendClipCore.kKeep, "steps: grace, clip, else EA");

        // choreclip rules (args: slotRoute, rakeJig, fire, floor, small, plant, toy, firePit)
        Check(ChoreClipCore.Kind(false, false, false, true, false, false, false, false) == ChoreClipCore.kFloor
            && ChoreClipCore.Kind(false, false, false, false, true, false, false, false) == ChoreClipCore.kSmall
            && ChoreClipCore.Kind(false, false, false, false, false, false, true, false) == ChoreClipCore.kSmall
            && ChoreClipCore.Kind(false, false, false, false, false, false, false, true) == ChoreClipCore.kFirePit
            && ChoreClipCore.Kind(true, true, false, false, false, false, false, false) == ChoreClipCore.kRake, "choreclip kinds: mop, pick-up, toy, fire pit, the rake's jig");
        Check(ChoreClipCore.Kind(true, false, false, true, true, false, true, true) == ChoreClipCore.kNone, "a routing-slot route stays blockeduse's");
        Check(ChoreClipCore.Kind(false, true, false, false, false, false, false, false) == ChoreClipCore.kNone, "a rake's ring route (not its jig's slot) is not choreclip's");
        Check(ChoreClipCore.Kind(false, false, false, false, true, true, false, false) == ChoreClipCore.kNone && ChoreClipCore.Kind(false, false, true, false, false, false, false, true) == ChoreClipCore.kNone
            && ChoreClipCore.Kind(false, false, false, false, false, false, false, false) == ChoreClipCore.kNone, "plants stay tendclip's, fires reachuse's, other chores nobody's");
        Check(ChoreClipCore.Scope(true, true, false, false, false) == HhSharedCore.kWould && ChoreClipCore.Scope(true, true, true, false, true) == HhSharedCore.kWould
            && ChoreClipCore.Scope(true, true, false, true, false) == HhSharedCore.kGo && ChoreClipCore.Scope(true, true, true, true, false) == HhSharedCore.kExempt
            && ChoreClipCore.Scope(true, true, true, true, true) == HhSharedCore.kGo && ChoreClipCore.Scope(true, false, false, true, true) == HhSharedCore.kExempt, "choreclip scope: hh only with the base switch, humans only");
        Check(ChoreClipCore.EndMax(ChoreClipCore.kFloor) == TendClipCore.kEndMax && ChoreClipCore.EndMax(ChoreClipCore.kRake) < 1f && ChoreClipCore.EndMax(ChoreClipCore.kNone) == 0f, "end bounds per kind");
        Check(ChoreClipCore.EndOk(0.3f, 0f, false, false, ChoreClipCore.EndMax(ChoreClipCore.kRake)) && !ChoreClipCore.EndOk(0.8f, 0f, false, false, ChoreClipCore.EndMax(ChoreClipCore.kRake))
            && !ChoreClipCore.EndOk(1f, 0f, false, true, 1.6f) && !ChoreClipCore.EndOk(1f, 1.2f, false, false, 1.6f), "the rake ends on its jig; never in a crib or on another level");
        Check(TendClipCore.EndOk(1f, 0f, false, false) == ChoreClipCore.EndOk(1f, 0f, false, false, TendClipCore.kEndMax), "tendclip's end test is the shared one");
        // 18 (FailedBecauseDestinationPortalLocked): an occupied lane end may be clipped, a lock for this Sim never (s2854)
        Check(TendClipCore.PortalLock(16, false, 0) == TendClipCore.kNotPortal && TendClipCore.PortalLock(18, false, 0) == TendClipCore.kLaneEnd, "18 with no lock is an occupied lane end");
        // a goal-step failure (10-15, 18) is followed by a probe plan before the next replan; a search's 16 and a success are not (docs/895 §9b)
        Check(TendClipCore.GoalStepFailure(18) && TendClipCore.GoalStepFailure(10) && TendClipCore.GoalStepFailure(15)
            && !TendClipCore.GoalStepFailure(16) && !TendClipCore.GoalStepFailure(1) && !TendClipCore.GoalStepFailure(17) && !TendClipCore.GoalStepFailure(2),
            "goal-step failures (10-15, 18) get the probe plan, a search's 16 does not");
        Check(TendClipCore.PortalLock(18, true, 0) == TendClipCore.kLocked && TendClipCore.PortalLock(18, false, 1) == TendClipCore.kLocked
            && TendClipCore.PortalLock(18, true, 2) == TendClipCore.kLocked, "a door rule (player lock, hidden room) or a privacy lock keeps the 18");
        Check(ChoreClipCore.PlanKind(18, TendClipCore.kLaneEnd) && !ChoreClipCore.PlanKind(18, TendClipCore.kLocked) && !ChoreClipCore.PlanKind(18, TendClipCore.kNotPortal),
            "choreclip takes an 18 only as an occupied lane end");
        Check(ChoreClipCore.PlanKind(10, TendClipCore.kNotPortal) && ChoreClipCore.PlanKind(14, 0) && ChoreClipCore.PlanKind(16, 0) && ChoreClipCore.PlanKind(17, 0)
            && !ChoreClipCore.PlanKind(3, 0) && !ChoreClipCore.PlanKind(11, 0), "reachuse's kinds stay; an aborted plan or a missing object stays EA's");

        TendSkipCore b = new TendSkipCore();
        for (ulong s = 1; s <= TendSkipCore.kMaxRecs + 5; s++) b.Failed(s, 3, 4);
        Check(b.Count <= TendSkipCore.kMaxRecs, "bounded table");

        if (sFails > 0) { Console.WriteLine("tendskip selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("tendskip selftest: ok");
    }
}

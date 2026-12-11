using System;
using Ts3Fixes;

// Offline self-check of TendSkipCore and TendClipCore (docs/895): tendskip, tendclip.
static class TendSkipTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    // docs/895 §2c: only the plant room's privacy counts for tendclip's 18 (EA's handler locks a portal into its owner's
    // room only); a bath in another room of the lot used to keep every plant route of the lot.
    static int PrivacyChecks(Func<int, int> pr, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL " + w); } };
        ck(!LanePlanClipCore.ReadsPrivacy(pr(4), 6), "a bath in room 6 does not lock a plant route into room 4");
        ck(LanePlanClipCore.ReadsPrivacy(pr(4), 4), "privacy in the plant's own room still locks it");
        ck(LanePlanClipCore.ReadsPrivacy(pr(0), 0) && !LanePlanClipCore.ReadsPrivacy(pr(0), 6), "room 0 (outside) is a room");
        ck(LanePlanClipCore.ReadsPrivacy(pr(-1), 6) && LanePlanClipCore.ReadsPrivacy(pr(-1), 0), "plant room unknown: every room counts (as before)");
        return f;
    }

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
        Check(TendClipCore.EndOk(1f, 0f, false, false) == TendClipCore.EndOk(1f, 0f, false, false, TendClipCore.kEndMax)
            && !TendClipCore.EndOk(1f, 0f, false, false, 0.5f), "the plant's end test is the engine's with the ring bound");
        Check(!TendClipCore.EndOk(0.8f, -1.5f, false, false) && !TendClipCore.EndOk(0.8f, -1.5f, false, false, TendClipCore.kEndMax), "a level below is another level too");
        Check(TendClipCore.Step(true, false, false) == TendClipCore.kGrace && TendClipCore.Step(false, true, true) == TendClipCore.kClip
            && TendClipCore.Step(false, true, false) == TendClipCore.kKeep && TendClipCore.Step(false, false, true) == TendClipCore.kKeep, "steps: grace, clip, else EA");

        // 18 (FailedBecauseDestinationPortalLocked): an occupied lane end may be clipped, a lock for this Sim never (s2854)
        Check(TendClipCore.PortalLock(16, false, 0) == TendClipCore.kNotPortal && TendClipCore.PortalLock(18, false, 0) == TendClipCore.kLaneEnd, "18 with no lock is an occupied lane end");
        // a goal-step failure (10-15, 18) is followed by a probe plan before the next replan; a search's 16 and a success are not (docs/895 §2b)
        Check(TendClipCore.GoalStepFailure(18) && TendClipCore.GoalStepFailure(10) && TendClipCore.GoalStepFailure(15)
            && !TendClipCore.GoalStepFailure(16) && !TendClipCore.GoalStepFailure(1) && !TendClipCore.GoalStepFailure(17) && !TendClipCore.GoalStepFailure(2),
            "goal-step failures (10-15, 18) get the probe plan, a search's 16 does not");
        Check(TendClipCore.PortalLock(18, true, 0) == TendClipCore.kLocked && TendClipCore.PortalLock(18, false, 1) == TendClipCore.kLocked
            && TendClipCore.PortalLock(18, true, 2) == TendClipCore.kLocked, "a door rule (player lock, hidden room) or a privacy lock keeps the 18");

        Check(PrivacyChecks(TendClipCore.PrivacyRoom, true) == 0, "PrivacyRoom");
        Func<int, int>[] mp = {
            r => LanePlanClipCore.kAnyRoom,                                   // the old lot-wide read
            r => r,                                                           // room unknown read as no room
            r => r <= 0 ? LanePlanClipCore.kAnyRoom : r,                      // room 0 dropped
            r => r < 0 ? LanePlanClipCore.kNoRoom : r,                        // room unknown: nothing counts
        };
        int caught = 0;
        for (int i = 0; i < mp.Length; i++) if (PrivacyChecks(mp[i], false) > 0) caught++; else Console.WriteLine("FAIL privacy mutant " + i + " not caught");
        Check(caught == mp.Length, "privacy mutants caught " + caught + "/" + mp.Length);

        TendSkipCore b = new TendSkipCore();
        for (ulong s = 1; s <= TendSkipCore.kMaxRecs + 5; s++) b.Failed(s, 3, 4);
        Check(b.Count <= TendSkipCore.kMaxRecs, "bounded table");

        // review 12-11 M4: the run key is a serial per instance (identity), never shared by two instances
        TendSkipCore k = new TendSkipCore();
        object i1 = new object(), i2 = new object();
        int r1 = k.RunOf(5, i1);
        Check(r1 != 0 && k.RunOf(5, i1) == r1, "same instance: same run");
        int r2 = k.RunOf(5, i2);
        Check(r2 != 0 && r2 != r1, "another instance of the same Sim: another run");
        Check(k.RunOf(5, i1) != r1, "back to the first instance: a new run (the record of the old one is gone anyway)");
        Check(k.RunOf(6, i2) != k.RunOf(5, i2), "runs are per Sim");
        Check(k.RunOf(0, i1) == 0 && k.RunOf(5, null) == 0, "no Sim or no instance: no run");
        k.Failed(5, k.RunOf(5, i2), 77);
        Check(k.Skip(5, k.RunOf(5, i2), 77) && !k.Skip(5, k.RunOf(5, new object()), 77), "a new instance never inherits the failed targets");
        GC.KeepAlive(i1); GC.KeepAlive(i2);

        if (sFails > 0) { Console.WriteLine("tendskip selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("tendskip selftest: ok (privacy mutants " + caught + "/" + mp.Length + ")");
    }
}

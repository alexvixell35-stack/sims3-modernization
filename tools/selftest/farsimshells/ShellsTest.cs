using System;
using Ts3Fixes;
#if SHADOW || CORRECT
using FM = Ts3Fixes.FarSimModel;
#endif

// Behaviour tests of the far-Sim / trip / clouding shells that had no selftest (docs/393 gap 9): FarSimShadow, FarSimCorrect,
// BoatTrip, FieldTripAdult, UnseenVisitTrip, CloudedTimePortal, CloudedHolderCheck, CloudedSpawnerSweep. One area per define so
// a mutant compiles only its own core (run.ts). Household, selected and unknown scope (unknown counts as household) have a case
// each that a mutation in run.ts must turn red.
static class ShellsTest
{
    static int sFail;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    static int Main()
    {
#if SHADOW
        // ---- FarSimShadowCore: FsExcl order (scope first) ----
        Eq(FM.XNone, FarSimShadowCore.Excl(delegate(int f) { return false; }), "excl: nothing holds = none");
        int[] want = { FM.XUnknownScope, FM.XUnknownScope, FM.XHousehold, FM.XSelected, FM.XUnknownScope, FM.XPet, FM.XNoHome,
            FM.XService, FM.XUnknownScope, FM.XSituation, FM.XPregnant, FM.XAgeUp, FM.XDying, FM.XTimedBuff, FM.XTie };
        for (int only = 0; only < FarSimShadowCore.kFacts; only++)
        {
            int o = only;
            Eq(want[o], FarSimShadowCore.Excl(delegate(int f) { return f == o; }), "excl: fact " + o + " alone");
        }
        // household with every later fact: still household; selected NPC that is also a pet: selected
        Eq(FM.XHousehold, FarSimShadowCore.Excl(delegate(int f) { return f >= FarSimShadowCore.FInActive; }), "excl: household wins over later facts");
        Eq(FM.XSelected, FarSimShadowCore.Excl(delegate(int f) { return f >= FarSimShadowCore.FSelected; }), "excl: selected wins over later facts");
        Eq(FM.XUnknownScope, FarSimShadowCore.Excl(delegate(int f) { return f >= FarSimShadowCore.FPlayer; }), "excl: IsPlayerSim (unknown scope) wins over later facts");
        // probes run in order and stop at the first true one (a later probe may assume the earlier ones false)
        int asked = 0;
        FarSimShadowCore.Excl(delegate(int f) { asked++; return f == FarSimShadowCore.FSelected; });
        Eq(FarSimShadowCore.FSelected + 1, asked, "excl: stops at the first true fact");
        asked = 0; FarSimShadowCore.Excl(delegate(int f) { asked++; return false; });
        Eq(FarSimShadowCore.kFacts, asked, "excl: every fact asked once, none past the table");
        // random fact sets against an if-chain reference; every set holding a scope fact (0-4) is a scope exclusion
        Random rnd = new Random(1208);
        for (int i = 0; i < 4000; i++)
        {
            bool[] b = new bool[FarSimShadowCore.kFacts];
            for (int j = 0; j < b.Length; j++) b[j] = rnd.Next(4) == 0;
            int got = FarSimShadowCore.Excl(delegate(int f) { return b[f]; });
            Eq(ShadowRef(b), got, "excl random " + i);
            if (b[0] || b[1] || b[2] || b[3] || b[4]) Eq(true, FM.ScopeExcl(got), "excl random scope " + i);   // household / selected / unknown never go far
        }
        Eq(false, FarSimShadowCore.DriftSkip(false, true, false), "drift: two far NPCs computed");
        Eq(true, FarSimShadowCore.DriftSkip(true, true, false), "drift: player self skipped");
        Eq(true, FarSimShadowCore.DriftSkip(false, true, true), "drift: player other skipped");
        Eq(true, FarSimShadowCore.DriftSkip(false, false, false), "drift: other not in the pass skipped");
        Eq(5, FarSimShadowCore.DriftDay0(5, 10, 7), "drift day0: window under max kept");
        Eq(4, FarSimShadowCore.DriftDay0(0, 10, 7), "drift day0: cut to max days");
        Eq(4, FarSimShadowCore.DriftDay0(3, 10, 7), "drift day0: exactly max cut");
        Eq(false, FarSimShadowCore.Far(FM.GoFarPending), "far: pending is not far");
        Eq(true, FarSimShadowCore.Far(FM.FarHome), "far: home");
        Eq(true, FarSimShadowCore.Far(FM.VisitProposed), "far: visit proposed");
        Eq(false, FarSimShadowCore.Far(FM.PendingLive), "far: pending live is not far");
        Eq(true, FarSimShadowCore.Promote(FM.FarHome, FM.XHousehold), "promote: far Sim now household");
        Eq(true, FarSimShadowCore.Promote(FM.GoFarPending, FM.XUnknownScope), "promote: unknown scope");
        Eq(true, FarSimShadowCore.Promote(FM.FarWork, FM.XSelected), "promote: selected");
        Eq(false, FarSimShadowCore.Promote(FM.FarHome, FM.XTie), "promote: a tie is not scope");
        Eq(false, FarSimShadowCore.Promote(FM.Live, FM.XHousehold), "promote: live record untouched");
        Eq(false, FarSimShadowCore.Promote(FM.Excluded, FM.XHousehold), "promote: excluded record untouched");
        Eq(true, FarSimShadowCore.Parked(true, false, false), "parked: rabbit hole");
        Eq(true, FarSimShadowCore.Parked(false, true, false), "parked: real lot nobody watches");
        Eq(false, FarSimShadowCore.Parked(false, true, true), "parked: household lot is not parked");
        Eq(false, FarSimShadowCore.Parked(false, false, false), "parked: street");
        Eq(true, FarSimShadowCore.SafeGate(false, FM.GoFarPending, false, true), "safe gate: pending, no trigger, on a lot");
        Eq(false, FarSimShadowCore.SafeGate(true, FM.GoFarPending, false, true), "safe gate: live driver");
        Eq(false, FarSimShadowCore.SafeGate(false, FM.FarHome, false, true), "safe gate: not pending");
        Eq(false, FarSimShadowCore.SafeGate(false, FM.GoFarPending, true, true), "safe gate: near trigger");
        Eq(false, FarSimShadowCore.SafeGate(false, FM.GoFarPending, false, false), "safe gate: no lot");
        Eq(true, FarSimShadowCore.SafePoint(true, false, true, false, false, false), "safe point: idle standing");
        Eq(false, FarSimShadowCore.SafePoint(false, false, true, false, false, false), "safe point: queue");
        Eq(false, FarSimShadowCore.SafePoint(true, true, true, false, false, false), "safe point: running");
        Eq(false, FarSimShadowCore.SafePoint(true, false, false, false, false, false), "safe point: not standing");
        Eq(false, FarSimShadowCore.SafePoint(true, false, true, true, false, false), "safe point: carried");
        Eq(false, FarSimShadowCore.SafePoint(true, false, true, false, true, false), "safe point: routing");
        Eq(false, FarSimShadowCore.SafePoint(true, false, true, false, false, true), "safe point: rabbit hole");
        Eq(true, FarSimShadowCore.TriggerLot(true, false, true, false), "trigger: household Sim's lot");
        Eq(false, FarSimShadowCore.TriggerLot(true, true, true, false), "trigger: camera lot alone is not a trigger");
        Eq(false, FarSimShadowCore.TriggerLot(false, false, true, false), "trigger: world lot");
        Eq(true, FarSimShadowCore.TriggerLot(false, true, false, true), "trigger: household home always");
        Eq(false, FarSimShadowCore.TriggerLot(true, false, false, false), "trigger: other lot");
        Eq(1, FarSimShadowCore.HomeArrival(false, true, true, false), "visit: NPC arrives on the home, counted");
        Eq(0, FarSimShadowCore.HomeArrival(false, true, true, true), "visit: already marked");
        Eq(-1, FarSimShadowCore.HomeArrival(false, true, false, true), "visit: left the home, mark dropped");
        Eq(0, FarSimShadowCore.HomeArrival(false, false, true, false), "visit: per-frame poll does not count");
        Eq(0, FarSimShadowCore.HomeArrival(true, true, true, false), "visit: household / selected / unknown scope never counted");
        Eq(-1, FarSimShadowCore.HomeArrival(true, false, false, true), "visit: scope drops the mark");
        Eq(360, FarSimShadowCore.WakeMin(false, 9f), "wake: no occupation = 6:00");
        Eq(540, FarSimShadowCore.WakeMin(true, 9f), "wake: occupation");
        Eq(1439, FarSimShadowCore.WakeMin(true, 1439f / 60f), "wake: last minute kept");
        Eq(0, FarSimShadowCore.WakeMin(true, 0f), "wake: midnight kept");
        Eq(360, FarSimShadowCore.WakeMin(true, 24f), "wake: 24:00 out of range");
        Eq(360, FarSimShadowCore.WakeMin(true, -1f), "wake: negative out of range");
        Eq(300, FarSimShadowCore.DistCm(9.0), "dist: 3 m");
        Eq(2000000000, FarSimShadowCore.DistCm(double.MaxValue), "dist: clamp");
        // ---- the stand-down lines (docs/handoff/far-standdown-1213.md): exact texts, read by queue rules and liveness-ratio.ts ----
        {
            long[] n = new long[FM.kCounters];
            n[FM.CHouseholdInFar] = 1; n[FM.CHhCaughtInFar] = 2; n[FM.CDriftHousehold] = 3; n[FM.COwnerConflict] = 4;
            Eq("farsim: stood down reason=clamp tick=108388 householdInFar=1 hhCaught=2 drift=3 ownerConflict=4 sims=2 more=5", FarSimShadowCore.DownHead("clamp", 108388, n, 2, 5), "stand-down head");
            int[] cs = { FM.CHouseholdInFar, FM.CHhCaughtInFar, FM.CDriftHousehold, FM.COwnerConflict };
            string[] names = { "householdInFar", "hhCaught", "drift", "ownerConflict" };
            for (int i = 0; i < 4; i++)
            {
                FM.Hit h = new FM.Hit(); h.Counter = cs[i]; h.Id = 77; h.State = FM.FarHome; h.Excl = FM.XUnknownScope; h.Via = "forced eaPush"; h.Tick = 9; h.Note = "name=A B fact=noAutonomy";
                Eq("farsim: stood down sim: counted=" + names[i] + " id=77 state=FarHome scope=unknownScope via=forced eaPush tick=9 name=A B fact=noAutonomy", FarSimShadowCore.DownSim(h), "stand-down sim line " + names[i]);
            }
            FM.Hit g = new FM.Hit(); g.Counter = FM.COwnerConflict; g.Id = 5; g.State = -1; g.Excl = FM.XNone; g.Via = "secondClaim"; g.Tick = 1;
            Eq("farsim: stood down sim: counted=ownerConflict id=5 state=noRecord scope=none via=secondClaim tick=1 name=?", FarSimShadowCore.DownSim(g), "stand-down sim line: no record, no note");
            g.Excl = FM.XHousehold; g.State = FM.PendingLive;
            Eq(true, FarSimShadowCore.DownSim(g).Contains(" state=PendingLive scope=household "), "stand-down sim line: household");
            Eq(FarSimShadowCore.kFacts, FarSimShadowCore.kFactName.Length, "one name per fact");
            Eq("noAutonomy", FarSimShadowCore.kFactName[FarSimShadowCore.FNoAutonomy], "fact name: no autonomy");
            Eq("activeHousehold", FarSimShadowCore.kFactName[FarSimShadowCore.FInActive], "fact name: household");
            Eq("selected", FarSimShadowCore.kFactName[FarSimShadowCore.FSelected], "fact name: selected");
            Eq("farsim: hour far=3 held=2 goFar=7 demotes=4 takes=1 stood=0", FarSimShadowCore.HourLine(3, 2, 7, 4, 1, false), "hour line");
            Eq(true, FarSimShadowCore.HourDue(true, 0, true), "hour line: every sim hour");
            Eq(true, FarSimShadowCore.HourDue(false, 1, false), "hour line: at the first far Sim");
            Eq(false, FarSimShadowCore.HourDue(false, 1, true), "hour line: the first far Sim once");
            Eq(false, FarSimShadowCore.HourDue(false, 0, false), "hour line: not without a far Sim");
            Eq("farsim: hour far=0 held=0 goFar=7 demotes=4 takes=1 stood=1", FarSimShadowCore.HourLine(0, 0, 7, 4, 1, true), "hour line, stood down");
        }
#endif
#if CORRECT
        Eq(true, FarSimCorrectCore.Candidate(true, true, true, false, false, false), "candidate: far NPC");
        Eq(false, FarSimCorrectCore.Candidate(true, true, true, true, false, false), "candidate: player (household / selected / unknown scope) never");
        Eq(false, FarSimCorrectCore.Candidate(false, true, true, false, false, false), "candidate: gone");
        Eq(false, FarSimCorrectCore.Candidate(true, false, true, false, false, false), "candidate: pet");
        Eq(false, FarSimCorrectCore.Candidate(true, true, false, false, false, false), "candidate: not in world");
        Eq(false, FarSimCorrectCore.Candidate(true, true, true, false, true, false), "candidate: rabbit hole");
        Eq(false, FarSimCorrectCore.Candidate(true, true, true, false, false, true), "candidate: parked");
        Eq("not far", FarSimCorrectCore.RefusedKey("not far (12 m)"), "key: cut");
        Eq("T1 refused (Live)", FarSimCorrectCore.RefusedKey("T1 refused (Live)"), "key: T1 keeps state");
        Eq("no live record (none)", FarSimCorrectCore.RefusedKey("no live record (none)"), "key: no record keeps state");
        Eq("excluded household", FarSimCorrectCore.RefusedKey("excluded household"), "key: no paren");
        Eq(" (x)", FarSimCorrectCore.RefusedKey(" (x)"), "key: paren at 0 kept");
        Eq(true, FarSimCorrectCore.Whole(0, 0, 0, 0, 0, 0), "whole: all zero");
        Eq(false, FarSimCorrectCore.Whole(1, 0, 0, 0, 0, 0), "whole: half built");
        Eq(false, FarSimCorrectCore.Whole(0, 1, 0, 0, 0, 0), "whole: 5177");
        Eq(false, FarSimCorrectCore.Whole(0, 0, 1, 0, 0, 0), "whole: 5207");
        Eq(false, FarSimCorrectCore.Whole(0, 0, 0, 1, 0, 0), "whole: 5218");
        Eq(false, FarSimCorrectCore.Whole(0, 0, 0, 0, 1, 0), "whole: 5219");
        Eq(false, FarSimCorrectCore.Whole(0, 0, 0, 0, 0, 1), "whole: household counters");
        Eq(true, FarSimCorrectCore.HouseholdOk(3, 3, true), "household: all refused");
        Eq(true, FarSimCorrectCore.HouseholdOk(1, 1, true), "household: a household of one");
        Eq(false, FarSimCorrectCore.HouseholdOk(3, 2, true), "household: one taken");
        Eq(false, FarSimCorrectCore.HouseholdOk(0, 0, true), "household: none seen");
        Eq(false, FarSimCorrectCore.HouseholdOk(3, 3, false), "household: counters");
        Eq(true, FarSimCorrectCore.HouseholdRefused(true, false, false), "household refused");
        Eq(false, FarSimCorrectCore.HouseholdRefused(false, false, false), "household forced far");
        Eq(false, FarSimCorrectCore.HouseholdRefused(true, true, false), "household parked anyway");
        Eq(false, FarSimCorrectCore.HouseholdRefused(true, false, true), "household owned anyway");
        Eq(true, FarSimCorrectCore.ReloadOk(0, 0, false, 0), "reload ok");
        Eq(false, FarSimCorrectCore.ReloadOk(1, 0, false, 0), "reload parked");
        Eq(false, FarSimCorrectCore.ReloadOk(0, 1, false, 0), "reload owned");
        Eq(false, FarSimCorrectCore.ReloadOk(0, 0, true, 0), "reload far");
        Eq(false, FarSimCorrectCore.ReloadOk(0, 0, false, 1), "reload half built");
        Eq(false, FarSimCorrectCore.FarRecord(FM.Live), "far record: live");
        Eq(true, FarSimCorrectCore.FarRecord(FM.GoFarPending), "far record: pending");
        Eq(true, FarSimCorrectCore.FarRecord(FM.PendingLive), "far record: pending live");
        Eq(false, FarSimCorrectCore.FarRecord(FM.Excluded), "far record: excluded");
        Eq(true, FarSimCorrectCore.TimerOk(100, false, 98, 3, 5, 4), "timer ok");
        Eq(true, FarSimCorrectCore.TimerOk(101, false, 98, 3, 5, 4), "timer: exactly late limit");
        Eq(false, FarSimCorrectCore.TimerOk(102, false, 98, 3, 5, 4), "timer: too late");
        Eq(false, FarSimCorrectCore.TimerOk(-1, false, 98, 3, 5, 4), "timer: not fired");
        Eq(true, FarSimCorrectCore.TimerOk(0, false, 0, 3, 5, 4), "timer: fired at tick 0");
        Eq(false, FarSimCorrectCore.TimerOk(100, true, 98, 3, 5, 4), "timer: parked at the fire");
        Eq(false, FarSimCorrectCore.TimerOk(100, false, 98, 3, 4, 4), "timer: counter did not move");
        Eq(true, FarSimCorrectCore.StoryOk(5, 4, 0, 0), "story ok");
        Eq(false, FarSimCorrectCore.StoryOk(4, 4, 0, 0), "story: no wake");
        Eq(false, FarSimCorrectCore.StoryOk(5, 4, 1, 0), "story: owner conflict");
        Eq(false, FarSimCorrectCore.StoryOk(5, 4, 0, 1), "story: errors");
        Eq(true, FarSimCorrectCore.TravelOk(5, 4, 0), "travel ok");
        Eq(false, FarSimCorrectCore.TravelOk(4, 4, 0), "travel: no flush");
        Eq(false, FarSimCorrectCore.TravelOk(5, 4, 1), "travel: parked after flush");
        Eq(true, FarSimCorrectCore.SaveOk(1, 0, true), "save ok");
        Eq(false, FarSimCorrectCore.SaveOk(0, 0, true), "save: no flush");
        Eq(false, FarSimCorrectCore.SaveOk(1, 1, true), "save: parked at save");
        Eq(false, FarSimCorrectCore.SaveOk(1, 0, false), "save: counters");
        for (int m = 0; m < 8; m++) Eq(m == 7, FarSimCorrectCore.Verdict((m & 1) != 0, (m & 2) != 0, (m & 4) != 0), "verdict " + m);
#endif
#if BOAT
        Eq(true, BoatTripCore.Townie(false, true), "townie: NPC with a household");
        Eq(false, BoatTripCore.Townie(true, true), "townie: player (household / selected / unknown scope) never");
        Eq(false, BoatTripCore.Townie(false, false), "townie: no household keeps EA's");
        for (int m = 0; m < 4; m++) Eq(m == 3, BoatTripCore.Scope((m & 1) != 0, (m & 2) != 0), "scope " + m);
        Eq(true, BoatTripCore.SimFollower(true, false, true), "sim follower");
        Eq(false, BoatTripCore.SimFollower(false, false, true), "sim follower: household");
        Eq(false, BoatTripCore.SimFollower(true, true, true), "sim follower: seated");
        Eq(false, BoatTripCore.SimFollower(true, false, false), "sim follower: not planning as boat");
        Eq(true, BoatTripCore.PlanPasses(1, false, 0f), "plan: FromPoint retry passes");
        Eq(true, BoatTripCore.PlanPasses(2, true, 0f), "plan: succeeded passes");
        Eq(true, BoatTripCore.PlanPasses(0, false, 0.5f), "plan: partial path passes");
        Eq(false, BoatTripCore.PlanPasses(0, false, 0f), "plan: failed Plan handled");
        Eq(false, BoatTripCore.PlanPasses(2, false, 0f), "plan: failed PlanFromPoint handled");
        Eq(true, BoatTripCore.MoveSpot(true, false), "spot: lot water");
        Eq(true, BoatTripCore.MoveSpot(false, true), "spot: boat near");
        Eq(false, BoatTripCore.MoveSpot(false, false), "spot: open water stays");
        Eq(true, BoatTripCore.Step1(true, true), "step1: townie blocker ignored");
        Eq(false, BoatTripCore.Step1(true, false), "step1: household / unknown-owner boat never ignored");
        Eq(false, BoatTripCore.Step1(false, true), "step1: no boat");
        Eq(true, BoatTripCore.Step2(true, 0), "step2: unseen on lot water");
        Eq(false, BoatTripCore.Step2(true, 1), "step2: seen");
        Eq(false, BoatTripCore.Step2(true, -1), "step2: not asked");
        Eq(false, BoatTripCore.Step2(false, 0), "step2: open water");
        Eq(true, BoatTripCore.Step4(true, true, false, 0), "step4: unseen seated driver");
        Eq(false, BoatTripCore.Step4(true, true, false, 2), "step4: seen");
        Eq(false, BoatTripCore.Step4(false, true, false, 0), "step4: not seated");
        Eq(false, BoatTripCore.Step4(true, false, false, 0), "step4: not driver");
        Eq(false, BoatTripCore.Step4(true, true, true, 0), "step4: boat gone");
        Eq(true, BoatTripCore.SweepDrop(true, true, true), "sweep: gone");
        Eq(true, BoatTripCore.SweepDrop(false, false, true), "sweep: moored");
        Eq(true, BoatTripCore.SweepDrop(false, true, false), "sweep: household boat never ours");
        Eq(false, BoatTripCore.SweepDrop(false, true, true), "sweep: watched");
        Eq(false, BoatTripCore.SweepBusy(false, false, false, false, false, false), "busy: idle");
        for (int i = 0; i < 6; i++)
            Eq(true, BoatTripCore.SweepBusy(i == 0, i == 1, i == 2, i == 3, i == 4, i == 5), "busy " + i);
        Eq(true, BoatTripCore.SweepPark(true, true, true, true, true, false), "park: NPC boat");
        Eq(true, BoatTripCore.SweepPark(true, true, true, true, false, true), "park: home boat");
        Eq(false, BoatTripCore.SweepPark(true, true, true, true, false, false), "park: someone else's boat");
        Eq(false, BoatTripCore.SweepPark(false, true, true, true, true, true), "park: not ownable");
        Eq(false, BoatTripCore.SweepPark(true, false, true, true, true, true), "park: Sim gone");
        Eq(false, BoatTripCore.SweepPark(true, true, false, true, true, true), "park: household Sim never");
        Eq(false, BoatTripCore.SweepPark(true, true, true, false, true, true), "park: no inventory");
#endif
#if FTA
        Eq(false, FieldTripAdultCore.Unfit(false, false, true), "unfit: off");
        Eq(true, FieldTripAdultCore.Unfit(true, false, false), "unfit: pet");
        Eq(true, FieldTripAdultCore.Unfit(true, true, true), "unfit: service");
        Eq(false, FieldTripAdultCore.Unfit(true, true, false), "unfit: plain adult");
        Eq(true, FieldTripAdultCore.AdultOk(true, true, false, false, false, true, false), "adult: free NPC");
        Eq(false, FieldTripAdultCore.AdultOk(true, false, false, false, false, true, false), "adult: household (not NPC) never");
        Eq(false, FieldTripAdultCore.AdultOk(true, true, true, false, false, true, false), "adult: teen");
        Eq(false, FieldTripAdultCore.AdultOk(true, true, false, true, false, true, false), "adult: at work");
        Eq(false, FieldTripAdultCore.AdultOk(true, true, false, false, true, true, false), "adult: failed before");
        Eq(false, FieldTripAdultCore.AdultOk(true, true, false, false, false, false, false), "adult: pet on");
        Eq(true, FieldTripAdultCore.AdultOk(false, true, false, false, false, false, false), "adult: pet off (EA)");
        Eq(true, FieldTripAdultCore.EducatorOk(true, false, false, true, true), "educator");
        Eq(false, FieldTripAdultCore.EducatorOk(false, false, false, true, true), "educator: household never");
        Eq(false, FieldTripAdultCore.EducatorOk(true, true, false, true, true), "educator: teen");
        Eq(false, FieldTripAdultCore.EducatorOk(true, false, true, true, true), "educator: failed");
        Eq(false, FieldTripAdultCore.EducatorOk(true, false, false, false, true), "educator: not at work");
        Eq(false, FieldTripAdultCore.EducatorOk(true, false, false, true, false), "educator: not a teacher");
        Eq(true, FieldTripAdultCore.NoChaperone(true, 0, 0), "no chaperone");
        Eq(false, FieldTripAdultCore.NoChaperone(false, 0, 0), "no chaperone: off");
        Eq(false, FieldTripAdultCore.NoChaperone(true, 1, 0), "no chaperone: educator");
        Eq(false, FieldTripAdultCore.NoChaperone(true, 0, 1), "no chaperone: adult");
        Eq(0, FieldTripAdultCore.Carpool(false, false, false, true), "carpool: off = EA");
        Eq(0, FieldTripAdultCore.Carpool(true, true, true, false), "carpool: selected Sim with a home = EA");
        Eq(1, FieldTripAdultCore.Carpool(true, false, false, true), "carpool: no selected Sim, a selectable one has a home: wait");
        Eq(2, FieldTripAdultCore.Carpool(true, false, false, false), "carpool: nobody: skip");
        Eq(2, FieldTripAdultCore.Carpool(true, true, false, true), "carpool: homeless selected Sim: skip");
        for (int m = 0; m < 32; m++)
        {
            bool c = (m & 1) != 0, on = (m & 2) != 0, h = (m & 4) != 0, u = (m & 8) != 0, p = (m & 16) != 0;
            string r = c ? "UNEXPECTED" : on ? (h && u && p ? "FIXED" : "UNEXPECTED") : (!h && !u && !p ? "BROKEN" : "UNEXPECTED");
            Eq(r, FieldTripAdultCore.Verdict(c, on, h, u, p), "verdict " + m);
        }
#endif
#if VISIT
        Eq(true, UnseenVisitTripCore.Considered(true, true, false, false), "visit considered");
        Eq(false, UnseenVisitTripCore.Considered(false, true, false, false), "visit: no actor");
        Eq(false, UnseenVisitTripCore.Considered(true, false, false, false), "visit: no target");
        Eq(false, UnseenVisitTripCore.Considered(true, true, true, false), "visit: world lot");
        Eq(false, UnseenVisitTripCore.Considered(true, true, false, true), "visit: already there");
        Eq(1, UnseenVisitTripCore.Car(true, true, true), "car: unseen townie reads 100");
        Eq(0, UnseenVisitTripCore.Car(true, true, false), "car: household / selected / unknown / seen counted only");
        Eq(-1, UnseenVisitTripCore.Car(true, false, true), "car: short visit");
        Eq(-1, UnseenVisitTripCore.Car(false, true, true), "car: off");
        Eq(true, UnseenVisitTripCore.Track(true, false), "track: NPC walk");
        Eq(false, UnseenVisitTripCore.Track(true, true), "track: player (household / selected / unknown scope) never");
        Eq(false, UnseenVisitTripCore.Track(false, false), "track: off");
        Eq(true, UnseenVisitTripCore.Due(false, 160, 100, 60), "due: at the mark");
        Eq(true, UnseenVisitTripCore.Due(false, 100, 100, 0), "due: zero mark at the start");
        Eq(false, UnseenVisitTripCore.Due(false, 159, 100, 60), "due: before");
        Eq(false, UnseenVisitTripCore.Due(true, 500, 100, 60), "due: finished");
        Eq(false, UnseenVisitTripCore.Due(false, 50, 100, -60), "due: clock went back");
        Eq(-1, UnseenVisitTripCore.Blocker(delegate(int f) { return false; }), "blocker: interrupt");
        int[] codes = { LotGameplayCore.kVwfNotRouting, LotGameplayCore.kVwfAskedStill, -1, LotGameplayCore.kVwfSeen, LotGameplayCore.kVwfNearViewers };
        for (int f0 = 0; f0 < UnseenVisitTripCore.kFacts; f0++)
        {
            int o = f0;
            Eq(o, UnseenVisitTripCore.Blocker(delegate(int f) { return f >= o; }), "blocker: first of " + o + "..");
            if (o != UnseenVisitTripCore.FLot) Eq(codes[o], UnseenVisitTripCore.Code(o), "code " + o);
        }
        Eq(UnseenVisitTripCore.FLot, UnseenVisitTripCore.Blocker(delegate(int f) { return f == UnseenVisitTripCore.FLot || f == UnseenVisitTripCore.FSeen; }), "blocker: lot reason before seen");
        Eq(UnseenVisitTripCore.FAsked, UnseenVisitTripCore.Blocker(delegate(int f) { return f == UnseenVisitTripCore.FAsked || f == UnseenVisitTripCore.FSeen; }), "blocker: asked before seen");
        Eq(LotGameplayCore.kVwfSeen, UnseenVisitTripCore.Code(UnseenVisitTripCore.FSeen), "code: seen");
        Eq(LotGameplayCore.kVwfNearViewers, UnseenVisitTripCore.Code(UnseenVisitTripCore.FNear), "code: near viewers");
        int asked2 = 0;
        UnseenVisitTripCore.Blocker(delegate(int f) { asked2++; return f == UnseenVisitTripCore.FSeen; });
        Eq(UnseenVisitTripCore.FSeen + 1, asked2, "blocker: the viewer test is not asked after a seen Sim");
        asked2 = 0; UnseenVisitTripCore.Blocker(delegate(int f) { asked2++; return false; });
        Eq(UnseenVisitTripCore.kFacts, asked2, "blocker: every fact asked once, none past the table");
#endif
#if PORTAL
        Eq(true, CloudedTimePortalCore.Replay(true, false), "portal: born row replayed");
        Eq(false, CloudedTimePortalCore.Replay(true, true), "portal: re-cloud row not replayed");
        Eq(false, CloudedTimePortalCore.Replay(false, false), "portal: lift off");
        Eq(true, CloudedTimePortalCore.Unbreak(1), "portal: travel data unbreaks");
        Eq(false, CloudedTimePortalCore.Unbreak(0), "portal: no travel data");
        Eq(false, CloudedTimePortalCore.Unbreak(-1), "portal: init not run");
        Eq(true, CloudedTimePortalCore.Restart(1), "portal: restart after a change");
        Eq(false, CloudedTimePortalCore.Restart(0), "portal: no change");
        Eq(true, CloudedTimePortalCore.ArriveWait(true, true, 3, 0), "arrive: household home still born waits");
        Eq(false, CloudedTimePortalCore.ArriveWait(false, true, 3, 0), "arrive: off");
        Eq(false, CloudedTimePortalCore.ArriveWait(true, false, 3, 0), "arrive: no home");
        Eq(false, CloudedTimePortalCore.ArriveWait(true, true, 0, 0), "arrive: nothing born");
        Eq(false, CloudedTimePortalCore.ArriveWait(true, true, 3, -1), "arrive: home not born");
        Eq(true, CloudedTimePortalCore.ArriveMore(true, CloudedTimePortalCore.kArriveFrames - 1, false), "arrive: just under the ceiling");
        Eq(false, CloudedTimePortalCore.ArriveMore(true, CloudedTimePortalCore.kArriveFrames, false), "arrive: ceiling (never stranded)");
        Eq(false, CloudedTimePortalCore.ArriveMore(false, 0, false), "arrive: paged in");
        Eq(false, CloudedTimePortalCore.ArriveMore(true, 0, true), "arrive: page-in failed");
        Eq(600, CloudedTimePortalCore.kArriveFrames, "arrive: ceiling 600 frames");
#endif
#if HOLDER
        Eq(true, CloudedHolderCheckCore.RowOk(true, false, false, false), "holder row");
        Eq(false, CloudedHolderCheckCore.RowOk(false, false, false, false), "holder: no lot");
        Eq(false, CloudedHolderCheckCore.RowOk(true, true, false, false), "holder: community only");
        Eq(true, CloudedHolderCheckCore.RowOk(true, true, true, false), "holder: community lot");
        Eq(false, CloudedHolderCheckCore.RowOk(true, false, false, true), "holder: active household lot never");
        Eq(false, CloudedHolderCheckCore.RowOk(true, true, true, true), "holder: active household community lot never");
        Eq(true, CloudedHolderCheckCore.UseOk(true, true, true), "use ok");
        Eq(false, CloudedHolderCheckCore.UseOk(false, true, true), "use: idle");
        Eq(false, CloudedHolderCheckCore.UseOk(true, false, true), "use: no target");
        Eq(false, CloudedHolderCheckCore.UseOk(true, true, false), "use: other target");
        Eq(true, CloudedHolderCheckCore.JumpsOk(1, 0), "jumps: one");
        Eq(false, CloudedHolderCheckCore.JumpsOk(2, 0), "jumps: two unlinked");
        Eq(true, CloudedHolderCheckCore.JumpsOk(2, 1), "jumps: linked");
        Eq(false, CloudedHolderCheckCore.OverCapacity(3, 3), "capacity: full");
        Eq(true, CloudedHolderCheckCore.OverCapacity(4, 3), "capacity: over");
        Eq(true, CloudedHolderCheckCore.StoneOk(true, true, false), "stone live");
        Eq(true, CloudedHolderCheckCore.StoneOk(false, false, false), "stone: EA would not spawn");
        Eq(false, CloudedHolderCheckCore.StoneOk(false, true, false), "stone: missing");
        Eq(false, CloudedHolderCheckCore.StoneOk(true, true, true), "stone: beside a lot still out");
#endif
#if SWEEP
        uint bit = 0x10;
        Eq(0x0Fu, CloudedSpawnerSweepCore.CeKeepBorn(true, 0x1F, bit), "ce: bit dropped");
        Eq(0x1Fu, CloudedSpawnerSweepCore.CeKeepBorn(false, 0x1F, bit), "ce: off keeps the row");
        Eq(~0u, CloudedSpawnerSweepCore.CeKeepBorn(true, ~0u, bit), "ce: no row stays no row");
        Eq(true, CloudedSpawnerSweepCore.CeCatchUp(true, 1, true, false), "ce catch-up");
        Eq(false, CloudedSpawnerSweepCore.CeCatchUp(false, 1, true, false), "ce: off");
        Eq(false, CloudedSpawnerSweepCore.CeCatchUp(true, 0, true, false), "ce: no pass yet");
        Eq(false, CloudedSpawnerSweepCore.CeCatchUp(true, 1, false, false), "ce: not born at the pass");
        Eq(false, CloudedSpawnerSweepCore.CeCatchUp(true, 1, true, true), "ce: once");
        Eq(true, CloudedSpawnerSweepCore.MeteorLoadedOnly(true, 1), "meteor: loaded only");
        Eq(false, CloudedSpawnerSweepCore.MeteorLoadedOnly(true, 0), "meteor: nothing born = EA");
        Eq(false, CloudedSpawnerSweepCore.MeteorLoadedOnly(false, 5), "meteor: off");
        Eq(false, CloudedSpawnerSweepCore.MeteorLot(true), "meteor: born lot never drawn");
        Eq(true, CloudedSpawnerSweepCore.MeteorLot(false), "meteor: loaded lot drawn");
        Eq(true, CloudedSpawnerSweepCore.WfSkip(true, 1, true, true), "wf skip");
        Eq(false, CloudedSpawnerSweepCore.WfSkip(false, 1, true, true), "wf: off");
        Eq(false, CloudedSpawnerSweepCore.WfSkip(true, 0, true, true), "wf: empty list");
        Eq(false, CloudedSpawnerSweepCore.WfSkip(true, 1, false, true), "wf: loaded head");
        Eq(false, CloudedSpawnerSweepCore.WfSkip(true, 1, true, false), "wf: EA would not spawn");
        Eq(true, CloudedSpawnerSweepCore.WfPlace(true, true, true), "wf place");
        Eq(false, CloudedSpawnerSweepCore.WfPlace(false, true, true), "wf: spring over");
        Eq(false, CloudedSpawnerSweepCore.WfPlace(true, false, true), "wf: new spring list");
        Eq(false, CloudedSpawnerSweepCore.WfPlace(true, true, false), "wf: cannot spawn");
        Eq(true, CloudedSpawnerSweepCore.WfSameSpring(true, false, false), "wf spring: same list");
        Eq(true, CloudedSpawnerSweepCore.WfSameSpring(false, true, true), "wf spring: drain ended by our last pop, same start");
        Eq(false, CloudedSpawnerSweepCore.WfSameSpring(false, true, false), "wf spring: drain ended, later spring");
        Eq(false, CloudedSpawnerSweepCore.WfSameSpring(false, false, true), "wf spring: a new list");
        Eq(false, CloudedSpawnerSweepCore.WfSameSpring(false, false, false), "wf spring: new list, new start");
        Eq(true, CloudedSpawnerSweepCore.Stock(true, true), "stock");
        Eq(false, CloudedSpawnerSweepCore.Stock(false, true), "stock: not on a pedestal");
        Eq(false, CloudedSpawnerSweepCore.Stock(true, false), "stock: off");
        Eq(true, CloudedSpawnerSweepCore.PartyPage(true, true, true), "party: born NPC home pages in");
        Eq(false, CloudedSpawnerSweepCore.PartyPage(false, true, true), "party: no home");
        Eq(false, CloudedSpawnerSweepCore.PartyPage(true, false, true), "party: off");
        Eq(false, CloudedSpawnerSweepCore.PartyPage(true, true, false), "party: loaded home");
#endif
#if TIMED
        Eq(true, CatchupTimedCore.PageLot(true, true, true), "timed page: born lot pages in");
        Eq(false, CatchupTimedCore.PageLot(false, true, true), "timed page: no lot");
        Eq(false, CatchupTimedCore.PageLot(true, false, true), "timed page: off");
        Eq(false, CatchupTimedCore.PageLot(true, true, false), "timed page: loaded lot");
        Eq(true, CatchupTimedCore.LightsReapply(true, true, false, false), "lights: recorded lit, engine lost = re-applied");
        Eq(false, CatchupTimedCore.LightsReapply(true, true, true, false), "lights: engine kept them");
        Eq(false, CatchupTimedCore.LightsReapply(true, false, false, false), "lights: never recorded");
        Eq(false, CatchupTimedCore.LightsReapply(false, true, false, false), "lights: off");
        Eq(false, CatchupTimedCore.LightsReapply(true, true, false, true), "lights: household or unknown scope never touched");
        Eq(true, CatchupTimedCore.LightsKeep(true), "lights: enable keeps the record");
        Eq(false, CatchupTimedCore.LightsKeep(false), "lights: disable forgets the record");
#endif
        if (sFail > 0) { Console.WriteLine("farsimshells: " + sFail + " failed"); return 1; }
        return 0;
    }

#if SHADOW
    // the FsExcl order written as the original if-chain (docs/345 §5.3), independent of the core's table
    static int ShadowRef(bool[] b)
    {
        if (b[0] || b[1]) return FM.XUnknownScope;
        if (b[2]) return FM.XHousehold;
        if (b[3]) return FM.XSelected;
        if (b[4]) return FM.XUnknownScope;
        if (b[5]) return FM.XPet;
        if (b[6]) return FM.XNoHome;
        if (b[7]) return FM.XService;
        if (b[8]) return FM.XUnknownScope;
        if (b[9]) return FM.XSituation;
        if (b[10]) return FM.XPregnant;
        if (b[11]) return FM.XAgeUp;
        if (b[12]) return FM.XDying;
        if (b[13]) return FM.XTimedBuff;
        if (b[14]) return FM.XTie;
        return FM.XNone;
    }
#endif
}

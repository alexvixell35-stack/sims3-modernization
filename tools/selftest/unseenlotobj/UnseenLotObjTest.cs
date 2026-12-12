using System;
using Ts3Fixes;

// Offline checks of UnseenLotObjCore (unseenlotobj, docs/2005 §2).
static class UnseenLotObjTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // the case that goes: an unseen NPC on foot, own-task plan to an object on its own ordinary unseen lot, cut
    static UnseenLotObjCore.Case Go()
    {
        UnseenLotObjCore.Case k = new UnseenLotObjCore.Case();
        k.Cut = k.OwnTask = k.Npc = k.Object = k.Standing = k.Plain = k.SameLot = k.LotKind = k.LotUnseen = k.GoalNear = k.FarEnough = true;
        return k;
    }
    static UnseenLotObjCore.SpotCase Spot()
    {
        UnseenLotObjCore.SpotCase s = new UnseenLotObjCore.SpotCase();
        s.Found = s.OnLot = s.Near = s.SameRoom = s.Unseen = s.StillCase = true;
        s.Reach = 1;
        return s;
    }

    static int Main()
    {
        const int N = UnseenLotObjCore.kNone, G = UnseenLotObjCore.kGo;
        UnseenLotObjCore.Case k = Go();
        Check(UnseenLotObjCore.Decide(k) == G, "the case goes");

        k = Go(); k.Cut = false; Check(UnseenLotObjCore.Decide(k) == N, "a plan that was not cut is never touched");
        k = Go(); k.OwnTask = false; Check(UnseenLotObjCore.Decide(k) == N, "another task's plan is never touched");
        k = Go(); k.Npc = false; Check(UnseenLotObjCore.Decide(k) == N, "household, selected and unknown-scope Sims are never a case");
        k = Go(); k.Object = false; Check(UnseenLotObjCore.Decide(k) == N, "Sim, Terrain and Lot targets are left to the trip fixes");

        k = Go(); k.Why = 6; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kSeen, "a Sim near viewers stays");
        k = Go(); k.Why = 7; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kSeen, "a held Sim stays");
        k = Go(); k.Standing = false; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kSeen, "a Sim not standing on foot stays");
        k = Go(); k.Plain = false; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kGroup, "pets and Sims carrying a child stay");
        k = Go(); k.SameLot = false; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kLot, "an object on another lot is a trip, not this fix");
        k = Go(); k.LotKind = false; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kLot, "the active household's lot, a moving houseboat, an apartment stay");
        k = Go(); k.LotUnseen = false; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kSeen, "a lot in view stays");
        k = Go(); k.GoalNear = false; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kNear, "a goal away from the object is another errand");
        k = Go(); k.FarEnough = false; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kNear, "a Sim already next to the goal is not moved");
        k = Go(); k.Loop = true; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kLoop, "one placement per Sim per window");
        k = Go(); k.Memo = true; Check(UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kMemo, "a spot search that found nothing is not repeated");
        k = Go(); k.Npc = false; k.Why = 6; Check(UnseenLotObjCore.Decide(k) == N, "household first, before any other answer");

        UnseenLotObjCore.SpotCase s = Spot();
        Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotOk, "the spot is taken");
        s = Spot(); s.Found = false; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotNone, "no spot, no move");
        s = Spot(); s.OnLot = false; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotBad, "a spot off the lot is refused");
        s = Spot(); s.Near = false; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotBad, "a spot far from the object is refused");
        s = Spot(); s.SameRoom = false; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotBad, "a spot behind a wall (another room) is refused");
        s = Spot(); s.Hidden = true; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotBad, "tomb and hidden rooms are refused");
        s = Spot(); s.Water = true; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotBad, "a pool spot is refused");
        s = Spot(); s.SimThere = true; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotBad, "a spot another Sim stands on is refused");
        s = Spot(); s.Reach = 0; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotClosed, "a room behind a door locked to him is refused");
        s = Spot(); s.Reach = -1; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotClosed, "an unknown room walk is refused");
        s = Spot(); s.Private = true; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotClosed, "indoors during a privacy situation is refused");
        s = Spot(); s.Unseen = false; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotSeen, "a spot in view is refused");
        s = Spot(); s.StillCase = false; Check(UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotSeen, "a case that changed during the search is refused");

        Check(UnseenLotObjCore.Walk(true, true) == UnseenLotObjCore.kWalkNone, "outside to outside: gate check only");
        Check(UnseenLotObjCore.Walk(false, true) == UnseenLotObjCore.kWalkFromSim, "inside Sim: walk from his room");
        Check(UnseenLotObjCore.Walk(false, false) == UnseenLotObjCore.kWalkFromSim, "inside to inside: walk from his room");
        Check(UnseenLotObjCore.Walk(true, false) == UnseenLotObjCore.kWalkFromSpot, "outside Sim: walk from the spot's room out");
        Check(UnseenLotObjCore.WalkGoal(5, 5, false, false), "the spot's room is the goal");
        Check(!UnseenLotObjCore.WalkGoal(4, 5, false, false), "another indoor room is not the goal");
        Check(!UnseenLotObjCore.WalkGoal(0, 5, true, false), "outside is not the goal of an indoor spot");
        Check(UnseenLotObjCore.WalkGoal(0, 0, true, true) && UnseenLotObjCore.WalkGoal(1, 0, true, true), "any outside room reaches an outside spot");

        long w = 100;
        Check(UnseenLotObjCore.Recent(true, 1000, 1050, w), "inside the window");
        Check(!UnseenLotObjCore.Recent(true, 1000, 1100, w), "the window ends");
        Check(!UnseenLotObjCore.Recent(false, 1000, 1050, w), "no entry, no loop");
        Check(!UnseenLotObjCore.Recent(true, 1000, 900, w), "a clock that went back drops the entry");

        // failed replans from next to the object (perf 1212: each one is a plan cut at the unseen cap with the routing lock held)
        Check(UnseenLotObjCore.Fails(0, false) == 1, "a failed replan counts one");
        Check(UnseenLotObjCore.Fails(1, false) == 2, "failures in a row count up");
        Check(UnseenLotObjCore.Fails(5, true) == 0, "a replan that succeeds clears the failures");
        Check(UnseenLotObjCore.Fails(-3, false) == 1, "a bad count starts again at one");
        Check(UnseenLotObjCore.Fails(UnseenLotObjCore.kFailMax, false) == UnseenLotObjCore.kFailMax, "the count is capped");
        Check(!UnseenLotObjCore.MemoLong(0) && !UnseenLotObjCore.MemoLong(1), "one failure keeps the short memo");
        Check(UnseenLotObjCore.MemoLong(2) && UnseenLotObjCore.MemoLong(UnseenLotObjCore.kFailMax), "two failures in a row take the long memo");
        Check(UnseenLotObjCore.kFailLong == 2, "long memo from the second failure in a row");

        Check(UnseenLotObjCore.kSlot == 9640 && UnseenLotObjCore.kCErrors == 10, "slots 9640-9650 (reservation fixes-9640)");
        Check(UnseenLotObjCore.DecideCounter(UnseenLotObjCore.kSeen) == UnseenLotObjCore.kCSeen && UnseenLotObjCore.DecideCounter(UnseenLotObjCore.kLoop) == UnseenLotObjCore.kCLoop
            && UnseenLotObjCore.DecideCounter(UnseenLotObjCore.kLot) == UnseenLotObjCore.kCLotOrNear, "decide counters");
        Check(UnseenLotObjCore.SpotCounter(UnseenLotObjCore.kSpotClosed) == UnseenLotObjCore.kCClosed && UnseenLotObjCore.SpotCounter(UnseenLotObjCore.kSpotNone) == UnseenLotObjCore.kCNoSpot, "spot counters");

        Console.WriteLine((sFail == 0 ? "OK" : "FAIL") + " unseenlotobj selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

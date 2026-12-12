using System;
using Ts3Fixes;

// Offline checks of UnseenSkipMeetCore (unseenskipmeet, docs/2002 §2).
static class UnseenSkipMeetTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // the case that goes: an unseen NPC follower on foot in an NPC group, own-task meet-up plan failed, point unseen
    static UnseenSkipMeetCore.Case Go()
    {
        UnseenSkipMeetCore.Case k = new UnseenSkipMeetCore.Case();
        k.Failed = k.OwnTask = k.Meet = k.Npc = k.Standing = k.Plain = k.GoalValid = k.GoalUnseen = true;
        return k;
    }
    static UnseenSkipMeetCore.SpotCase Spot()
    {
        UnseenSkipMeetCore.SpotCase s = new UnseenSkipMeetCore.SpotCase();
        s.Found = s.StillCase = s.Ground = s.Unseen = true; s.DistM = 1.5f;
        return s;
    }

    static int Main()
    {
        const int N = UnseenSkipMeetCore.kNone, G = UnseenSkipMeetCore.kGo;
        UnseenSkipMeetCore.Case k = Go();
        Check(UnseenSkipMeetCore.Decide(k) == G, "the case goes");
        k = Go(); k.Failed = false; Check(UnseenSkipMeetCore.Decide(k) == N, "a plan that succeeded is never touched");
        k = Go(); k.OwnTask = false; Check(UnseenSkipMeetCore.Decide(k) == N, "another task's plan is never touched");
        k = Go(); k.Nested = true; Check(UnseenSkipMeetCore.Decide(k) == N, "our own plan from the spot does not place again");
        k = Go(); k.Meet = false; Check(UnseenSkipMeetCore.Decide(k) == N, "only meet-ups");
        k = Go(); k.Npc = false; Check(UnseenSkipMeetCore.Decide(k) == N, "household and selected Sims are never a case");
        k = Go(); k.Why = 6; Check(UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kSeen, "a Sim near viewers is kept");
        k = Go(); k.Why = 7; Check(UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kSeen, "a held Sim is kept");
        k = Go(); k.Standing = false; Check(UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kSeen, "a Sim not standing on foot is kept");
        k = Go(); k.Plain = false; Check(UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kGroup, "a pet or a carrier is kept");
        k = Go(); k.PlayerInGroup = true; Check(UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kGroup, "a group with a player Sim is kept");
        k = Go(); k.Special = true; Check(UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kKind, "boat, swim, hover, non-radius legs are kept");
        k = Go(); k.GoalValid = false; Check(UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kGoal, "an unread meeting point is kept");
        k = Go(); k.GoalActiveLot = true; Check(UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kGoal, "a meeting point on the active lot is kept");
        k = Go(); k.GoalUnseen = false; Check(UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kDestSeen, "a meeting point in view is kept");
        k = Go(); k.Loop = true; Check(UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kLoop, "the loop guard holds");
        k = Go(); k.Npc = false; k.Why = 6; Check(UnseenSkipMeetCore.Decide(k) == N, "household wins over every other answer");

        Check(UnseenSkipMeetCore.Spot(Spot()) == UnseenSkipMeetCore.kSpotOk, "a good spot is taken");
        UnseenSkipMeetCore.SpotCase s;
        s = Spot(); s.Found = false; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotNone, "no spot");
        s = Spot(); s.StillCase = false; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotStale, "a stale case is not placed");
        s = Spot(); s.DistM = 3.01f; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotBad, "past 3 m is refused (EA's radius 3.5 must hold)");
        s = Spot(); s.DistM = 3f; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotOk, "3 m is taken");
        s = Spot(); s.DistM = float.NaN; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotBad, "NaN distance refused");
        s = Spot(); s.DistM = -1f; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotBad, "negative distance refused");
        s = Spot(); s.Ground = false; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotBad, "a room is refused");
        s = Spot(); s.Water = true; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotBad, "a pool is refused");
        s = Spot(); s.Hidden = true; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotBad, "a hidden room is refused");
        s = Spot(); s.ActiveLot = true; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotBad, "the active lot is refused");
        s = Spot(); s.SimThere = true; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotBad, "never onto a Sim");
        s = Spot(); s.Unseen = false; Check(UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotSeen, "a spot in view is refused");
        Check(UnseenSkipMeetCore.kMeetMaxM < 3.5f, "the spot radius stays inside EA's kMaxFollowerRadius");

        Check(!UnseenSkipMeetCore.Loop(false, 0, 100, 50), "no record, no loop");
        Check(UnseenSkipMeetCore.Loop(true, 60, 100, 50), "inside the window");
        Check(!UnseenSkipMeetCore.Loop(true, 50, 100, 50), "the window end is free");
        Check(!UnseenSkipMeetCore.Loop(true, 200, 100, 50), "a clock that ran backwards does not hold");

        int[] answers = { UnseenSkipMeetCore.kSeen, UnseenSkipMeetCore.kGroup, UnseenSkipMeetCore.kKind, UnseenSkipMeetCore.kGoal, UnseenSkipMeetCore.kDestSeen, UnseenSkipMeetCore.kLoop };
        bool[] seen = new bool[12];
        foreach (int a in answers)
        {
            int ctr = UnseenSkipMeetCore.DecideCounter(a);
            Check(ctr > UnseenSkipMeetCore.kCReplanFail && ctr < UnseenSkipMeetCore.kCNoSpot && !seen[ctr], "answer " + a + " has its own counter");
            if (ctr >= 0 && ctr < 12) seen[ctr] = true;
        }
        Check(UnseenSkipMeetCore.DecideCounter(UnseenSkipMeetCore.kGo) == -1 && UnseenSkipMeetCore.DecideCounter(N) == -1, "go / none count nothing");
        Check(UnseenSkipMeetCore.SpotCounter(UnseenSkipMeetCore.kSpotOk) == -1, "an ok spot counts nothing");
        Check(UnseenSkipMeetCore.kSlot == 9600 && UnseenSkipMeetCore.kCErrors == 11, "slots 9600-9611");

        Console.WriteLine((sFail == 0 ? "PASS" : "FAIL") + " unseenskipmeet " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

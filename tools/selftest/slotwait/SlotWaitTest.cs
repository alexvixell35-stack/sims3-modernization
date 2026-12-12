using System;
using Ts3Fixes;

// Offline checks of SlotWaitCore (slotwait, docs/703 §8).
static class SlotWaitTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Decide(hasEnd, endToGoal, occupants, fixOn, inScope); the Collins crib: slot 928.4,58.0,1208.4, centre 927.4,58.0,1208.0 (1.08 m)
        Check(SlotWaitCore.Decide(true, 1.08f, 1, true, true) == SlotWaitCore.kUse, "a parent on the crib's routing slot 1.08 m from the centre: at the destination");
        Check(SlotWaitCore.Decide(true, 1.08f, 2, true, true) == SlotWaitCore.kUse, "two Sims on the slot: at the destination");
        Check(SlotWaitCore.Decide(true, 1.08f, 0, true, true) == SlotWaitCore.kKeep, "nobody on the slot: the game's wait");
        Check(SlotWaitCore.Decide(true, 0.6f, 1, true, true) == SlotWaitCore.kKeep, "end within 0.6 m of the goal: standwaitfix's own scan already sees it");
        Check(SlotWaitCore.Decide(true, 0.2f, 1, true, true) == SlotWaitCore.kKeep, "point route (end = goal): nothing new");
        Check(SlotWaitCore.Decide(true, 0.61f, 1, true, true) == SlotWaitCore.kUse, "just past 0.6 m: at the destination");
        Check(SlotWaitCore.Decide(false, 1.08f, 1, true, true) == SlotWaitCore.kKeep, "no end read when the wait began: the game's wait");
        Check(SlotWaitCore.Decide(true, 1.08f, 1, false, true) == SlotWaitCore.kWould, "off: would");
        Check(SlotWaitCore.Decide(true, 1.08f, 1, true, false) == SlotWaitCore.kExempt, "household waiter without slotwaithh: exempt");
        Check(SlotWaitCore.Decide(true, 1.08f, 1, false, false) == SlotWaitCore.kWould, "off and household: would (compare mode counts every case)");
        // EndSource(planOk, planEndRead, keptEnd, fixOn, inScope)
        Check(SlotWaitCore.EndSource(true, true, true, true, true) == 0, "a good plan: its own end");
        Check(SlotWaitCore.EndSource(true, true, false, false, false) == 0, "a good plan, switch off: its own end (as before)");
        Check(SlotWaitCore.EndSource(false, false, true, true, true) == 1, "failed replan, end kept: the kept end");
        Check(SlotWaitCore.EndSource(true, false, true, true, true) == 1, "good plan whose end cannot be read, end kept: the kept end");
        Check(SlotWaitCore.EndSource(false, false, true, false, true) == 2, "failed replan, switch off: the approximate destination (as before)");
        Check(SlotWaitCore.EndSource(false, false, true, true, false) == 2, "failed replan, household without slotwaithh: the approximate destination");
        Check(SlotWaitCore.EndSource(false, false, false, true, true) == 2, "failed replan, nothing kept: the approximate destination");
        // off = unchanged (ClipWait: EndSource with the switch off is the old "plan end, else approximate destination")
        Check(SlotWaitCore.EndSource(true, true, true, false, true) == 0 && SlotWaitCore.EndSource(true, true, true, false, false) == 0, "off, good plan: its own end, kept end ignored (ClipWait as before)");
        Check(SlotWaitCore.EndSource(false, false, true, false, false) == 2 && SlotWaitCore.EndSource(true, false, true, false, true) == 2, "off, failed or unreadable plan: the approximate destination even with an end kept (ClipWait as before)");
        // CheckEnd(fixOn, inScope): standwaitdead's clip looks at the route's end only with slotwait on for this waiter
        Check(SlotWaitCore.CheckEnd(true, true), "on, in scope: the route's end is checked too");
        Check(!SlotWaitCore.CheckEnd(false, true), "off: the goal alone (standwaitdead as before)");
        Check(!SlotWaitCore.CheckEnd(false, false), "off, household: the goal alone (standwaitdead as before)");
        Check(!SlotWaitCore.CheckEnd(true, false), "household waiter without slotwaithh: the goal alone");
        Console.WriteLine((sFail == 0 ? "ok" : "FAIL") + ": slotwait " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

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
        Console.WriteLine((sFail == 0 ? "ok" : "FAIL") + ": slotwait " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}

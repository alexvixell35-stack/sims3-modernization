using System;
using Ts3Fixes;

// Offline checks of ReachAssistCore (ReachAssist: reachuse2 / reachuse2hh and every caller of TryResolve, docs/626).
static class ReachAssistTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int O = ReachAssistCore.kTaskOther, Fo = ReachAssistCore.kTaskFood, Ki = ReachAssistCore.kTaskKitchen, Ca = ReachAssistCore.kTaskCarry;
        const int No = ReachUseCore.kNoKind, Sm = ReachUseCore.kSmall;

        // tasks (names from the route-failure logs)
        Check(ReachAssistCore.Task("|Fridge_Have|Interaction`2|", "|FridgeCheap|Fridge|", false, false, No, true) == Fo, "fridge: have");
        Check(ReachAssistCore.Task("|Fridge_EatLeftovers|", "|FridgeModerate|Fridge|", false, false, No, true) == Fo, "fridge: leftovers");
        Check(ReachAssistCore.Task("|ServingContainerGroup+ServingContainerGroup_GrabAServing|", "|Plate|", false, false, No, true) == Fo, "grab a serving");
        Check(ReachAssistCore.Task("|Pot+Pot_CookOnStove|", "|Pot|", false, true, No, false) == Fo, "cook on the stove");
        Check(ReachAssistCore.Task("|FoodTray+FoodTray_Prepare|", "|FoodTray|", false, true, No, false) == Fo, "prepare at the counter");
        Check(ReachAssistCore.Task("|BowlLarge+BowlLarge_Prepare|", "|BowlLarge|", false, true, No, false) == Fo, "a _Prepare by its suffix");
        Check(ReachAssistCore.Task("|Dishwasher+UseDishwasher|", "|DishwasherCheap|", false, false, No, true) == Ki, "dishwasher");
        Check(ReachAssistCore.Task("|Fridge_CleanOutBadFood|", "|FridgeCheap|", false, true, No, true) == Fo, "clean out the fridge: a fridge task");
        Check(ReachAssistCore.Task("|ServingContainer+ServingContainer_CleanUp|", "|Plate|", false, true, Sm, false) == Ca, "dishes in hand to the sink");
        Check(ReachAssistCore.Task("|ServingContainer+PutAwayLeftovers|", "|PlateServing|", false, true, Sm, false) == Ca, "leftovers in hand to the fridge");
        Check(ReachAssistCore.Task("|Book_PutAway|", "|BookGeneral|", false, true, No, false) == Ca, "book in hand to the shelf");
        Check(ReachAssistCore.Task("|CarrySystem+PutDownHeldObject|", "|Plate|", false, true, No, false) == Ca, "put down what is held");
        Check(ReachAssistCore.Task("|TrashPile+DisposeTrash|", "|TrashPile|", false, true, Sm, false) == Ca, "trash in hand to the can");

        // controls
        Check(ReachAssistCore.Task("|Fire+Extinguish|ExtinguishBase|", "|Fire|", false, false, ReachUseCore.kFire, false) == O, "fire: fireclip's own policy");
        Check(ReachAssistCore.Task("|PutDownChild|", "|Sim|", true, true, No, false) == O, "a Sim as target");
        Check(ReachAssistCore.Task("|TrashPile+CleanUp|", "|TrashPile|", false, false, Sm, true) == O, "reachuse's own case");
        Check(ReachAssistCore.Task("|Toilet+UseToilet|", "|Toilet|", false, false, No, true) == O, "object use: blockeduse's");
        Check(ReachAssistCore.Task("|ToyBox+PutToysAway|", "|ToyBox|", false, true, No, false) == O, "toys");
        Check(ReachAssistCore.Task("|Book_PutAway|", "|BookGeneral|", false, false, No, false) == O, "a put-away without anything in hand");
        Check(ReachAssistCore.Task("", "|Fridge|", false, false, No, true) == O && ReachAssistCore.Task(null, null, false, false, No, true) == O, "no interaction");

        // detect
        Check(ReachAssistCore.PlanKind(10, false) && ReachAssistCore.PlanKind(14, false) && ReachAssistCore.PlanKind(15, false) && ReachAssistCore.PlanKind(16, false), "no destination, obstructed, no path");
        Check(!ReachAssistCore.PlanKind(16, true) && !ReachAssistCore.PlanKind(10, true), "a Sim in the way: not ours");
        Check(!ReachAssistCore.PlanKind(18, false) && !ReachAssistCore.PlanKind(3, false) && !ReachAssistCore.PlanKind(1, false) && !ReachAssistCore.PlanKind(17, false), "locked portal, aborted, success, a Sim on the spot");

        // order
        ReachPolicy food = ReachAssistCore.Policy(Fo), fire = ReachAssistCore.Policy(ReachAssistCore.kTaskFire), other = ReachAssistCore.Policy(O);
        Check(ReachAssistCore.Step(food, true, true, true, 1f, false, true, true) == ReachAssistCore.kGrace, "grace first");
        Check(ReachAssistCore.Step(food, false, true, true, 1f, false, true, true) == ReachAssistCore.kRepair, "goal repair before the clip");
        Check(ReachAssistCore.Step(food, false, false, true, 5.9f, false, true, true) == ReachAssistCore.kClip, "clip walk before the near spot");
        Check(ReachAssistCore.Step(food, false, false, true, 6.1f, false, true, true) == ReachAssistCore.kNear, "long clip: near spot");
        Check(ReachAssistCore.Step(food, false, false, true, 2f, true, true, true) == ReachAssistCore.kNear, "a Sim at the clip's end: near spot");
        Check(ReachAssistCore.Step(food, false, false, false, 0f, false, false, true) == ReachAssistCore.kSnap, "snap last");
        Check(ReachAssistCore.Step(food, false, false, false, 0f, false, false, false) == ReachAssistCore.kKeep, "nothing: kept");
        Check(ReachAssistCore.Step(other, false, false, false, 0f, false, false, true) == ReachAssistCore.kKeep, "a policy without snap never snaps");
        ReachPolicy noClip = ReachAssistCore.Policy(Fo); noClip.ClipWalk = false;
        Check(ReachAssistCore.Step(noClip, false, false, true, 1f, false, true, true) == ReachAssistCore.kNear, "a policy without clip walk");

        // policy table
        Check(food.Grace && food.ClipWalk && food.Reach == 1.5f && food.Switch == "reachuse2" && food.HhSwitch == "reachuse2hh", "food policy");
        Check(fire.Reach == 4f && fire.MinDist == 0.5f && fire.Switch == "fireclip" && fire.HhSwitch == "firecliphh", "fire policy");
        Check(ReachAssistCore.SnapLimit(5f) == ReachAssistCore.kSnapCap && ReachAssistCore.SnapLimit(0f) == 0f && ReachAssistCore.SnapLimit(-1f) == 0f && ReachAssistCore.SnapLimit(1.5f) == 1.5f, "snap capped at 2 m");

        // snap
        Check(ReachAssistCore.SnapOk(true, 1.4f, 0.2f, 1.5f, false, false, false), "a short snap");
        Check(!ReachAssistCore.SnapOk(true, 1.6f, 0f, 1.5f, false, false, false), "too far");
        Check(!ReachAssistCore.SnapOk(true, 2.1f, 0f, 9f, false, false, false), "never past the cap");
        Check(!ReachAssistCore.SnapOk(true, 1f, 1.5f, 1.5f, false, false, false) && !ReachAssistCore.SnapOk(true, 1f, -1.5f, 1.5f, false, false, false), "another level");
        Check(!ReachAssistCore.SnapOk(true, 1f, 0f, 1.5f, true, false, false), "across a wall");
        Check(!ReachAssistCore.SnapOk(true, 1f, 0f, 1.5f, false, true, false), "into a locked room");
        Check(!ReachAssistCore.SnapOk(true, 1f, 0f, 1.5f, false, false, true), "a Sim there");
        Check(!ReachAssistCore.SnapOk(false, 1f, 0f, 1.5f, false, false, false), "another lot");

        Check(!ReachAssistCore.SnapOk(true, 1f, 0f, 1.5f, false, HhSharedCore.SnapEnd(true, false, true, 1f, 0f, 1.5f, false, true, false, false) != HhSharedCore.kEndOk, false),
            "into a room with a privacy situation (review 1211 r2-clip #3; mutant: SnapEnd without the privacy or room test)");
        Check(!ReachAssistCore.SnapOk(true, 1f, 0f, 1.5f, false, HhSharedCore.SnapEnd(true, false, true, 1f, 0f, 1.5f, false, false, false, false) != HhSharedCore.kEndOk, false),
            "through an open doorway into another room (#2)");
        Check(ReachAssistCore.SnapOk(true, 1f, 0f, 1.5f, false, HhSharedCore.SnapEnd(true, true, true, 1f, 0f, 1.5f, false, false, false, false) != HhSharedCore.kEndOk, false),
            "same room: the snap stays");

        // no walk ends on a Sim (review 1211 r2-clip #4). Hand mutants: RepairOk "return planOk" fails the second; EndOnSim
        // without kRepair (the old code tested only the clip plan) fails the fourth.
        Check(ReachAssistCore.RepairOk(true, false), "a repaired goal nobody stands on");
        Check(!ReachAssistCore.RepairOk(true, true), "a Sim on the repaired goal at plan time: not walked");
        Check(!ReachAssistCore.RepairOk(false, false), "no repaired plan");
        Check(ReachAssistCore.EndOnSim(ReachAssistCore.kRepair, true), "the repair walk ended on a Sim");
        Check(ReachAssistCore.EndOnSim(ReachAssistCore.kClip, true) && ReachAssistCore.EndOnSim(ReachAssistCore.kNear, true), "so did the clip or near walk");
        Check(!ReachAssistCore.EndOnSim(ReachAssistCore.kClip, false) && !ReachAssistCore.EndOnSim(ReachAssistCore.kGrace, true), "nobody there; the grace walk has the game's own test");

        // a cancel during the grace (review 1211 r2-clip #5, #11). Hand mutant "return simGone" (exit reason ignored, as the
        // non-strict policies did) fails the first.
        Check(HhSharedCore.GraceCancelled(false, true), "an exit reason during the grace stops the fix, any policy");
        Check(HhSharedCore.GraceCancelled(true, false), "a destroyed Sim too");
        Check(!HhSharedCore.GraceCancelled(false, false), "still blocked, not cancelled: the steps go on");

        // read again after the grace (review 1211 r2-clip #9). Hand mutant "return false" fails lines 2-4.
        Check(!HhSharedCore.GraceStale(true, true, 0.2f, 1.5f) && !HhSharedCore.GraceStale(true, true, 1.5f, 1.5f), "nothing changed, or the target moved within the goal's slack");
        Check(HhSharedCore.GraceStale(true, false, 0f, 1.5f), "the target was destroyed during the grace: kept");
        Check(HhSharedCore.GraceStale(true, true, 1.6f, 1.5f), "the target was carried off: its old place is no goal");
        Check(HhSharedCore.GraceStale(false, true, 0f, 1.5f), "the Sim left the lot, sat down or went: kept");

        // no near spot for a player's order, any policy (review 1211 r2-clip #7). Hand mutant "return reach > 0f" fails the second.
        Check(ReachAssistCore.NearOk(false, 1.5f) && ReachAssistCore.NearOk(false, 4f), "a Sim's own pick may end at the near spot");
        Check(!ReachAssistCore.NearOk(true, 1.5f) && !ReachAssistCore.NearOk(true, 4f), "a player's order never does: kitchen, food, carry, fire");
        Check(!ReachAssistCore.NearOk(false, 0f), "no reach, no near spot");

        // a stopped walk cools the case, a cancel does not (review 1211 r2-clip #10, #11). Hand mutants: "return false" (the
        // old code) fails the first, "return !walked" the second.
        Check(HhSharedCore.StoppedCools(false, false, false), "the walk failed on the way: cooldown");
        Check(!HhSharedCore.StoppedCools(false, false, true), "the player cancelled the walk: no cooldown, the re-order is a fresh case");
        Check(!HhSharedCore.StoppedCools(true, false, false) && !HhSharedCore.StoppedCools(false, true, false), "arrived, or the Sim is gone");

        // scope (the household switch needs the base switch)
        Check(ReachAssistCore.Scope(true, false, true, false) == HhSharedCore.kGo, "NPC with the base switch");
        Check(ReachAssistCore.Scope(true, true, true, true) == HhSharedCore.kGo, "household with both");
        Check(ReachAssistCore.Scope(true, true, true, false) == HhSharedCore.kExempt, "household without hh");
        Check(ReachAssistCore.Scope(true, true, false, true) == HhSharedCore.kWould, "hh alone does nothing");
        Check(ReachAssistCore.Scope(true, false, false, false) == HhSharedCore.kWould, "both off: would");
        Check(ReachAssistCore.Scope(false, false, true, true) == HhSharedCore.kExempt, "pets: humans only");

        // hand-over and the early answer
        Check(ReachAssistCore.HandOver(true, HhSharedCore.kGo) && !ReachAssistCore.HandOver(false, HhSharedCore.kGo) && !ReachAssistCore.HandOver(true, HhSharedCore.kExempt), "hand over only failed plans in scope");
        Check(ReachAssistCore.DropExitReason(false, true, false), "kept: the RouteFailed exit reason DoRoute added goes again");
        Check(!ReachAssistCore.DropExitReason(true, false, false) && !ReachAssistCore.DropExitReason(false, true, true) && !ReachAssistCore.DropExitReason(false, false, false),
            "walked, had it before, or a walk that ended: kept as is");

        // offline review additions (A7, 12-10): boundaries and policy table values that mutants showed untested
        Check(fire.SnapMax == 1.5f && food.SnapMax == 1.5f && other.SnapMax == 0f, "policy snap limits: fire 1.5, kitchen/food/carry 1.5, other none");
        Check(ReachAssistCore.Step(food, false, false, true, ReachAssistCore.kClipMax, false, false, false) == ReachAssistCore.kClip, "a clip walk of exactly kClipMax is allowed");
        ReachPolicy noReach = ReachAssistCore.Policy(Fo); noReach.Reach = 0f;
        Check(ReachAssistCore.Step(noReach, false, false, false, 0f, false, true, false) == ReachAssistCore.kKeep, "no near spot without a reach");
        Check(ReachAssistCore.SnapOk(true, 1.5f, 1f, 1.5f, false, false, false), "snap at exactly the limit and one level height");
        Check(ReachAssistCore.SnapOk(true, ReachAssistCore.kSnapCap, 0f, 9f, false, false, false), "snap at exactly the cap");
        Check(!ReachAssistCore.DropExitReason(true, true, false), "walked: the exit reason stays whatever the plan result");
        Console.WriteLine("reachassist self-check: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}

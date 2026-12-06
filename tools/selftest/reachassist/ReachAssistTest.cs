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

        // scope (the household switch needs the base switch)
        Check(ReachAssistCore.Scope(true, false, true, false) == HhSharedCore.kGo, "NPC with the base switch");
        Check(ReachAssistCore.Scope(true, true, true, true) == HhSharedCore.kGo, "household with both");
        Check(ReachAssistCore.Scope(true, true, true, false) == HhSharedCore.kExempt, "household without hh");
        Check(ReachAssistCore.Scope(true, true, false, true) == HhSharedCore.kWould, "hh alone does nothing");
        Check(ReachAssistCore.Scope(true, false, false, false) == HhSharedCore.kWould, "both off: would");
        Check(ReachAssistCore.Scope(false, false, true, true) == HhSharedCore.kExempt, "pets: humans only");

        // reachmore (docs/624): rings round a Sim
        const int Ch = ReachAssistCore.kTaskCheer, Sc = ReachAssistCore.kTaskScare;
        Check(ReachAssistCore.Task("|ParticipateInBirthdayCelebration|Interaction`2|", "|Sim|GameObject|", true, false, No, true) == Ch, "birthday cheer round the celebrant");
        Check(ReachAssistCore.Task("|Sim+Scare|Sim+BaseScare|Interaction`2|", "|Sim|", true, false, No, true) == Sc, "scare");
        Check(ReachAssistCore.Task("|Sim+StaticShock|Sim+BaseScare|Interaction`2|", "|Sim|", true, false, No, true) == Sc, "static shock: a scare");
        Check(ReachAssistCore.Task("|Sim+Scare|Sim+BaseScare|", "|Sim|", true, true, No, true) == O, "carrying a child: kept (no ring task)");
        Check(ReachAssistCore.Task("|Sim+Scare|Sim+BaseScare|", "|Toy|", false, false, No, true) == O, "a scare at an object: not a ring");
        Check(ReachAssistCore.Task("|SocialInteractionA|", "|Sim|", true, false, No, true) == O && ReachAssistCore.Task("|Sim+PillowFight|SocialInteractionA|", "|Sim|", true, false, No, true) == O
            && ReachAssistCore.Task("|PutDownChild|", "|Sim|", true, true, No, false) == O, "socials, pillow fights, put-downs: not reachmore's");
        ReachPolicy ch = ReachAssistCore.Policy(Ch), sc = ReachAssistCore.Policy(Sc);
        Check(ch.SimRing && sc.SimRing && ch.Switch == "reachmore" && ch.HhSwitch == "reachmorehh" && sc.Switch == "reachmore", "ring policies: reachmore / reachmorehh");
        Check(ch.SnapMax == 0f && sc.SnapMax == 0f && ReachAssistCore.Step(ch, false, false, false, 0f, false, false, true) == ReachAssistCore.kKeep, "rings never snap");
        Check(ch.Grace && sc.Grace && ch.ClipWalk && sc.ClipWalk, "rings: the grace first, then the clip walk");
        Check(ReachAssistCore.Step(sc, false, false, true, 3f, true, false, false) != ReachAssistCore.kClip, "a clip walk ending on a Sim: never");
        Check(ch.MinDist == ReachAssistCore.kCheerMin && ch.Reach == ReachAssistCore.kCheerMax + 1f && sc.MinDist == ReachAssistCore.kScareMin && sc.Reach == ReachAssistCore.kScareMax,
            "near spots: EA's ring (cheer one tile farther)");
        Check(!ReachAssistCore.Policy(Fo).SimRing && !ReachAssistCore.Policy(ReachAssistCore.kTaskFire).SimRing, "other tasks: no Sim target");
        Check(!ReachAssistCore.PlanKind(16, true) && !ReachAssistCore.PlanKind(18, false), "a Sim in the way or a locked door: the game's answer");

        // the near ring (step 4, every policy): a Sim in a one-tile closet, the ring behind its walls
        Check(ReachAssistCore.NearPlaceOk(1.5f, 0f, sc.MinDist, sc.Reach, false, true, false), "closet, open door: the tile outside the doorway counts");
        Check(ReachAssistCore.NearPlaceOk(1.0f, 0f, 0.5f, 4f, false, true, false), "fire policy: the same doorway place");
        Check(!ReachAssistCore.NearPlaceOk(1.5f, 0f, sc.MinDist, sc.Reach, false, true, true), "closet locked against the Sim: the doorway stays shut");
        Check(ReachAssistCore.NearPlaceOk(1.5f, 0f, sc.MinDist, sc.Reach, false, false, true), "inside a locked room the Sim already stands in: counts");
        Check(!ReachAssistCore.NearPlaceOk(1.2f, 0f, sc.MinDist, sc.Reach, true, true, false), "behind the closet's solid wall: never");
        Check(!ReachAssistCore.NearPlaceOk(0.5f, 0f, sc.MinDist, sc.Reach, false, true, false) && !ReachAssistCore.NearPlaceOk(2.8f, 0f, sc.MinDist, sc.Reach, false, true, false), "outside the ring: never");
        Check(!ReachAssistCore.NearPlaceOk(1.5f, 1.5f, sc.MinDist, sc.Reach, false, true, false), "another level: never");
        // doors (s2410: every ring place round the closet was "behind a wall")
        Check(!ReachAssistCore.WallBetween(true, true, false, false, false), "closet, open door: the place out through the doorway is not behind a wall");
        Check(ReachAssistCore.WallBetween(true, true, true, false, false), "closet, door locked against the Sim: a wall");
        Check(ReachAssistCore.WallBetween(true, false, false, false, false), "solid wall, no door: a wall");
        Check(ReachAssistCore.WallBetween(true, true, false, true, false) && ReachAssistCore.WallBetween(true, true, false, false, true), "a wall on either leg past the door: a wall");
        Check(!ReachAssistCore.WallBetween(false, false, true, true, true), "no wall on the straight line: none");
        Check(ReachAssistCore.kDoorSteps[0] == 0f && ReachAssistCore.kDoorSteps[2] == 1f
            && ReachAssistCore.NearPlaceOk(0.5f + 1f, 0f, sc.MinDist, sc.Reach, ReachAssistCore.WallBetween(true, true, false, false, false), false, false),
            "closet: the tile just outside the door (1.5 m) is a scare place");
        // s2414 geometry: the closet is lot tile 6,20 (Ben at 1194.6,1181.6), Ada outside at 1194.6,1177.6, the door on the
        // closet's -z side (the wall line z 1181.1), facing along its wall or out of it
        {
            float bx = 1194.6f, bz = 1181.6f, dx = 1194.6f, dz = 1181.1f;
            float[] along = ReachAssistCore.DoorOut(1f, 0f, dx - bx, dz - bz), outw = ReachAssistCore.DoorOut(0f, 1f, dx - bx, dz - bz);
            Check(along != null && Math.Abs(along[0]) < 0.01f && along[1] < -0.99f, "s2414: a door facing along its wall still points out towards Ada (-z)");
            Check(outw != null && outw[1] < -0.99f, "s2414: a door facing into the closet is turned out (-z)");
            int[] want = { ReachAssistCore.kDoorNear, ReachAssistCore.kDoorOk, ReachAssistCore.kDoorOk };
            bool all = true;
            for (int i = 0; i < 3; i++)
            {
                float t = ReachAssistCore.kDoorSteps[i];
                float vx = dx + along[0] * t, vz = dz + along[1] * t;
                float flat = (float)Math.Sqrt((vx - bx) * (vx - bx) + (vz - bz) * (vz - bz));
                bool wall = ReachAssistCore.WallBetween(true, true, false, false, false);  // the closet's door line only
                if (ReachAssistCore.DoorPlace(flat, 0f, sc.MinDist, sc.Reach, wall) != want[i]) all = false;
            }
            Check(all, "s2414: the doorway (0.5 m) is too near, 0.5 m and 1 m out (1.0, 1.5 m from Ben) are scare places");
            Check(ReachAssistCore.DoorPlace(1.5f, 0f, sc.MinDist, sc.Reach, ReachAssistCore.WallBetween(true, true, true, false, false)) == ReachAssistCore.kDoorWall,
                "s2414 with the closet locked against Ada: refused (a wall)");
            Check(ReachAssistCore.DoorPlace(3f, 0f, sc.MinDist, sc.Reach, false) == ReachAssistCore.kDoorFar, "past the scare ring: far");
        }
        float[] rr = ReachAssistCore.NearRadii(1f, 2.5f);
        Check(rr.Length == 4 && rr[0] == 1f && rr[3] == 2.5f, "rings 1, 1.5, 2, 2.5 m");
        Check(ReachAssistCore.NearRadii(0f, 1.5f)[0] == 0.5f && ReachAssistCore.NearRadii(0.5f, 4f).Length == 8, "rings from MinDist 0 and for fire");

        // hand-over and the early answer
        Check(ReachAssistCore.HandOver(true, HhSharedCore.kGo) && !ReachAssistCore.HandOver(false, HhSharedCore.kGo) && !ReachAssistCore.HandOver(true, HhSharedCore.kExempt), "hand over only failed plans in scope");
        Check(ReachAssistCore.DropExitReason(false, true, false), "kept: the RouteFailed exit reason DoRoute added goes again");
        Check(!ReachAssistCore.DropExitReason(true, false, false) && !ReachAssistCore.DropExitReason(false, true, true) && !ReachAssistCore.DropExitReason(false, false, false),
            "walked, had it before, or a walk that ended: kept as is");

        Console.WriteLine("reachassist self-check: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}

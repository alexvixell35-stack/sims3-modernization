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

        // no near spot for a player's order to food, kitchen or carry (review 1211 r2-clip #7). Hand mutant "return reach > 0f" fails the second.
        Check(ReachAssistCore.NearOk(false, ReachAssistCore.kTaskFood, 1.5f) && ReachAssistCore.NearOk(false, ReachAssistCore.kTaskFire, 4f), "a Sim's own pick may end at the near spot");
        Check(!ReachAssistCore.NearOk(true, ReachAssistCore.kTaskFood, 1.5f) && !ReachAssistCore.NearOk(true, ReachAssistCore.kTaskKitchen, 1.5f)
            && !ReachAssistCore.NearOk(true, ReachAssistCore.kTaskCarry, 1.5f), "a player's order never does: food, kitchen, carry");
        Check(ReachAssistCore.NearOk(true, ReachAssistCore.kTaskFire, 4f) && ReachAssistCore.NearOk(true, ReachAssistCore.kTaskCheer, 4f)
            && ReachAssistCore.NearOk(true, ReachAssistCore.kTaskComeSee, 4f) && ReachAssistCore.NearOk(true, ReachAssistCore.kTaskDance, 4f), "a player's order to fire, cheer, come and see, dance keeps it");
        Check(!ReachAssistCore.NearOk(false, ReachAssistCore.kTaskFood, 0f), "no reach, no near spot");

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
        // the snap (a teleport): household, selected and unknown-scope Sims are all player=true
        Check(ReachAssistCore.SnapRun(true, ReachAssistCore.Scope(true, true, true, true)), "snap: household, twin on, EA route failed: snaps");
        Check(!ReachAssistCore.SnapRun(true, ReachAssistCore.Scope(true, true, true, false)), "snap: household, twin off, EA route failed: no snap");
        Check(!ReachAssistCore.SnapRun(false, ReachAssistCore.Scope(true, true, true, true)), "snap: household, twin on, no failed route: no snap");
        Check(!ReachAssistCore.SnapRun(true, ReachAssistCore.Scope(true, true, false, true)), "snap: twin alone: no snap");
        Check(ReachAssistCore.SnapRun(true, ReachAssistCore.Scope(true, false, true, false)), "snap: NPC with the base switch, EA route failed: snaps");
        Check(!ReachAssistCore.SnapRun(false, ReachAssistCore.Scope(true, false, true, false)), "snap: NPC, no failed route: no snap");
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
        // doors (s2410: every ring place round the closet was "behind a wall"; s2416: every door place too, the wall test
        // counts the door). s2414/s2416 geometry: the closet is lot tile 6,20 (Ben at 1194.6,1181.6), Ada outside at
        // 1194.6,1177.6, the door on the closet's -z side: its opening centre lies exactly on the wall line z 1181.1.
        {
            float bx = 1194.6f, bz = 1181.6f, cx = 1194.6f, cz = 1181.1f;
            float[] along = ReachAssistCore.DoorOut(1f, 0f, cx - bx, cz - bz), outw = ReachAssistCore.DoorOut(0f, 1f, cx - bx, cz - bz);
            Check(along != null && Math.Abs(along[0]) < 0.01f && along[1] < -0.99f, "s2414: a door facing along its wall still points out towards Ada (-z)");
            Check(outw != null && outw[1] < -0.99f, "s2414: a door facing into the closet is turned out (-z)");
            float nx = 0f, nz = -1f, h = ReachAssistCore.kDoorHalf;
            int[] want = { ReachAssistCore.kDoorNear, ReachAssistCore.kDoorOk, ReachAssistCore.kDoorOk };
            bool all = true, legsOk = true;
            for (int i = 0; i < 3; i++)
            {
                float t = ReachAssistCore.kDoorSteps[i];
                float vx = cx + nx * t, vz = cz + nz * t;
                float flat = (float)Math.Sqrt((vx - bx) * (vx - bx) + (vz - bz) * (vz - bz));
                float[] l = new float[8];
                int cross = ReachAssistCore.DoorCross(bx, bz, vx, vz, cx, cz, nx, nz, h, l);
                if (cross != ReachAssistCore.kDoorOk) all = false;
                // neither leg reaches the wall line: the goal leg ends 0.3 m inside (z 1181.4), the place leg 0.3 m outside
                if (l[3] < cz + ReachAssistCore.kDoorGap - 0.01f || l[7] > cz - ReachAssistCore.kDoorGap + 0.01f && l[7] != vz) legsOk = false;
                if (ReachAssistCore.DoorPlace(flat, 0f, sc.MinDist, sc.Reach, cross, true, false, false) != want[i]) all = false;
            }
            Check(all, "s2416: through the open door, the opening (0.5 m from Ben) is too near, 0.5 m and 1 m out (1.0, 1.5 m) are scare places");
            Check(legsOk, "s2416: the short legs stop 0.3 m short of the wall line on each side (no ray across the door)");
            float[] lo = new float[8];
            Check(ReachAssistCore.DoorCross(bx, bz, cx, cz, cx, cz, nx, nz, h, lo) == ReachAssistCore.kDoorOk && lo[6] == cx && lo[7] == cz,
                "s2416: the place on the wall line itself: through the opening, its own leg empty");
            Check(ReachAssistCore.DoorCross(bx, bz, cx + 2f, cz - 0.5f, cx, cz, nx, nz, h, null) == ReachAssistCore.kDoorMiss,
                "a place out past the closet's solid wall (the line misses the opening): refused");
            Check(ReachAssistCore.DoorCross(bx, bz, cx, cz + 0.8f, cx, cz, nx, nz, h, null) == ReachAssistCore.kDoorSide,
                "a place on Ben's side of the wall line: not a door place");
            Check(ReachAssistCore.DoorPlace(1.5f, 0f, sc.MinDist, sc.Reach, ReachAssistCore.kDoorOk, true, true, false) == ReachAssistCore.kDoorLocked,
                "s2416 with the closet locked against Ada: refused (locked)");
            Check(ReachAssistCore.DoorPlace(1.5f, 0f, sc.MinDist, sc.Reach, ReachAssistCore.kDoorOk, false, false, false) == ReachAssistCore.kDoorRoom,
                "a place in neither of the door's rooms: refused");
            Check(ReachAssistCore.DoorPlace(1.5f, 0f, sc.MinDist, sc.Reach, ReachAssistCore.kDoorOk, true, false, true) == ReachAssistCore.kDoorWall,
                "a wall on a short leg (furniture wall, a second wall): refused");
            Check(ReachAssistCore.DoorPlace(3f, 0f, sc.MinDist, sc.Reach, ReachAssistCore.kDoorOk, true, false, false) == ReachAssistCore.kDoorFar, "past the scare ring: far");
            Check(ReachAssistCore.DoorWhy(ReachAssistCore.kDoorMiss) == "past the opening" && ReachAssistCore.DoorWhy(ReachAssistCore.kDoorWall) == "wall", "reject reasons are named");
        }
        float[] rr = ReachAssistCore.NearRadii(1f, 2.5f);
        Check(rr.Length == 4 && rr[0] == 1f && rr[3] == 2.5f, "rings 1, 1.5, 2, 2.5 m");
        Check(ReachAssistCore.NearRadii(0f, 1.5f)[0] == 0.5f && ReachAssistCore.NearRadii(0.5f, 4f).Length == 8, "rings from MinDist 0 and for fire");

        // reachprop (docs/642): the doorway rules propagated to every sibling
        {
            // reachdoor: a wall test of the older fixes (reachuse, viewlenient, socialreach) where the line runs through the
            // opening of the goal room's door
            Check(ReachAssistCore.Sight(false, false, HhSharedCore.kGo) == ReachAssistCore.kSightClear, "no wall: clear");
            Check(ReachAssistCore.Sight(true, true, HhSharedCore.kGo) == ReachAssistCore.kSightOpen && !ReachAssistCore.SightWall(ReachAssistCore.kSightOpen),
                "reachdoor on: a line through the door's opening is no wall (the closet's doorway place)");
            Check(ReachAssistCore.Sight(true, true, HhSharedCore.kWould) == ReachAssistCore.kSightWould && ReachAssistCore.SightWall(ReachAssistCore.kSightWould),
                "reachdoor off: counted as would, still a wall (proven fixes unchanged)");
            Check(ReachAssistCore.Sight(true, true, HhSharedCore.kExempt) == ReachAssistCore.kSightWall, "household Sim without reachdoorhh: a wall");
            Check(ReachAssistCore.Sight(true, false, HhSharedCore.kGo) == ReachAssistCore.kSightWall, "a real wall (or a locked door: no opening): a wall");
            // fireclip through ReachAssist: a 3x3 burning room, door on its -z wall (wall line z 0, opening 1 m), tile at the
            // room's door-side middle (0, 0.75); the doorway places 0, 0.5, 1 m out are 0.75, 1.25, 1.75 m from the tile
            ReachPolicy fp = ReachAssistCore.Policy(ReachAssistCore.kTaskFire);
            Check(fp.Switch == "fireclip" && fp.HhSwitch == "firecliphh" && !fp.NearFirst && fp.PlaceOk == null, "the table's fire policy (FrAssist sets NearFirst, PlaceOk, EA's reach)");
            float[] fl = new float[8];
            bool fireDoor = true;
            for (int i = 0; i < 3; i++)
            {
                float t = ReachAssistCore.kDoorSteps[i], vz = -t, flat = 0.75f + t;
                int cross = ReachAssistCore.DoorCross(0f, 0.75f, 0f, vz, 0f, 0f, 0f, -1f, 0.5f, fl);
                if (ReachAssistCore.DoorPlace(flat, 0f, 0.5f, 2.75f, cross, true, false, false) != ReachAssistCore.kDoorOk) fireDoor = false;
            }
            Check(fireDoor, "burning room: the doorway and the two places outside it are spray places (EA 0.5-2.5 m + 0.25 slack)");
            Check(ReachAssistCore.DoorPlace(1.25f, 0f, 0.5f, 2.75f, ReachAssistCore.kDoorOk, true, true, false) == ReachAssistCore.kDoorLocked,
                "burning room locked against the firefighter: no spraying through that door");
            Check(ReachAssistCore.DoorCross(0f, 0.75f, 1.5f, -1f, 0f, 0f, 0f, -1f, 0.5f, null) == ReachAssistCore.kDoorMiss, "a place out past the room's solid wall: refused");
            // reachprop: come and see (EA: 0.5-2 m in the target's room only)
            const int Cs = ReachAssistCore.kTaskComeSee;
            ReachPolicy cs = ReachAssistCore.Policy(Cs);
            Check(ReachAssistCore.Task("|ComeAndSeeComponent+ComeAndSee|Interaction`2|", "|PaintingBase|", false, false, No, true) == Cs, "come and see: reachprop's task");
            Check(cs.Switch == "reachprop" && cs.HhSwitch == "reachprophh" && !cs.ClipWalk && cs.SnapMax == 0f && cs.Grace, "come and see: grace, no clip walk, no snap");
            Check(cs.MinDist == ReachAssistCore.kComeSeeMin && cs.Reach == ReachAssistCore.kComeSeeMax + 1f, "come and see: EA's ring, one tile farther (the doorway)");
            Check(ReachAssistCore.Step(cs, false, false, true, 2f, false, false, true) == ReachAssistCore.kKeep && ReachAssistCore.Step(cs, false, false, false, 0f, false, true, false) == ReachAssistCore.kNear,
                "come and see: a clip walk or snap never, the near place yes");
            Check(ReachAssistCore.Task("|ComeAndSeeComponent+ComeAndSee|", "|Sim|", true, false, No, true) == O, "come and see a Sim: never (no place on a Sim)");
            Check(ReachAssistCore.Task("|ComeAndSeeComponent+ComeAndSee|", "|Painting|", false, true, No, true) != Cs, "carrying a child: kept");
            Check(ReachAssistCore.Task("|ChildUtils+PutDownChild|", "|Sim|", true, true, No, false) == O,
                "a put-down: never through ReachAssist's steps (never onto a Sim; reachplayhh's own free-floor rule)");
            // reachplay (docs/733): dance, crib, a jig's slot, catch, tag, a carried child
            const int Dn = ReachAssistCore.kTaskDance, Cr = ReachAssistCore.kTaskCrib, Mt = ReachAssistCore.kTaskMeet;
            ReachPolicy dn = ReachAssistCore.Policy(Dn), cr = ReachAssistCore.Policy(Cr), mt = ReachAssistCore.Policy(Mt);
            Check(ReachAssistCore.Task("|Stereo+DanceSolo|Interaction`2|", "|StereoCheap|Stereo|", false, false, No, true) == Dn
                && ReachAssistCore.Task("|Jukebox+Dance|Stereo+DanceSolo|", "|Jukebox|", false, false, No, true) == Dn, "dance at a stereo or a jukebox: reachplay's task");
            // the dance siblings (route-reach DANCERING, docs/733 §3): each with EA's own ring
            string[] rings = { "|Stereo+DanceSolo|Interaction`2|", "|Stereo+TurnOnInteraction|Interaction`2|", "|Stereo+FrugalTurnOff|Interaction`2|", "|Jukebox+Dance|Stereo+DanceSolo|",
                "|KaraokeMachine+DanceKaraokeMachine|Stereo+DanceSolo|", "|KaraokeMachine+WatchKaraokeMachine|Interaction`2|", "|WallMountedSpeaker+Dance|Stereo+DanceSolo|",
                "|DJTurntable+DanceSolo|Stereo+DanceSolo|", "|DJTurntable+RequestMusic|Interaction`2|", "|DJTurntable+WatchDJForTips|Interaction`2|" };
            float[] rmin = { 2f, 2f, 2f, 0.5f, 0.5f, 0.5f, 0.5f, 2f, 2f, 2f }, rmax = { 7f, 7f, 7f, 4f, 4f, 4f, 4f, 4f, 4f, 7f };
            bool ringsOk = true;
            for (int i = 0; i < rings.Length; i++)
            {
                ReachPolicy rp = ReachAssistCore.Policy(ReachAssistCore.Task(rings[i], "|X|", false, false, No, true), rings[i]);
                ringsOk &= rp.Task == Dn && rp.MinDist == rmin[i] && rp.Reach == rmax[i] && !rp.ClipWalk && rp.SnapMax == 0f;
            }
            Check(ringsOk, "dance siblings: stereo turn on / frugal off 2-7, jukebox / karaoke / wall speaker 0.5-4, DJ booth 2-4, DJ tips watch 2-7; no clip, no snap");
            Check(ReachAssistCore.DanceRing("|Stereo+DanceTogetherA|SocialInteraction|") < 0 && ReachAssistCore.Task("|Stereo+DanceSolo|Interaction`2|", "|StereoCheap|", false, true, No, true) != Dn
                && ReachAssistCore.Task("|Sim+Dance|Stereo+DanceSolo|", "|Sim|", true, false, No, false) == O && ReachAssistCore.Policy(Mt, "|Stereo+DanceSolo|").Reach == 0f,
                "control: a dance together (a social), carrying, a subclass not in the table, another task with a dance name: not a dance ring");
            Check(dn.Switch == "reachplay" && dn.HhSwitch == "reachplayhh" && !dn.ClipWalk && dn.SnapMax == 0f && dn.Grace && dn.MinDist == 2f && dn.Reach == 7f,
                "dance: EA's ring 2-7 m without its room limit; grace, no clip walk, no snap");
            Check(ReachAssistCore.Task("|Crib+PutCarriedChildInCrib|", "|CribCheap|Crib|", false, true, No, true) == Cr, "a carried child into its crib: the crib's own slot");
            Check(ReachAssistCore.Task("|Crib+PutCarriedChildInCrib|", "|CribCheap|Crib|", false, true, No, false) == O, "another object's slot on the way: kept");
            Check(!cr.ClipWalk && cr.SnapMax == 0f && cr.Reach == 0f && cr.Grace && ReachAssistCore.SlotOnly(Cr), "crib: grace and goal repair only (never clip into a crib, never snap)");
            Check(ReachAssistCore.Step(cr, false, false, true, 1f, false, true, true) == ReachAssistCore.kKeep && ReachAssistCore.Step(cr, false, true, false, 0f, false, false, false) == ReachAssistCore.kRepair,
                "crib: a clip walk, near spot or snap never; the repaired goal yes");
            Check(ReachAssistCore.Task("|Sim+PillowFight|SocialInteractionA|", "|Sim|", true, false, No, false) == Mt
                && ReachAssistCore.Task("|PlayCatchSocialInteraction|SocialInteractionA|", "|Sim|", true, false, No, false) == Mt, "a pillow fight's or catch social's jig slot: meet");
            Check(ReachAssistCore.Task("|MagicWand+SpellcastingDuel|Interaction`2|", "|Sim|", true, false, No, false) == Mt
                && ReachAssistCore.Task("|MagicWand+CastGoodLuckCharm|MagicWand+CastSpell|Interaction`2|", "|Sim|", true, false, No, false) == Mt
                && ReachAssistCore.Task("|MagicWand+BeTargetOfSpell|Interaction`2|", "|Sim|", true, false, No, false) == Mt
                && ReachAssistCore.Task("|MagicWand+SpellcastingDuel|Interaction`2|", "|Sim|", true, false, No, true) == O
                && ReachAssistCore.Task("|MagicWand+PracticeSpellCasting|Interaction`2|", "|Sim|", true, false, No, false) == O,
                "the wand duel and a two-person spell's jig slots: meet; the partner itself and practice (its plan is checked): kept");
            Check(ReachAssistCore.Task("|Sim+PillowFight|SocialInteractionA|", "|Sim|", true, false, No, true) == O && !mt.ClipWalk && mt.SnapMax == 0f && ReachAssistCore.SlotOnly(Mt),
                "meet: never the partner itself, never a clip walk or snap");
            Check(!ReachAssistCore.SlotOnly(Dn) && !ReachAssistCore.SlotOnly(ReachAssistCore.kTaskComeSee), "dance and come and see: point routes");
            Check(ReachAssistCore.MeetMove(false, true, HhSharedCore.kGo) && ReachAssistCore.MeetMove(true, false, HhSharedCore.kGo) && !ReachAssistCore.MeetMove(true, true, HhSharedCore.kGo)
                && !ReachAssistCore.MeetMove(false, true, HhSharedCore.kWould), "catch: the jig moves only when a player cannot reach it, in scope");
            Check(ReachAssistCore.TagPlaceOk(0.7f, 0f, false) && ReachAssistCore.TagPlaceOk(2.5f, 0.5f, false) && !ReachAssistCore.TagPlaceOk(2.6f, 0f, false)
                && !ReachAssistCore.TagPlaceOk(1f, 0f, true) && !ReachAssistCore.TagPlaceOk(1f, 2f, false), "tag: a near place inside EA's 3 m reach, no wall, same level");
            Check(ReachAssistCore.ChildFacing(new bool[] { true, true }) == 0 && ReachAssistCore.ChildFacing(new bool[] { false, false, true }) == 2
                && ReachAssistCore.ChildFacing(new bool[] { false, false }) < 0 && ReachAssistCore.ChildFacing(null) < 0, "child: the least turn with a free spot; none: kept (no snap)");
        }

        // hand-over and the early answer
        Check(ReachAssistCore.HandOver(true, HhSharedCore.kGo) && !ReachAssistCore.HandOver(false, HhSharedCore.kGo) && !ReachAssistCore.HandOver(true, HhSharedCore.kExempt), "hand over only failed plans in scope");
        Check(ReachAssistCore.DropExitReason(false, true, false), "kept: the RouteFailed exit reason DoRoute added goes again");
        Check(!ReachAssistCore.DropExitReason(true, false, false) && !ReachAssistCore.DropExitReason(false, true, true) && !ReachAssistCore.DropExitReason(false, false, false),
            "walked, had it before, or a walk that ended: kept as is");

        Console.WriteLine("reachassist self-check: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}

using System;
using Ts3Fixes;

// Offline checks of ClipAnimCore (clipanim / clipanimhh, docs/882) with the ReachAssist and blockeduse rules it rides.
static class ClipAnimTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int S = ClipAnimCore.kSlot, P = ClipAnimCore.kPoint, N = ClipAnimCore.kNone;

        // the allow list (names as RuNames writes them)
        Check(ClipAnimCore.Act("|Toilet+UseToilet|Interaction`2|InteractionInstance|", "|ToiletCheap|Toilet|GameObject|", false) == S, "toilet");
        Check(ClipAnimCore.Act("|UberToilet+UseToilet|", "|UberToilet|", false) == S, "another toilet class by the nested name");
        Check(ClipAnimCore.Act("|Toilet+Vomit|", "|ToiletCheap|Toilet|", false) == S, "vomit at the toilet");
        Check(ClipAnimCore.Act("|Bathtub+TakeBath|", "|BathtubCheap|Bathtub|", false) == S, "bath");
        Check(ClipAnimCore.Act("|Shower+TakeShower|", "|ShowerCheap|Shower|", false) == S, "shower");
        Check(ClipAnimCore.Act("|Sink+BrushTeeth|", "|SinkCheap|Sink|", false) == S, "brush teeth");
        Check(ClipAnimCore.Act("|Bookshelf_ReadSomething|Interaction`2|", "|BookshelfCheap|Bookshelf|", false) == S, "bookshelf");
        Check(ClipAnimCore.Act("|Mirror+CheckSelfOutInMirror|", "|MirrorWall|Mirror|", false) == S, "mirror");
        Check(ClipAnimCore.Act("|VanityDresser+AdmireSelf|", "|VanityDresser|", false) == S, "vanity");
        Check(ClipAnimCore.Act("|ComeAndSeeComponent+ComeAndSee|", "|SculptureFloor|", false) == P, "come and see: a ring");

        // controls: not on the list, a Sim, a crib, a child
        Check(ClipAnimCore.Act("|Fridge_Have|", "|FridgeCheap|Fridge|", false) == N, "reachuse2's task");
        Check(ClipAnimCore.Act("|Toilet+UseToilet|", "|Sim|", true) == N, "a Sim as target");
        Check(ClipAnimCore.Act("", "|Toilet|", false) == N && ClipAnimCore.Act(null, "|Toilet|", false) == N, "no interaction");
        Check(ClipAnimCore.Act("|Crib+ComeAndSee|", "|Crib|GameObject|", false) == N, "a crib as target");
        Check(ClipAnimCore.Act("|ComeAndSeeComponent+ComeAndSee|", "|Crib|GameObject|", false) == N, "come and see a crib: never");
        Check(ClipAnimCore.Act("|ComeAndSeeComponent+ComeAndSee|", "|HighChairCheap|HighChairBase|", false) == N, "a high chair as target");
        Check(ClipAnimCore.Act("|Toilet+PottyTrainToddler+UseToilet|", "|Toilet|", false) == N, "an act on a toddler");
        Check(ClipAnimCore.Act("|Bathtub+GiveBabyBath+TakeBath|", "|Bathtub|", false) == N, "an act on a baby");
        Check(ClipAnimCore.Act("|Sink+WashHands|", "|Sink|", false) == N, "not ranked: not listed");
        Check(ClipAnimCore.Act("|Toilet+UseToiletNow|", "|Toilet|", false) == N, "a name that only starts like a listed one");

        // the route must be the act's own
        Check(ClipAnimCore.Mine(S, true, true), "slot act, slot plan to its target");
        Check(!ClipAnimCore.Mine(S, false, true), "slot act, point plan: kept");
        Check(!ClipAnimCore.Mine(S, true, false), "slot act, another object's slots: kept");
        Check(ClipAnimCore.Mine(P, false, true), "point act, point plan at its target");
        Check(!ClipAnimCore.Mine(P, true, true), "point act, slot plan: kept");
        Check(!ClipAnimCore.Mine(P, false, false), "point act, a plan elsewhere: kept");
        Check(!ClipAnimCore.Mine(N, true, true) && !ClipAnimCore.Mine(N, false, true), "no act");

        // the policy
        ReachPolicy p = ClipAnimCore.Policy();
        Check(p.Task == ClipAnimCore.kTaskAnim && p.Switch == "clipanim" && p.HhSwitch == "clipanimhh", "switch names");
        Check(p.Grace && p.Strict && p.ClipWalk, "grace first, strict ends, clip walk");
        Check(p.Reach == 2.5f && p.MinDist == 0.7f && p.SnapMax == 1.5f, "reach 2.5, not nearer than 0.7, snap 1.5");
        Check(ClipAnimCore.kTaskAnim != ReachAssistCore.kTaskOther && ClipAnimCore.kTaskAnim != ReachAssistCore.kTaskFire && ClipAnimCore.kTaskAnim != ReachAssistCore.kTaskFood
            && ClipAnimCore.kTaskAnim != ReachAssistCore.kTaskKitchen && ClipAnimCore.kTaskAnim != ReachAssistCore.kTaskCarry, "the task id is its own");
        Check(ReachAssistCore.SnapLimit(p.SnapMax) == 1.5f && ReachAssistCore.kSnapSlot <= 2f, "snap limits: point 1.5 m, slot 2 m");

        // scope: household variants act only with the base switch
        Check(ReachAssistCore.Scope(true, false, true, false) == HhSharedCore.kGo, "NPC with clipanim");
        Check(ReachAssistCore.Scope(true, true, true, true) == HhSharedCore.kGo, "household with both");
        Check(ReachAssistCore.Scope(true, true, true, false) == HhSharedCore.kExempt, "household without clipanimhh");
        Check(ReachAssistCore.Scope(true, true, false, true) == HhSharedCore.kWould, "clipanimhh alone does nothing");
        Check(ReachAssistCore.Scope(true, false, false, false) == HhSharedCore.kWould, "off: would");

        // the order of steps with this policy (ReachAssistCore.Step)
        Check(ReachAssistCore.Step(p, true, true, true, 1f, false, true, true) == ReachAssistCore.kGrace, "the grace first");
        Check(ReachAssistCore.Step(p, false, false, true, 3f, false, true, true) == ReachAssistCore.kClip, "then the clip walk");
        Check(ReachAssistCore.Step(p, false, false, true, 3f, true, false, false) == ReachAssistCore.kKeep, "never a clip walk that ends on a Sim");
        Check(ReachAssistCore.Step(p, false, false, false, 0f, false, true, true) == ReachAssistCore.kNear, "then the near spot");
        Check(ReachAssistCore.Step(p, false, false, false, 0f, false, false, true) == ReachAssistCore.kSnap, "then the snap");
        Check(ReachAssistCore.Step(p, false, false, false, 0f, false, false, false) == ReachAssistCore.kKeep, "else the game's answer");
        Check(!ReachAssistCore.PlanKind(18, false) && !ReachAssistCore.PlanKind(16, true) && !ReachAssistCore.PlanKind(1, false), "a locked portal, a Sim as blocker, a plan that succeeded: not a case");
        Check(!BlockedUseCore.Kind(18, false) && !BlockedUseCore.Kind(16, true), "the same for slot plans");

        // strict end tests
        Check(ClipAnimCore.EndOk(true, false, false), "a free place");
        Check(!ClipAnimCore.EndOk(false, false, false), "EA's test says covered: never inside furniture or a wall");
        Check(!ClipAnimCore.EndOk(true, true, false), "never into a crib");
        Check(!ClipAnimCore.EndOk(true, false, true), "never on a Sim");
        Check(ClipAnimCore.SnapOk(true, true, true), "snap: free, the Sim's room, after a failed plan");
        Check(!ClipAnimCore.SnapOk(false, true, true), "snap: the place is not free");
        Check(!ClipAnimCore.SnapOk(true, false, true), "snap: another room (a door, a lock or a privacy situation would be passed)");
        Check(!ClipAnimCore.SnapOk(true, true, false), "snap: never instead of a walk that has a plan");
        Check(ClipAnimCore.NearOk(false) && !ClipAnimCore.NearOk(true), "a player's order is not done from a near spot");

        // the slot a plan through objects ends on
        Check(ClipAnimCore.EndSlot(new float[] { 2f, 0.1f, 0.2f }, 3) == 1, "the wanted slot nearest the plan's end");
        Check(ClipAnimCore.EndSlot(new float[] { 0.2f, 0.1f }, 2) == 1, "the nearest of two matching slots");
        Check(ClipAnimCore.EndSlot(new float[] { 0.3f }, 1) == 0, "exactly the match distance");
        Check(ClipAnimCore.EndSlot(new float[] { 0.31f, float.MaxValue }, 2) < 0, "the plan ends off every free slot: kept");
        Check(ClipAnimCore.EndSlot(new float[] { 0.1f, 0.05f }, 1) == 0, "only the first n slots");
        Check(ClipAnimCore.EndSlot(new float[0], 0) < 0, "no slots");

        // the grace: the waiter's own (npcclipgrace), household never shorter than the shared grace
        Check(HhSharedCore.GraceMs(HhSharedCore.GraceFor(2.5f, 1f, true, true)) == 1000, "NPC grace with npcclipgrace: 1 s");
        Check(HhSharedCore.GraceMs(HhSharedCore.GraceFor(2.5f, 1f, true, false)) == 2500, "household grace: the shared 2.5 s");
        Check(HhSharedCore.GraceMs(HhSharedCore.GraceFor(2.5f, 1f, false, true)) == 2500, "npcclipgrace off: the shared grace");

        Console.WriteLine("clipanim self-check: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}

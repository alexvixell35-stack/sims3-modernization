namespace Ts3Fixes
{
    // Game-independent rules of clipanim / clipanimhh (ClipAnim.cs, docs/882), checked offline by tools/selftest/clipanim.
    //
    // An object animation that needs the Sim on a routing slot (toilet, tub, shower, sink, bookshelf, mirror) or on a ring
    // round its target (come and see) ends with the route-fail balloon when furniture closes the way to a place that is
    // itself free. The rules here say which interactions count (the allow list, from the route-failure ranking of
    // tools/static/clipanim-rank.py), which route form each may use, and the strict tests every end place must pass:
    // free by EA's own tests, in no crib, on no Sim, in the Sim's own room for a snap. The steps and their order are
    // ReachAssist's (ReachAssistCore.cs: grace, repaired goal, clip walk, near spot, snap) and blockeduse's for slot routes
    // (walk up, clip, snap); nothing here plans or moves.
    public static class ClipAnimCore
    {
        public const int kTaskAnim = 5;  // a ReachAssist task (ReachAssistCore.kTask* end at 4)
        public const int kNone = 0, kSlot = 1, kPoint = 2;
        public const float kReach = 2.5f, kMinDist = 0.7f, kSnapMax = 1.5f, kSlotMatch = 0.3f;

        static bool Has(string chain, string part) { return chain != null && chain.IndexOf(part) >= 0; }

        static bool HasAny(string chain, string[] parts)
        {
            foreach (string p in parts) if (Has(chain, p)) return true;
            return false;
        }

        // The allow list: names of the interaction's class or a base class as ReachUse's RuNames writes them (a nested
        // class with its owner, each name between bars). Slot acts play on a routing slot of their target; point acts
        // stand on a ring round it. Household route-fail lines of 1,311 logs (docs/882 §2): UseToilet 4,204, TakeBath
        // 1,158, TakeShower 521, BrushTeeth 494, ComeAndSee 452, Bookshelf_ReadSomething 410, CheckSelfOutInMirror 136,
        // AdmireSelf 111; Vomit is UseToilet's sibling at the same slot (NPC route jobs 446).
        static readonly string[] kSlotActs = { "+UseToilet|", "+Vomit|", "+TakeBath|", "+TakeShower|", "+BrushTeeth|", "|Bookshelf_ReadSomething|",
            "+CheckSelfOutInMirror|", "+AdmireSelf|" };
        static readonly string[] kPointActs = { "+ComeAndSee|" };
        // never: a crib or anything a small child lies or sits in as the target, and acts on a child
        static readonly string[] kNeverTargets = { "|Crib|", "|HighChair", "|PlayPen", "|Stroller", "|BabySwing", "|BassinetBase" };
        static readonly string[] kNeverActs = { "Crib", "Toddler", "Baby", "Child" };

        // The act of a running interaction: kSlot, kPoint or kNone. A Sim as target is never one (never end on a Sim).
        public static int Act(string ia, string target, bool targetIsSim)
        {
            if (ia == null || ia.Length == 0 || targetIsSim) return kNone;
            if (HasAny(target, kNeverTargets) || HasAny(ia, kNeverActs)) return kNone;
            if (HasAny(ia, kSlotActs)) return kSlot;
            return HasAny(ia, kPointActs) ? kPoint : kNone;
        }

        // The failed route must be the act's own: a slot act's plan to slots of its own target, a point act's point plan
        // that goes to its target. A slot act's point plan (a walk into the room, a line) and a plan to another object's
        // slots keep the game's answer.
        public static bool Mine(int act, bool slotRoute, bool atOwnTarget)
        {
            if (!atOwnTarget) return false;
            return slotRoute ? act == kSlot : act == kPoint;
        }

        // The policy: clipanim for Sims the player does not control, clipanimhh for household and selected Sims (acts only
        // with clipanim). Grace first (the waiter's own: npcclipgrace applies), strict end tests.
        public static ReachPolicy Policy()
        {
            ReachPolicy p = new ReachPolicy();
            p.Task = kTaskAnim; p.Switch = "clipanim"; p.HhSwitch = "clipanim" + "hh";
            p.Grace = true; p.ClipWalk = true; p.Strict = true;
            p.Reach = kReach; p.MinDist = kMinDist; p.SnapMax = kSnapMax;
            return p;
        }

        // An end place (the end of a walk through objects, the place of a snap): free by EA's own test (the slot test
        // for a slot, the routable-point and obstruction tests for a point), in no crib, no Sim on it.
        public static bool EndOk(bool eaClear, bool crib, bool simThere) { return eaClear && !crib && !simThere; }

        // A snap, on top of EndOk and ReachAssistCore.SnapOk / blockeduse's limits: only inside the room the Sim stands in
        // (no door, no lock and no privacy situation is passed), and only after the act's own plan failed.
        public static bool SnapOk(bool endOk, bool sameRoom, bool planFailed) { return endOk && sameRoom && planFailed; }

        // The near spot (a point act done from the nearest free place within kReach): never for a player's order, which
        // is done at its own place or gets the game's answer.
        public static bool NearOk(bool playerOrder) { return !playerOrder; }

        // The slot a plan through objects ends on: the wanted slot nearest its end, within kSlotMatch. -1 = none (the
        // plan ends somewhere else: kept).
        public static int EndSlot(float[] distToEnd, int n)
        {
            int best = -1;
            for (int i = 0; i < n; i++)
                if (distToEnd[i] <= kSlotMatch && (best < 0 || distToEnd[i] < distToEnd[best])) best = i;
            return best;
        }
    }
}

namespace Ts3Fixes
{
    // Game-independent rules of UnseenSkipWalk.cs (unseenskipwalk, docs/893 §2), checked offline by
    // tools/selftest/unseenskipwalk.
    //
    // An NPC nobody can see, whose route plan to an unseen lot failed once inside a lot-travel interaction (GoHome,
    // VisitLot, VisitCommunityLot, GoToLot, GoToCommunityLot), is placed on outdoor ground of that lot and the same route is
    // planned once more from there; EA's interaction then goes on as after any plan. Household and selected Sims are never
    // a case; a Sim of unknown scope counts as household (npc false).
    public static class UnseenSkipWalkCore
    {
        // Decide's answers. kNone: not a case, nothing counted. kGo: look for a spot. The others: EA's failed plan stands.
        public const int kNone = 0, kGo = 1, kSeen = 2, kGroup = 3, kLot = 4, kDestSeen = 5, kLoop = 6;

        // ufplan's why code for "unseen" (UnseenFallbackCore.kSeen is 0; 3 household, 4 active lot, 6 near viewers, 7 held, -1 none)
        public const int kWhyUnseen = 0;

        // the goal of a travel plan lies on the lot or this near its position (lot plans end at the mailbox, the door or the edge)
        public const float kGoalMaxM = 64f;

        public struct Case
        {
            public bool Failed;       // the plan did not succeed (a cut plan too)
            public bool OwnTask;      // Route.Plan in the Sim's own script task (EA's interaction waits for its answer)
            public bool Nested;       // our own plan from the new spot
            public bool Travel;       // the Sim's running interaction is one of the lot trips, its target a lot
            public bool Npc;          // not a household or selected Sim, scope known
            public int Why;           // ufplan's why code for the Sim
            public bool Standing;     // on foot, standing, not riding or ridden, not in a tomb or hidden room
            public bool Plain;        // a human child or older carrying nobody
            public int Followers;     // Sims the interaction takes along; < 0 = could not be read
            public bool HorseLater;   // GoHome of a household with pets: EA may add the horse as a follower after the plan
            public bool LotKind;      // an ordinary lot: not the world lot, the active household's lot, a moving houseboat, an apartment shell, a resort or a diving lot
            public bool OnLot;        // the Sim already stands on the lot
            public bool GoalOnLot;    // the failed plan's goal belongs to the lot
            public bool LotUnseen;    // the lot is not the camera's or the active one and its position is far from every viewer
            public bool Loop;         // the Sim was placed by this fix a moment ago
        }

        public static int Decide(Case k)
        {
            if (!k.Failed || !k.OwnTask || k.Nested || !k.Travel || !k.Npc) return kNone;
            if (k.Why != kWhyUnseen || !k.Standing) return kSeen;
            if (!k.Plain || k.Followers != 0 || k.HorseLater) return kGroup;
            if (!k.LotKind || k.OnLot || !k.GoalOnLot) return kLot;
            if (!k.LotUnseen) return kDestSeen;
            if (k.Loop) return kLoop;
            return kGo;
        }

        // worldLot: the goal lies on the world lot (street, pavement, the mailbox edge). The distance rule is for those
        // goals only: a goal on another real lot inside the circle is another errand, not this trip (review 12-11 F3).
        public static bool GoalOnLot(bool goalValid, bool sameLot, bool worldLot, float xzDistM)
        {
            if (!goalValid) return false;
            return sameLot || (worldLot && xzDistM >= 0f && xzDistM <= kGoalMaxM);
        }

        // A Sim placed twice within the window is in a loop the game drives: the second failed plan is left to EA.
        public static bool Loop(bool have, long last, long now, long window)
        {
            if (!have) return false;
            long d = now - last;
            return d >= 0 && d < window;  // a clock that ran backwards (a load) does not hold the Sim
        }

        // uswcascade (docs/893 §7): where the decision sits inside EA's Lot.PlanRouteIntoLot, which plans up to four times
        // in one call (cached entry spot, front-door spot, mailbox, PlanToLotEx) on the same Route from the same start.
        // A failure of an early step is normal (a stale cached spot, a door locked to this Sim) and the next step may walk;
        // only a failure that is about the start holds for every later step. Step: kStepOutside = not inside a cascade
        // (or the switch off): unseenskipwalk decides as before; kStepNow = a start-side failure, decide now and spare the
        // later steps; kStepDefer = leave it to EA's next step, decide once at the end of the cascade.
        public const int kStepOutside = 0, kStepNow = 1, kStepDefer = 2;

        // RoutePlanResultType values of the start side (SimIFace: 4 NoStartSpecified, 5 StartObjectNotFound,
        // 6 StartObjectHasNoSlots, 7 StartObjectHasNoMatchingSlots, 8 StartObjectHasNoUnobstructedSlots). 9 (start blocked
        // by a Sim) passes when that Sim moves, so it is not one.
        public static bool StartSide(int resultType) { return resultType >= 4 && resultType <= 8; }

        public static int CascadeStep(bool armed, bool inCascade, int resultType)
        {
            if (!armed || !inCascade) return kStepOutside;
            return StartSide(resultType) ? kStepNow : kStepDefer;
        }

        // At the end of the cascade: decide only when a step was deferred and EA's last step failed too.
        public static bool CascadeEnd(bool deferred, bool finalFailed) { return deferred && finalFailed; }

        // uswcascade counter offsets from kCascadeSlot (docs/registry.md 9540-9549)
        public const int kCascadeSlot = 9540;
        public const int kCcDeferred = 0, kCcNow = 1, kCcWalked = 2, kCcEnd = 3, kCcPlaced = 4, kCcReplanOk = 5, kCcReplanFail = 6, kCcErrors = 7;

        // Spot's answers
        public const int kSpotOk = 0, kSpotNone = 1, kSpotSeen = 2, kSpotBad = 3, kSpotStale = 4;

        public struct SpotCase
        {
            public bool Found;        // EA's placement search answered and its walk-off check passed (SafeSpot)
            public bool StillCase;    // after the search (it may yield): the Sim is there, still an unseen NPC in the same interaction, off the lot
            public bool OnLot;        // the spot is on the target lot
            public bool Ground;       // outdoor ground (room 0 at terrain height): never a room, so never a locked one or a crib's
            public bool Water;        // in a pool or under the ground outdoors
            public bool Hidden;       // tomb or hidden room
            public bool SimThere;     // another Sim stands on it
            public bool Unseen;       // the spot itself is out of every view
        }

        public static int Spot(SpotCase s)
        {
            if (!s.Found) return kSpotNone;
            if (!s.StillCase) return kSpotStale;
            if (!s.OnLot || !s.Ground || s.Water || s.Hidden || s.SimThere) return kSpotBad;
            if (!s.Unseen) return kSpotSeen;
            return kSpotOk;
        }

        // counter offsets from the fix's first slot (docs/registry.md 6966-6977)
        public const int kCCases = 0, kCPlaced = 1, kCReplanOk = 2, kCReplanFail = 3, kCSeen = 4, kCDestSeen = 5, kCLot = 6, kCGroup = 7,
            kCLoop = 8, kCNoSpot = 9, kCSpotBad = 10, kCErrors = 11;

        // the counter of an answer that is not kGo (-1: none)
        public static int DecideCounter(int d)
        {
            switch (d)
            {
                case kSeen: return kCSeen;
                case kGroup: return kCGroup;
                case kLot: return kCLot;
                case kDestSeen: return kCDestSeen;
                case kLoop: return kCLoop;
                default: return -1;
            }
        }
        public static int SpotCounter(int s)
        {
            switch (s)
            {
                case kSpotNone: return kCNoSpot;
                case kSpotSeen: return kCDestSeen;
                case kSpotBad: return kCSpotBad;
                case kSpotStale: return kCSeen;
                default: return -1;
            }
        }
    }
}

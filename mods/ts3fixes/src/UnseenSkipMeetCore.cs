namespace Ts3Fixes
{
    // Game-independent rules of UnseenSkipMeet.cs (unseenskipmeet, docs/2002), checked offline by tools/selftest/unseenskipmeet.
    //
    // unseenskipwalk's sibling for group outings. A follower of a GoHereWithSituation (EA's FollowerMeetUpAtPoint) plans to a
    // ring round the meeting point (GoHereWithHoldingInteraction.Run, the radius branch) up to kNumberOfTimesToRoute (3)
    // times, each from a point moved at random; a failed walk counts as a success when the Sim ends within
    // kMaxFollowerRadius (3.5 m) of the meeting point. An NPC follower nobody can see whose first plan failed is placed on
    // outdoor ground within kMeetMaxM of the meeting point and the same route is planned once more from there: a plan that
    // works is walked (a step or two), one that fails leaves the Sim inside EA's own success radius. Household and selected
    // Sims are never a case, and neither is a group with one of them in it; a Sim of unknown scope counts as household.
    public static class UnseenSkipMeetCore
    {
        // Decide's answers. kNone: not a case, nothing counted. kGo: look for a spot. The others: EA's failed plan stands.
        public const int kNone = 0, kGo = 1, kSeen = 2, kGroup = 3, kKind = 4, kGoal = 5, kDestSeen = 6, kLoop = 7;

        // the spot must lie this near the meeting point: EA's kMaxFollowerRadius (3.5 m) minus a margin, so the follower is
        // inside EA's own success radius even when the plan from the spot fails
        public const float kMeetMaxM = 3f;

        // ufplan's why code for "unseen" (as UnseenSkipWalkCore.kWhyUnseen)
        public const int kWhyUnseen = 0;

        public struct Case
        {
            public bool Failed;        // the plan did not succeed (a cut plan too)
            public bool OwnTask;       // Route.Plan in the Sim's own script task (EA's Run waits for the answer)
            public bool Nested;        // our own plan from the new spot (unseenskipwalk's and this fix's share one mark)
            public bool Meet;          // the running interaction is a FollowerMeetUpAtPoint with a live group, in its radius branch
            public bool Npc;           // not a household or selected Sim, scope known
            public int Why;            // ufplan's why code for the Sim
            public bool Standing;      // on foot, standing, not riding or ridden, not in a tomb or hidden room
            public bool Plain;         // a human child or older carrying nobody
            public bool PlayerInGroup; // the leader or another follower is a household or selected Sim (or of unknown scope)
            public bool Special;       // a boat, a swim, a hover train station, a horse lane or the radius flag unread: EA's legs
            public bool GoalValid;     // the plan's meeting point could be read
            public bool GoalActiveLot; // the meeting point is on the active household's lot
            public bool GoalUnseen;    // the meeting point is out of every view
            public bool Loop;          // the Sim was placed by this fix a moment ago
        }

        public static int Decide(Case k)
        {
            if (!k.Failed || !k.OwnTask || k.Nested || !k.Meet || !k.Npc) return kNone;
            if (k.Why != kWhyUnseen || !k.Standing) return kSeen;
            if (!k.Plain || k.PlayerInGroup) return kGroup;
            if (k.Special) return kKind;
            if (!k.GoalValid || k.GoalActiveLot) return kGoal;
            if (!k.GoalUnseen) return kDestSeen;
            if (k.Loop) return kLoop;
            return kGo;
        }

        // Spot's answers
        public const int kSpotOk = 0, kSpotNone = 1, kSpotSeen = 2, kSpotBad = 3, kSpotStale = 4;

        public struct SpotCase
        {
            public bool Found;         // EA's placement search (FindGoodLocation for the Sim's footprint) answered
            public bool StillCase;     // after the search (it may yield): still an unseen NPC in the same interaction
            public float DistM;        // the spot's distance from the meeting point (x/z)
            public bool Ground;        // outdoor ground (room 0 at terrain height): never a room, so never a locked one
            public bool Water;         // in a pool or under the ground outdoors
            public bool Hidden;        // tomb or hidden room
            public bool ActiveLot;     // on the active household's lot
            public bool SimThere;      // another Sim stands on it
            public bool Unseen;        // the spot itself is out of every view
        }

        public static int Spot(SpotCase s)
        {
            if (!s.Found) return kSpotNone;
            if (!s.StillCase) return kSpotStale;
            if (!(s.DistM >= 0f && s.DistM <= kMeetMaxM) || !s.Ground || s.Water || s.Hidden || s.ActiveLot || s.SimThere) return kSpotBad;
            if (!s.Unseen) return kSpotSeen;
            return kSpotOk;
        }

        // A Sim placed twice within the window is in a loop the game drives: the second failed plan is left to EA.
        public static bool Loop(bool have, long last, long now, long window)
        {
            if (!have) return false;
            long d = now - last;
            return d >= 0 && d < window;  // a clock that ran backwards (a load) does not hold the Sim
        }

        // counter offsets from kSlot (docs/registry.md 9600-9611)
        public const int kSlot = 9600;
        public const int kCCases = 0, kCPlaced = 1, kCReplanOk = 2, kCReplanFail = 3, kCSeen = 4, kCDestSeen = 5, kCGroup = 6, kCKind = 7,
            kCGoal = 8, kCLoop = 9, kCNoSpot = 10, kCErrors = 11;

        // compare mode (switch set off after an armed load): a spot that would be taken (docs/registry.md 9830, reservation fixes-9830)
        public const int kWouldSlot = 9830;

        // names for the did: lines
        public static string DecideName(int d)
        {
            switch (d)
            {
                case kSeen: return "seen";
                case kGroup: return "group";
                case kKind: return "kind";
                case kGoal: return "goal";
                case kDestSeen: return "point seen";
                case kLoop: return "loop";
                default: return "none";
            }
        }
        public static string SpotName(int s)
        {
            switch (s)
            {
                case kSpotNone: return "none";
                case kSpotSeen: return "seen";
                case kSpotBad: return "bad";
                case kSpotStale: return "stale";
                default: return "ok";
            }
        }

        // the counter of an answer that is not kGo (-1: none)
        public static int DecideCounter(int d)
        {
            switch (d)
            {
                case kSeen: return kCSeen;
                case kGroup: return kCGroup;
                case kKind: return kCKind;
                case kGoal: return kCGoal;
                case kDestSeen: return kCDestSeen;
                case kLoop: return kCLoop;
                default: return -1;
            }
        }

        // the counter of a spot answer that is not kSpotOk (a spot in view counts as "destination seen", a stale case as "seen")
        public static int SpotCounter(int s)
        {
            switch (s)
            {
                case kSpotNone: case kSpotBad: return kCNoSpot;
                case kSpotSeen: return kCDestSeen;
                case kSpotStale: return kCSeen;
                default: return -1;
            }
        }
    }
}

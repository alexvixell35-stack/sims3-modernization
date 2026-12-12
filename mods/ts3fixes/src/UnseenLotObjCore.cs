namespace Ts3Fixes
{
    // Game-independent rules of UnseenLotObj.cs (unseenlotobj, docs/2005 §2), checked offline by tools/selftest/unseenlotobj.
    //
    // An NPC nobody can see, whose own-task Route.Plan to an object on the lot it stands on was cut by the unseen deadline,
    // is placed on a free routable spot next to that object (EA's FindGoodLocationNearbyOnLevel on the object's level) and the
    // same route is planned once more from there; EA's interaction then goes on as after any plan. Household and selected
    // Sims are never a case; a Sim of unknown scope counts as household (npc false).
    public static class UnseenLotObjCore
    {
        // Decide's answers. kNone: not a case, nothing counted. kGo: look for a spot. The others: the cut stands (the unseen
        // fallback's own recovery runs as without the switch).
        public const int kNone = 0, kGo = 1, kSeen = 2, kGroup = 3, kLot = 4, kNear = 5, kLoop = 6, kMemo = 7;

        // Spot's answers
        public const int kSpotOk = 0, kSpotNone = 1, kSpotBad = 2, kSpotClosed = 3, kSpotSeen = 4;

        // ufplan's why code for "unseen" (UnseenFallbackCore.kSeen is 0)
        public const int kWhyUnseen = 0;

        // the plan's goal belongs to the object when it lies this near it (slot, radius and line routes end within ~2 m)
        public const float kGoalNearM = 3f;
        // a Sim this near the goal already is not moved (the cut plan was a short one; a move would gain nothing)
        public const float kMinMoveM = 3f;
        // the spot EA's placement search gives must lie this near the object
        public const float kSpotNearM = 3f;

        public struct Case
        {
            public bool Cut;          // the plan was cut by the unseen deadline (phase A), not a proven failure
            public bool OwnTask;      // Route.Plan in the Sim's own script task (EA's interaction waits for its answer)
            public bool Npc;          // not a household or selected Sim, scope known
            public bool Object;       // the running interaction's target is a plain object (not a Sim, Terrain or Lot), in the world
            public int Why;           // ufplan's why code for the Sim
            public bool Standing;     // on foot, standing, not riding, not in a tomb or hidden room (TownieUnseen)
            public bool Plain;        // a human child or older carrying nobody
            public bool SameLot;      // Sim, object and the plan's goal are on one lot (not the world lot)
            public bool LotKind;      // not the active household's lot, not a moving houseboat, not an apartment shell
            public bool LotUnseen;    // the lot is not the camera's and not in view
            public bool GoalNear;     // the plan's goal lies within kGoalNearM of the object
            public bool FarEnough;    // the Sim stands at least kMinMoveM from the goal
            public bool Loop;         // this fix placed the Sim a moment ago
            public bool Memo;         // a spot search next to this object found nothing, or a replan from next to it failed, a moment ago
        }

        public static int Decide(Case k)
        {
            if (!k.Cut || !k.OwnTask || !k.Npc || !k.Object) return kNone;
            if (k.Why != kWhyUnseen || !k.Standing) return kSeen;
            if (!k.Plain) return kGroup;
            if (!k.SameLot || !k.LotKind) return kLot;
            if (!k.LotUnseen) return kSeen;
            if (!k.GoalNear || !k.FarEnough) return kNear;
            if (k.Loop) return kLoop;
            if (k.Memo) return kMemo;
            return kGo;
        }

        public struct SpotCase
        {
            public bool Found;        // EA's placement search gave a spot
            public bool OnLot;        // the spot is on the Sim's lot
            public bool Near;         // within kSpotNearM of the object
            public bool SameRoom;     // the spot's room is the object's room (or both are outside)
            public bool Hidden;       // a tomb room, a hidden room
            public bool Water;        // a pool or below ground outdoors
            public bool SimThere;     // another Sim stands on it
            public bool Private;      // indoors on a lot with a running privacy situation
            public int Reach;         // 1 = the room walk with the Sim's own door rights reaches the spot's room, 0 = no, -1 = unknown
            public bool Unseen;       // the spot is out of view
            public bool StillCase;    // the Sim's case still holds right before the move
        }

        public static int Spot(SpotCase s)
        {
            if (!s.Found) return kSpotNone;
            if (!s.OnLot || !s.Near || !s.SameRoom || s.Hidden || s.Water || s.SimThere) return kSpotBad;
            if (s.Private || s.Reach != 1) return kSpotClosed;
            if (!s.Unseen || !s.StillCase) return kSpotSeen;
            return kSpotOk;
        }

        // Which way the room walk runs. Both rooms outside: no walk (an outdoor gate locked to him closes it, OutdoorGate);
        // the Sim inside: from his room, forward, until the spot's room (or any outside room for an outside spot); the Sim
        // outside: from the spot's room, backward (each portal asked for the step into the room), until an outside room.
        public const int kWalkNone = 0, kWalkFromSim = 1, kWalkFromSpot = 2;

        public static int Walk(bool simOutside, bool spotOutside)
        {
            if (simOutside && spotOutside) return kWalkNone;
            return simOutside ? kWalkFromSpot : kWalkFromSim;
        }

        // the walk's goal test: the spot's room, or any outside room when the spot is outside
        public static bool WalkGoal(int room, int spotRoom, bool roomOutside, bool spotOutside)
        {
            return room == spotRoom || (spotOutside && roomOutside);
        }

        // A Sim placed twice within the window is in a loop the game drives: the next cut is left to the unseen fallback.
        public static bool Recent(bool have, long last, long now, long window)
        {
            return have && now >= last && now - last < window;
        }

        // A replan from the placed spot that does not succeed says the goal cannot be reached from next to the object (IP
        // all-m 1211: seven NPC weddings at one arch whose slots EA itself cannot plan to, 15 of 18 replans failed, each cut
        // again at the unseen cap with the routing lock held ~240 ms). The object is memoised as after an empty spot search;
        // failures in a row count up, a replan that succeeds clears them, and from kFailLong failures in a row the memo
        // holds the long window (a goal that stays blocked across days, as a wedding arch's slots).
        public const int kFailLong = 2, kFailMax = 100;

        public static int Fails(int fails, bool replanOk)
        {
            if (replanOk) return 0;
            return fails < 0 ? 1 : fails >= kFailMax ? kFailMax : fails + 1;
        }

        public static bool MemoLong(int fails)
        {
            return fails >= kFailLong;
        }

        // counters (slot = kSlot + n)
        public const int kSlot = 9640;
        public const int kCCases = 0, kCPlaced = 1, kCReplanOk = 2, kCReplanFail = 3, kCSeen = 4, kCLotOrNear = 5, kCLoop = 6,
            kCNoSpot = 7, kCSpotBad = 8, kCClosed = 9, kCErrors = 10;

        public static int DecideCounter(int d)
        {
            switch (d)
            {
                case kSeen: case kGroup: return kCSeen;
                case kLoop: case kMemo: return kCLoop;
                default: return kCLotOrNear;
            }
        }

        public static int SpotCounter(int s)
        {
            switch (s)
            {
                case kSpotNone: return kCNoSpot;
                case kSpotClosed: return kCClosed;
                case kSpotSeen: return kCSeen;
                default: return kCSpotBad;
            }
        }
    }
}

using System;

namespace Ts3Fixes
{
    // Game-independent rules of LanePlanClip.cs (laneplanclip, docs/704), checked offline by tools/selftest/laneplanclip.
    //
    // A Sim standing still on a door's lane end in an interaction the game's push cannot cancel (player log 2026-12-11: an
    // NPC on the phone, Phone.Call's chat loop waits on WaitForExitReason and never reaches LoopIdle) closes that door to
    // every plan: the native goal step's lane-end cell test reads standing footprints and answers
    // FailedBecauseDestinationPortalLocked (18) with no lock (docs/686 §7a). EA pushes lane holders only from
    // Door.DoAdditionalLaneChecks, after a plan that succeeded, so nothing moves him and every plan through the door fails,
    // the household's orders included. Here: a failed plan that reaches the game's DoRoute with an 18, no lock and no privacy
    // answering, and a Sim on a lane end of a door of the walker's room or the goal's room, is planned again with only those
    // Sims ignored (the cell test skips the route's ignored objects, docs/895 §2a); the walker then walks through them. Walls,
    // other objects, other Sims, locks and privacy still count; the destination is the route's own; the walk may not end on a Sim.
    public static class LanePlanClipCore
    {
        public const int kPortalLocked = 18;     // RoutePlanResultType.FailedBecauseDestinationPortalLocked
        public const int kMaxHolders = 3;        // Sims ignored at most (TendClipCore.kMaxIgnored: the engine's cap)
        public const float kLaneRadius = 0.5f;   // Door.DoAdditionalLaneChecks: a Sim within this of a lane slot holds it
        public const float kRetryMin = 1f;       // after a clip plan that failed, this Sim's next case waits this many sim-min
        public const int kMaxDoors = 32;         // doors read per case (the walker's room and the goal's room first)

        public const int kGo = 0, kNotCase = 1, kLocked = 2, kPrivacy = 3, kExempt = 4, kWould = 5, kCooling = 6, kToHolder = 7;
        public static readonly string[] kNames = { "clip", "not a lane-end case", "a door locked to it (the player's lock or its door rule)",
            "a privacy situation holds for it", "out of scope (household without laneplancliphh, or not a human)", "off: would clip", "a clip plan failed a moment ago",
            "its walk is to a lane holder" };

        // Which room's privacy situations count up front (docs/704 §7). [verified, decompiled] PrivacySituation.OnPortalPathPlan
        // locks only a portal into its owner's room (args.RoomTo), so only the room the walker goes to can hold privacy for
        // it; a bathroom in use elsewhere on the lot is answered by the replan itself (the planner still asks EA's handler at
        // every portal, so a way through it fails again and nothing is walked). goalKnown: the route has a destination with a
        // lot location; goalLot: the lot read is the goal's lot. kAnyRoom = every room (goal unknown: as before, the safe side).
        public const int kAnyRoom = -2, kNoRoom = -1;
        public static int PrivacyRoom(bool goalKnown, bool goalLot, int goalRoom)
        {
            if (!goalKnown || goalRoom < 0) return kAnyRoom;
            return goalLot ? goalRoom : kNoRoom;
        }

        public static bool ReadsPrivacy(int privacyRoom, int room)
        {
            return privacyRoom == kAnyRoom || (privacyRoom >= 0 && privacyRoom == room);
        }

        // A walk to a Sim that is itself a holder (a social's starter routing to a partner waiting in the doorway) would end
        // on that Sim: EndOk refuses it, so no replan is made (docs/704 §7; standwaitlane's "its walk is to a lane holder").
        public static int ToHolder(int step, bool targetIsHolder)
        {
            return step == kGo && targetIsHolder ? kToHolder : step;
        }

        // What a failed plan that reached DoRoute gets.
        //   resultType: the plan's RoutePlanResultType; holders: Sims (not walking, not the walker) on the lane ends found;
        //   doorLock: a door on the way refuses the walker (CommonDoor.IsAllowedThrough, LockedDoorsDuringPlan);
        //   privacy: a privacy situation of the goal's room holds for it (StandWaitLocked's rule, PrivacyRoom); human: a human walker;
        //   player: household, selected or unknown scope; on / hhOn: laneplanclip / laneplancliphh;
        //   sinceFailMin: sim-min since this walker's last clip plan failed (negative = never).
        // The locks are read first: a real lock is never clipped, whatever else holds. hh needs the base switch.
        public static int Decide(int resultType, int holders, bool doorLock, bool privacy, bool human, bool player, bool on, bool hhOn, float sinceFailMin)
        {
            if (resultType != kPortalLocked || holders <= 0) return kNotCase;
            if (doorLock) return kLocked;
            if (privacy) return kPrivacy;
            if (!human || (player && !hhOn)) return kExempt;
            if (!on) return kWould;
            if (sinceFailMin >= 0f && sinceFailMin < kRetryMin) return kCooling;
            return kGo;
        }

        // A Sim near a lane end is ignored by the walker's plan only when it is not the walker and stands (a walking Sim passes:
        // the door's own rule skips routing Sims) and the cap is not reached.
        public static bool Holder(bool self, bool walking, int taken)
        {
            return !self && !walking && taken < kMaxHolders;
        }

        // The plan with the holders ignored is walked only when it succeeded and ends on no Sim and in no crib.
        public static bool EndOk(bool planned, bool endOnSim, bool crib)
        {
            return planned && !endOnSim && !crib;
        }

        // After the walk: arrived; a Sim stands where it ended (a holder that moved onto the end meanwhile): a short step off;
        // the walk was stopped (cancelled, or a replan on the way failed): the game's answer.
        public const int kArrived = 0, kStepOff = 1, kStopped = 2;
        public static int After(bool walked, bool onSim)
        {
            if (!walked) return kStopped;
            return onSim ? kStepOff : kArrived;
        }
    }
}

using System;

namespace Ts3Fixes
{
    // Game-independent rules of StandWaitLane.cs (docs/686 §7c), checked offline by tools/selftest/standwaitlane.
    //
    // A blocked stand-and-wait cycle whose replan failed "destination portal locked" while no lock answered (no door the
    // plan locked, no locked callback answer in this wait) is the native lane-end shape of §7a: a Sim standing on a lane end
    // of the door closes that door to every plan, with or without people. The Sims standing there are then the wait's
    // blockers, which the game's own door asks to step away (Door.DoAdditionalLaneChecks, only when a Sim arrives at a door
    // after a plan that succeeded) and which standwaitfix pushes as it pushes any blocker (StandWaitCore.Decide).
    public static class StandWaitLaneCore
    {
        public const int kTake = 0, kSelf = 1, kWalking = 2, kPlayerOrder = 3, kPrivacy = 4;
        public static readonly string[] kHolderNames = { "taken", "self", "walking", "on a player's order", "in a privacy situation" };

        // True when the cycle is the lane-end shape: a "destination portal locked" replan, no door locked during the plan,
        // no locked callback answer since the wait began, and the nearest portal is a door (the class whose lane rule this is).
        public static bool Applies(bool portalLocked, int lockedDoors, bool answerInWait, bool isDoor)
        {
            return portalLocked && lockedDoors == 0 && !answerInWait && isDoor;
        }

        // Whether a Sim within the door's 0.5 m of a lane end is taken as a blocker.
        //   walking: it routes and is not itself in a blocked wait (it is passing; the door's own rule skips routing Sims);
        //   playerOrder: its running interaction is the player's order (never redirected, not even to step aside);
        //   privacy: it is the Sim of a privacy situation (a bathroom in use is never entered or emptied by this rule).
        public static int Holder(bool self, bool walking, bool playerOrder, bool privacy)
        {
            if (self) return kSelf;
            if (privacy) return kPrivacy;
            if (playerOrder) return kPlayerOrder;
            if (walking) return kWalking;
            return kTake;
        }

        // standwaitlaneclip (docs/686 §7d). The game's push (RoutingComponent.PushSimsStatic, the call standwaitfix makes)
        // drops a Sim in a conversation and a standing Sim whose running interaction does not take a push (all but a few);
        // only an idle or routing Sim steps aside. A holder busy on a lane end (a social, a mirror, a plan that keeps failing)
        // so stays where it is, and the waiter stands the game's whole 20 sim-min. After kClipAfterCycles blocked cycles in a
        // row with a holder named (each cycle pushed it first), the waiter is clipped through the door: portals clip at once.
        public const int kClipAfterCycles = 3;
        public const float kClipReach = 2f;        // the waiter stands at most this far from the door's near lane end (RclNearestPortal's 2 m)
        public const float kClipFree = 0.5f;       // no Sim within this of the spot (standwaitfix's self radius): never end on a Sim

        public const float kClipMinMove = 0.3f;    // a spot this close to where the waiter stands is no clip through anything

        public const int kClipOk = 0, kClipLock = 1, kClipPrivacy = 2, kClipToHolder = 3, kClipFar = 4, kClipSide = 5, kClipNoSpot = 6, kClipNoWay = 7, kClipNudge = 8;
        public static readonly string[] kClipNames = { "clipped", "door locked to it by the player", "privacy situation beyond",
            "its walk is to a lane holder", "too far from the door", "goal not beyond the door", "no free spot beyond",
            "no way on from the spot", "a holder is about to step off (laneidlenudge)" };

        // A spot whose plan failed is not planned from in every cycle to the end of the wait (review r6 F6): after this
        // many failed plans from a spot the clip is over for this wait.
        public const int kClipMaxPlans = 2;
        public static bool PlanLeft(int failedPlans) { return failedPlans < kClipMaxPlans; }

        public static bool ClipDue(int laneRun, bool clipped)
        {
            return !clipped && laneRun >= kClipAfterCycles;
        }

        // Why the waiter may not be clipped through (kClipOk = it may). Order: the player's lock and a privacy situation
        // first (never bypassed, whatever else holds), then a walk to a holder (passing it helps nothing), then the geometry.
        // nearDist: waiter to the near lane end; farToGoal / nearToGoal: each lane end to the goal; spot: a free spot found.
        public static int Clip(bool playerLock, bool privacy, bool toHolder, float nearDist, float farToGoal, float nearToGoal, bool spot)
        {
            if (playerLock) return kClipLock;
            if (privacy) return kClipPrivacy;
            if (toHolder) return kClipToHolder;
            if (nearDist > kClipReach) return kClipFar;
            if (!(farToGoal < nearToGoal)) return kClipSide;
            if (!spot) return kClipNoSpot;
            return kClipOk;
        }

        // standwaitlanesocial (docs/686 §7e). [verified, decompiled SocialInteraction] A plain talk social's starter walks
        // to a ring round its partner limited to the partner's room (SocialRouteA / RouteSimsToSocial: SetValidRooms with
        // the partner's RoomId); the partner stands still in its SocialInteractionB until the starter has routed. The game's
        // only doorway answer is at the partner's setup (SetupTwoPersonSocial: Route.IsOkToIdleAtCurrentLocation ==
        // InDoorWay -> a two-person jig); when the partner stands on a lane end of the door the ring lies behind, the
        // starter's plans fail DestinationPortalLocked (18) until the 20 sim-min timeout, and the push never moves the
        // partner (in an interaction). Passing the door then does bring the starter to its goal: the ring's room is beyond.
        public const int kSocOk = 0, kSocNotStarter = 1, kSocJig = 2, kSocNotPartner = 3, kSocNotBeyond = 4;
        public static readonly string[] kSocNames = { "the partner's room is beyond", "not a plain social's starter", "a jig social",
            "the holder is not its waiting partner", "the partner's room is not beyond the door" };

        // starter: the waiter runs a plain SocialInteractionA; jig: that social has a jig (its slots are no ring in a room);
        // partner: the lane holder is the social's target and runs its SocialInteractionB toward the waiter;
        // partnerRoom / nearRoom / farRoom: the partner's room and the rooms of the lane's two ends (-1 unknown).
        public static int Social(bool starter, bool jig, bool partner, int partnerRoom, int nearRoom, int farRoom)
        {
            if (!starter) return kSocNotStarter;
            if (jig) return kSocJig;
            if (!partner) return kSocNotPartner;
            if (partnerRoom < 0 || partnerRoom != farRoom || farRoom == nearRoom) return kSocNotBeyond;
            return kSocOk;
        }

        // The clip for that case: the walk-to-holder and goal-side answers are replaced by Social's room test; the player's
        // lock, a privacy situation beyond, the 2 m reach (no teleport for a walk) and a free spot still hold, in that order.
        public static int ClipSocial(bool playerLock, bool privacy, float nearDist, bool spot)
        {
            return Clip(playerLock, privacy, false, nearDist, 0f, 1f, spot);
        }

        // A spot is taken only when it lies in the far end's lot and room, no Sim stands within kClipFree of it, no crib is
        // near, it is at least kClipMinMove from the waiter (never a "clip" onto its own place) and the game calls it routable.
        public static bool SpotOk(bool sameRoom, bool simThere, bool crib, float fromStart, bool routable)
        {
            return sameRoom && !simThere && !crib && fromStart >= kClipMinMove && routable;
        }

        // The spots tried beyond the far lane end, in order: on it, then further in, then to either side a little in.
        // (along, side) in metres on the lane's axis (near end -> far end) and its normal.
        static readonly float[] sAlong = { 0f, 0.6f, 0.3f, 0.3f, 1.0f };
        static readonly float[] sSide = { 0f, 0f, 0.6f, -0.6f, 0f };
        public static int SpotCount { get { return sAlong.Length; } }

        // Spot i from the far end (fx, fz) and the unit axis (ax, az); false when the axis is degenerate.
        public static bool Spot(int i, float fx, float fz, float ax, float az, out float x, out float z)
        {
            x = fx; z = fz;
            float len = (float)Math.Sqrt(ax * ax + az * az);
            if (i < 0 || i >= sAlong.Length || len < 0.01f) return false;
            ax /= len; az /= len;
            x = fx + ax * sAlong[i] - az * sSide[i];
            z = fz + az * sAlong[i] + ax * sSide[i];
            return true;
        }
    }
}

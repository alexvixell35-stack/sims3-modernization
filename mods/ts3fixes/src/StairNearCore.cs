namespace Ts3Fixes
{
    // Game-independent rules of StairNear.cs (stairadj, stairobjpass, stairreset and their hh variants; docs/876).
    // Offline selftest: tools/selftest/stairnear.
    public static class StairNearCore
    {
        public const int kNone = 0, kWould = 1, kExempt = 2, kGo = 3;
        public const float kReach = 1.5f;     // a stair lane end this close (flat, metres) to a wanted slot makes a stairadj case
        public const float kRingExtra = 1.0f; // a ring route's goal lies up to about a metre from the object
        public const float kLevelGap = 1.0f;  // a lane end and a slot whose heights differ by this much are on different levels

        // Scope: the plain switch covers Sims the player does not control; the hh switch household and selected Sims and acts
        // only with the plain switch on (the household variants default on, the base switches off). Humans only for
        // stairadj (objects' routing slots); stairobjpass and stairreset cover every species the stairs carry.
        // #955 review: the stairreset watch alarm (a repeating check while the Sim waits on the stairs) is armed only while
        // stairreset itself is on; with it off no alarm exists at all (the hh switch does nothing alone).
        public static bool ArmResetWatch(bool stairresetOn) { return stairresetOn; }

        public static int Decide(bool kind, bool speciesOk, bool player, bool on, bool hhOn)
        {
            if (!kind) return kNone;
            if (!speciesOk) return kExempt;
            if (!on) return kWould;
            if (player) return hhOn ? kGo : kExempt;
            return kGo;
        }

        // A lane end near a wanted slot: flat distance within reach and on the slot's level.
        public static bool EndNear(float flat, float dy, float reach)
        {
            if (dy < 0f) dy = -dy;
            return flat <= reach && dy < kLevelGap;
        }

        // stairadj: a failed plan to an object is retried with the stairs' keep-clear area ignored at the destination when
        // a stair lane end is near, the plan did not already ignore it, the answer was not "destination portal locked"
        // (a lock the player set is never bypassed) and no Sim is the blocker (people move; the game's own wait handles it).
        public static bool AdjCase(bool failed, int endsNear, bool alreadyIgnored, bool portalLocked, bool roomLockedAgainst, bool simBlocker)
        {
            return failed && endsNear > 0 && !alreadyIgnored && !portalLocked && !roomLockedAgainst && !simBlocker;
        }

        // stairobjpass: EA's IsFullyBlocked answered true for straight stairs (objects only: the stairs' lane test never
        // counts Sims). The lane search that follows already takes an obstructed lane as its fallback, so a "pass" answer
        // lets the Sim take EA's fallback lane and walk the stairs (clipping the object at the landing) instead of failing
        // the route at the foot of the stairs after the whole walk there. Hidden stairs (tomb stairs) keep EA's answer.
        public static bool PassCase(bool eaBlocked, bool isStairs, bool hidden, bool simCanUseStairs)
        {
            return eaBlocked && isStairs && !hidden && simCanUseStairs;
        }

        // stairreset (gone): a Sim's stair wait (OnPortalStart's sleep loop) ends with "failed" when its stairs no longer
        // exist or were hidden (the native completion callback finds no stairs object and never wakes the task: EA waits
        // forever, stairwaitend ends NPC waits after 30 sim-minutes and keeps household waits).
        public static bool GoneEnd(bool asleep, bool ownerGone, bool ownerHidden)
        {
            return asleep && (ownerGone || ownerHidden);
        }

        // Ticks (1 sim-minute each) in a row that must see the state before the wait ends: stairs gone = the walk has no
        // object left (the native body went with it), 2; stairs hidden = the object is there and its walk may still finish
        // and call back, 10 (a stair walk takes a few sim-minutes).
        public static int GoneTicks(bool gone) { return gone ? 2 : 10; }

        // stairreset (camera): OnPortalStart turns the camera's "on stairs" mode on for the active Sim and turns it off only
        // on its normal returns; a reset or exception in the walk leaves it on. Turn it off when the walk left by an exception.
        public static bool CameraOff(bool cameraSet, bool returnedNormally)
        {
            return cameraSet && !returnedNormally;
        }
    }
}

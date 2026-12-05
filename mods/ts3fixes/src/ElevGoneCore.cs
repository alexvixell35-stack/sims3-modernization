using System;

namespace Ts3Fixes
{
    // Game-independent rules of ElevGone.cs (docs/996), checked offline by tools/selftest/elevgone.
    //
    // An elevator keeps three kinds of state per Sim: a record in the doors' line, a lane row on the doors, and an entry
    // in the use list of every other floor's car ("car in use"). The game removes them when the Sim's portal action
    // ends or is reset. A Sim that is reset or destroyed while another route action is current keeps them.
    public static class ElevGoneCore
    {
        public const int kKeep = 0, kFree = 1, kWould = 2, kExempt = 3, kPending = 4;
        public const float kConfirmMinutes = 0.5f, kForgetMinutes = 2f;

        // Is this Sim's state at the doors left over? Never the asking Sim's own; an unreadable holder is kept.
        // A live Sim still belongs to the elevator while it is registered in a car of the column, its current route goes
        // through an object of the column, or its interaction is the elevator's own (WooHoo, go to floor).
        public static bool Stale(bool holderKnown, bool holderIsAsker, bool objectValid, bool inCar, bool routeThroughColumn, bool elevatorInteraction)
        {
            if (!holderKnown || holderIsAsker) return false;
            if (!objectValid) return true;
            return !inCar && !routeThroughColumn && !elevatorInteraction;
        }

        // A live Sim's state is freed only when it looked left over on two looks at least kConfirmMinutes apart, with no
        // gap longer than kForgetMinutes between looks (a replan may leave a Sim without a route for a moment).
        // firstSeenMin < 0: not seen before. A destroyed Sim needs no second look.
        public static bool Confirmed(bool objectValid, float firstSeenMin, float lastSeenMin, float nowMin)
        {
            if (!objectValid) return true;
            if (firstSeenMin < 0f || nowMin < lastSeenMin) return false;
            if (nowMin - lastSeenMin > kForgetMinutes) return false;
            return nowMin - firstSeenMin >= kConfirmMinutes;
        }

        // Does a sighting start a new watch (true) or continue the one on record (false)?
        public static bool Restart(float firstSeenMin, float lastSeenMin, float nowMin)
        {
            return firstSeenMin < 0f || nowMin < lastSeenMin || nowMin - lastSeenMin > kForgetMinutes;
        }

        public static int Decide(int confirmed, int pending, bool fixOn, bool inScope)
        {
            if (confirmed <= 0) return pending > 0 ? kPending : kKeep;
            if (!fixOn) return kWould;
            if (!inScope) return kExempt;
            return kFree;
        }

        // elevcancelkeep: the exit reasons the doors' line wait must not swallow. `line` = the reasons the line itself
        // sets for its own answer (object in use, timed out) plus the mid-route push the caller handles before it clears.
        public static int KeepReasons(int reasons, int line)
        {
            return reasons & ~line;
        }

        // Put back only in the tick of the line's answer and only for the same Sim: the game's caller clears the reasons
        // and asks for the lane in the same tick, with no yield between.
        public static bool Restore(bool on, bool inScope, int kept, bool sameSim, long ticksSince)
        {
            return on && inScope && kept != 0 && sameSim && ticksSince == 0;
        }
    }
}

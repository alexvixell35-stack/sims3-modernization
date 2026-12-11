namespace Ts3Fixes
{
    // Rules of the direct in-use fixes (docs/961 §7), no game types, so tools/selftest/inusesweep checks them offline.
    // Answers reuse InUseSweepCore's kKeep / kRelease / kWould / kExempt; scope is HhSharedCore.Scope.
    public static class InUseDirectCore
    {
        // siteatchair: after SitHereForEating.Run ends (normally, by a cancel, an exception or a reset), a chair near the
        // table that still lists the Sim is released when nothing the Sim still does refers to it (not seated in it, no other
        // interaction on it).
        public static int Chair(bool onList, bool busy, int scope) { return Act(onList && !busy, scope); }

        // napseat: after Nap.Run ends, a seat of the seating group that still names the Sim and is not the seat the Sim sits
        // in is cleared.
        public static int Seat(bool namesSim, bool sittingHere, int scope) { return Act(namesSim && !sittingHere, scope); }

        // tileguard: a ReservedTile made by a guarded walk (captured on this script task) that is still alive when the walk
        // ends and that no queued teleport and no interaction field holds is destroyed.
        public static int Tile(bool alive, bool referenced, int scope) { return Act(alive && !referenced, scope); }

        // #918 review: a captured tile is held (not an orphan) when it is the one the guarded interaction keeps, or a queued
        // teleport or any other interaction field of the owner still refers to it.
        public static bool TileHeld(bool isKeep, bool queuedTeleport, bool otherField) { return isKeep || queuedTeleport || otherField; }

        // resetcleanuplog: InteractionQueue.OnReset runs the Cleanup of its transition / running interactions only inside
        // its loop over the queue; with an empty queue they are "stranded" (no Cleanup from OnReset).
        public static bool Stranded(int queueCount, int pending) { return queueCount == 0 && pending > 0; }

        static int Act(bool stale, int scope)
        {
            if (!stale) return InUseSweepCore.kKeep;
            if (scope == HhSharedCore.kGo) return InUseSweepCore.kRelease;
            if (scope == HhSharedCore.kExempt) return InUseSweepCore.kExempt;
            return InUseSweepCore.kWould;
        }
    }
}

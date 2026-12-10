using System;

namespace Ts3Fixes
{
    // Game-independent rules of FireClip.cs (fireclip / firecliphh, docs/629), checked offline by tools/selftest/fireclip.
    //
    // A Sim's put-out (ExtinguishBase.RemoveFire) ends with no tile done when no fire on the lot gave a plan: EA's goals lie
    // 0.5-2.5 m from the tile, in the tile's room, outside every footprint, and in a burning room fire and furniture cover
    // them all (FailedBecauseNoDestinationSpecified). The rules here say when the fix takes over, how long the grace is,
    // in which order the places are tried and where a last-resort snap lands.
    public static class FireClipCore
    {
        public const int kNone = 0, kWould = 1, kExempt = 2, kGo = 3;

        // Scope: fireclip covers Sims the player does not control (the fire department, NPC helpers), firecliphh household
        // and selected Sims. firecliphh is gated by fireclip (the household variant of the base switch); with fireclip off
        // every case counts as "would".
        public static int Decide(bool isCase, bool player, bool on, bool hhOn)
        {
            if (!isCase) return kNone;
            if (!on) return kWould;
            if (player) return hhOn ? kGo : kExempt;
            return kGo;
        }

        // The Sim's exit reason comes only from the fire's own reaction push: FireSource.FireReaction queues a hidden
        // ReactToFire on every Sim in range (EA's FireExit removes it the same way when the Sim leaves the range). When the
        // only exit reason is HigherPriorityNext (no cancel by the player or a script), the put-out was not cancelled for
        // any other reason, and every queued interaction that outranks the put-out is such a ReactToFire for a fire on
        // the put-out's lot, the Sim is already doing what that reaction is for (putting the fire out), so the reaction
        // does not end the put-out leg. Any other outranking interaction (a real order, a burning Sim, death) keeps EA's.
        public static bool FireReactOnly(bool onlyHigherPriorityNext, bool cancelledOtherwise, int outranking, int outrankingFireReact)
        {
            return onlyHigherPriorityNext && !cancelledOtherwise && outranking > 0 && outrankingFireReact == outranking;
        }

        // A RemoveFire that returned false is the fix's case when no plan to any fire succeeded (EA's two plans and
        // reachuse's place for every tile it tried), or when a plan succeeded but the walk stopped short of reach
        // (stalledFar). Never with an exit reason on the Sim (cancelled, pushed, reset: the game's; an exit reason only
        // from the fire's own reaction push is not one, FireReactOnly), never while a Sim
        // on the lot burns with nobody helping (EA's own check moves the Sim or the firefighter to that Sim first).
        public static bool IsCase(bool result, int plansOk, int plansFailed, bool exitReason, bool burningSimWaiting, bool stalledFar)
        {
            if (result || exitReason || burningSimWaiting) return false;
            if (plansOk == 0) return plansFailed > 0;
            return stalledFar;
        }

        // Fallbacks per put-out interaction: each takes at least the grace, so this bounds the time a Sim spends on tiles
        // that keep failing; past it the game's failure stays.
        public const int kMaxPerRun = 20;
        public static bool UnderCap(int used) { return used < kMaxPerRun; }

        // Real milliseconds still to stand after the walk so the grace counts from the failed plan.
        public static int GraceLeftMs(int elapsedMs, int graceMs)
        {
            if (graceMs <= 0 || elapsedMs >= graceMs) return 0;
            return graceMs - Math.Max(0, elapsedMs);
        }

        // The places, in order. Normal walks first; walking through objects only after the grace; the snap last.
        public const int kStepPlace = 0, kStepClipRoom = 1, kStepClipAny = 2, kStepSnap = 3, kStepGiveUp = 4, kStepGone = 5;  // Gone: exit reason, Sim gone, no tile left
        public static int Next(int step) { return step >= kStepSnap ? kStepGiveUp : step + 1; }
        public static bool Clips(int step) { return step == kStepClipRoom || step == kStepClipAny; }

        // The last-resort snap: the point on the line from the Sim toward the tile at `reach` from it, when that is no
        // more than maxMove away; false when the Sim stands farther than reach + maxMove (or already in reach: no snap).
        public static bool SnapPoint(float sx, float sz, float fx, float fz, float reach, float maxMove, out float px, out float pz, out float moved)
        {
            px = sx; pz = sz; moved = 0f;
            float dx = sx - fx, dz = sz - fz;
            float d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d <= reach || d <= 0.0001f) return false;
            moved = d - reach;
            if (moved > maxMove) return false;
            px = fx + dx / d * reach;
            pz = fz + dz / d * reach;
            return true;
        }

        // A place where the Sim may stand to spray: within reach + slack on the flat, on the tile's level, not on a
        // burning tile (a Sim on a tile that spreads catches fire; only career firefighters in uniform are spared), no
        // wall between.
        public static bool PlaceOk(float flat, float dy, float reach, float slack, float maxDy, bool onFireTile, bool wallBetween)
        {
            return flat <= reach + slack && Math.Abs(dy) <= maxDy && !onFireTile && !wallBetween;
        }
    }
}

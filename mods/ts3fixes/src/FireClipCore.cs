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
        // and selected Sims. Each switch stands alone; with both off every case counts as "would".
        public static int Decide(bool isCase, bool player, bool on, bool hhOn)
        {
            if (!isCase) return kNone;
            if (!on && !hhOn) return kWould;
            if (player) return hhOn ? kGo : kExempt;
            return on ? kGo : kWould;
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

        // React repair (FireClip.cs FcrRepair): a Sim who does not put the fire out must not be walked to the ring inside the burning
        // room, where it stands in EA's panic loop; it flees beyond the reaction broadcast radius (which ends ReactToFire for it).
        public const float kFleeMinFloor = 4f, kFleeMinCeil = 16f, kFleeSlack = 0.5f;
        public static float FleeMin(float broadcastRadius) { return Math.Max(kFleeMinFloor, Math.Min(kFleeMinCeil, broadcastRadius + 1f)); }

        // A flee place: at least min (less slack) from the fire, not on a burning tile, and not closer to the fire than the Sim stands.
        public static bool FleeOk(float destFlat, float min, float fromFlat, bool onFireTile)
        {
            return !onFireTile && destFlat + kFleeSlack >= min && destFlat + 0.01f >= fromFlat;
        }

        // Who goes on to act on the fire after the walk instead of panicking (ReactToFire.DoHumanReactions / TryToExtinguishFire, decompiled).
        // Emergency fire: only a selectable active firefighter (it returns TryToExtinguishFire before the walk); everybody else panics.
        // Otherwise: not a repoman / burglar / mummy, then (target is a Fire) the ice-blast test passes (the game's own Test), or brave,
        // active firefighter, protector (SomeoneToWatchOverMe with another Sim on the lot who has PromiseToProtect) or a power (daredevil,
        // immune, oddly powerful, blizzard); (target is a burning Sim, no Fire left) brave / firefighter / protector helps a burning Sim
        // nobody is helping (burningSim).
        public static bool PutsOut(bool emergency, bool activeFf, bool selectable, bool isFire, bool noPutOut, bool brave, bool protector, bool power, bool iceBlast, bool burningSim)
        {
            if (emergency) return activeFf && selectable;
            if (noPutOut) return false;
            if (!isFire) return (brave || activeFf || protector) && burningSim;
            return brave || activeFf || protector || power || iceBlast;
        }

        // After the flee route was planned on EA's route: fled; or it failed, and EA's own plan (ea mode) must be put back, never left failed.
        public const int kReplanKeep = 0, kReplanFled = 1, kReplanRestore = 2;
        public static int ReplanStep(bool ea, bool replanOk) { return replanOk ? kReplanFled : (ea ? kReplanRestore : kReplanKeep); }

        // ea mode: the flee is tried only when EA's own plan leaves the Sim inside the panic radius (its destination closer than min).
        public static bool NeedsFlee(float eaDestFlat, float min) { return eaDestFlat + kFleeSlack < min; }

        // Fire has no footprint (FireSource.OnCreation disables it), so the planner may route over a burning tile. Cheap guard on the
        // straight line from the Sim (a, flat) to the flee place (b): a burning tile within r of the line, and not already within r of
        // the Sim's start, rejects the place. fx/fz hold the flat positions of the live fires.
        public const float kFlamePathR = 1f;
        public static bool PathNearFire(float ax, float az, float bx, float bz, float[] fx, float[] fz, float r)
        {
            float dx = bx - ax, dz = bz - az, len2 = dx * dx + dz * dz;
            for (int i = 0; i < fx.Length; i++)
            {
                float px = fx[i] - ax, pz = fz[i] - az;
                if (px * px + pz * pz < r * r) continue;  // beside the start: the Sim leaves it behind
                float u = len2 > 0.0001f ? (px * dx + pz * dz) / len2 : 0f;
                u = u < 0f ? 0f : (u > 1f ? 1f : u);
                float qx = px - u * dx, qz = pz - u * dz;
                if (qx * qx + qz * qz < r * r) return true;
            }
            return false;
        }
        // mutant: ["flee min ceiling","Math.Min(kFleeMinCeil, broadcastRadius + 1f)","Math.Min(kFleeMinCeil, broadcastRadius)"]
        // mutant: ["flee onto a burning tile","return !onFireTile && destFlat + kFleeSlack >= min","return destFlat + kFleeSlack >= min"]
        // mutant: ["flee place closer than the Sim stands","&& destFlat + 0.01f >= fromFlat;","&& true;"]
        // mutant: ["emergency: any active firefighter","if (emergency) return activeFf && selectable;","if (emergency) return activeFf;"]
        // mutant: ["noPutOut ignored","if (noPutOut) return false;",""]
        // mutant: ["burning Sim helped though nobody needs it","(brave || activeFf || protector) && burningSim;","(brave || activeFf || protector);"]
        // mutant: ["ice blast ignored","|| power || iceBlast;","|| power;"]
        // mutant: ["failed ea replan not restored","(ea ? kReplanRestore : kReplanKeep)","kReplanKeep"]
        // mutant: ["needs-flee slack dropped","eaDestFlat + kFleeSlack < min","eaDestFlat < min"]
        // mutant: ["fire beside the start counts","if (px * px + pz * pz < r * r) continue;",""]
        // mutant: ["path projection not clamped","u = u < 0f ? 0f : (u > 1f ? 1f : u);",""]
    }
}

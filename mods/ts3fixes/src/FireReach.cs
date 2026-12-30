using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // FireReach (docs/629 §3): the reach steps fireclip needs, behind one function (FireReachResolve) with the fire's
    // policy in FireReachPolicy. THIN ADAPTER: the shared mechanism for "a Sim cannot reach its spot" is ReachAssist
    // (reachuse2's branch: goal repair with footprints ignored -> clip walk -> near spot -> short faded snap -> give-up,
    // one grace, shared counters, player-order and lock rules). Until it lands this file holds the minimal steps fireclip
    // was built with; once it lands, FireReachResolve calls ReachAssist with this policy and the steps below go.
    // Fire policy: reach = EA's kMaxExtinguishDistance (2.5 m), clipping into fire and furniture allowed, never onto a
    // burning tile, never through a wall, snap <= 1.5 m allowed (faded when seen; fireclip sets SnapUnseenOnly false, so household too when firecliphh is on, OFF in v0.3.6).
    sealed class FireReachPolicy
    {
        public Lot Lot; public Fire Fire;
        public float Min, Max, NearMax, SnapMaxM, Slack, MaxDy;
        public bool ClipOk, SnapOk, SnapUnseenOnly;
        public bool RoomLocked;                      // the player locked the tile's room against this Sim: only places inside it (no spraying through that door)
        public int FailedAtMs;                       // the grace counts from here (the failed plan)
        public bool Walked, Seen, SnapRefusedSeen;   // answers: a near walk was made; the clip walk / snap could be seen
    }

    public static partial class Fixes
    {
        // A plan to a place in reach of the tile. clip: furniture and fire footprints ignored (walls kept). room: the tile's
        // room only. spots: when the game's own pick fails the fire policy, places around the tile tried one by one. The
        // game's radial plan picks one goal, nearest the tile, and with the tiles around it burning that goal stands on fire
        // (refused here): s2702's firefighter gave up with no clip walk for that reason.
        // hp: the policy's SaveHold number. The plans sleep, so no frame here holds the policy; a record gone = null.
        static Route FrPlan(Sim actor, long hp, Fire[] fires, bool clip, bool room, bool spots)
        {
            Vector3 pos; float min, max; ulong lot; int roomId;
            if (!FrAsk(hp, out pos, out min, out max, out lot, out roomId)) return null;
            Route r = FrRoute(actor, clip);
            RoutePlanResult pr = r.PlanToPointRadialRange(pos, min, max, RouteDistancePreference.PreferNearestToRouteDestination,
                RouteOrientationPreference.TowardsObject, lot, room ? new int[] { roomId } : null);
            if (pr.Succeeded() && FrOk(hp, fires, pr.mDestination)) return r;
            if (!spots) return null;
            List<Vector3> at = FrSpotsHeld(actor, hp, fires, room);
            for (int i = 0; at != null && i < at.Count && i < kFrSpotTries; i++)
            {
                r = FrRoute(actor, clip);
                pr = r.PlanToPoint(at[i]);
                if (pr.Succeeded() && BuFlat(pr.mDestination, at[i]) <= kFrSpotSnapM && FrOk(hp, fires, pr.mDestination)) return r;
            }
            return null;
        }

        static bool FrAsk(long hp, out Vector3 pos, out float min, out float max, out ulong lot, out int roomId)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            pos = default(Vector3); min = max = 0f; lot = 0; roomId = 0;
            if (p == null) return false;
            pos = p.Fire.Position; min = p.Min; max = p.Max; lot = p.Lot.LotId; roomId = p.Fire.RoomId;
            return true;
        }

        static bool FrOk(long hp, Fire[] fires, Vector3 at)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            return p != null && FrPlaceOk(p, fires, at);
        }

        static List<Vector3> FrSpotsHeld(Sim actor, long hp, Fire[] fires, bool room)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            return p == null ? null : FrSpots(actor, p, fires, room);
        }

        const int kFrSpotTries = 8;
        const float kFrSpotSnapM = 0.35f;

        static Route FrRoute(Sim actor, bool clip)
        {
            Route r = actor.CreateRoute();
            r.DoRouteFail = false;
            r.SetOption(Route.RouteOption.UseMostDirectPath, true);
            r.SetOption(Route.RouteOption.CheckForFootprintsNearGoals, !clip);
            if (clip) r.SetOption(Route.RouteOption.PassThroughObjects, true);
            return r;
        }

        // Places in reach of the tile on its level and lot that pass the fire policy (not burning, no wall to the tile),
        // nearest the Sim first.
        static List<Vector3> FrSpots(Sim actor, FireReachPolicy p, Fire[] fires, bool room)
        {
            List<Vector3> at = new List<Vector3>();
            Vector3 g = p.Fire.Position, from = actor.Position;
            for (float rad = Math.Max(p.Min, 0.75f); rad <= p.Max; rad += 0.5f)
                for (int k = 0; k < 12; k++)
                {
                    double ang = k * Math.PI / 6.0;
                    Vector3 v = new Vector3(g.x + rad * (float)Math.Cos(ang), g.y, g.z + rad * (float)Math.Sin(ang));
                    if (LotManager.GetLotAtPoint(v) != p.Lot || (room && World.GetRoomId(v) != p.Fire.RoomId)) continue;
                    if (FrPlaceOk(p, fires, v)) at.Add(v);
                }
            at.Sort(delegate(Vector3 x, Vector3 y) { return BuFlat(x, from).CompareTo(BuFlat(y, from)); });
            return at;
        }

        // A place to spray from under the fire policy: FcpPlaceOk (reach, level, not a burning tile, no wall between; an open
        // or closed door is no wall, so the doorway side of the room counts) and, when the player locked the room, inside it.
        static bool FrPlaceOk(FireReachPolicy p, Fire[] fires, Vector3 at)
        {
            if (!FcpPlaceOk(p.Lot, fires, p.Fire, at, p.Max)) return false;
            return !p.RoomLocked || World.GetRoomId(at) == p.Fire.RoomId;
        }

        // The grace, counted from FailedAtMs: false when the Sim is gone or has an exit reason.
        static bool FrGrace(Sim actor, int t0)
        {
            int grace = HhGraceMs();
            for (int i = 0; i < 2000 && FireClipCore.GraceLeftMs(System.Environment.TickCount - t0, grace) > 0; i++)
            {
                Simulator.Sleep(10);
                if (actor.HasBeenDestroyed || actor.HasExitReason()) return false;
            }
            return !actor.HasBeenDestroyed && !actor.HasExitReason();
        }

        // The steps: a normal walk as close as the game routes, the grace, a normal place in reach, a clip walk (the
        // tile's room, then any room), a short snap. step = the FireClipCore step that gave the plan (kStepGiveUp: none,
        // kStepGone: the Sim or the tiles went). Walks and waits on the Sim's own task.
        // Save stack (docs/handoff/save-stack-g3-1220.md): this frame sleeps (DoRoute, the grace), so it holds the policy's SaveHold number hp, never the
        // policy; FrNear, FrFailedAt and FrSteps look it up. A record gone after a load ends the call with step kStepGone (the game's result stays).
        static Route FireReachResolve(Sim actor, long hp, out int step)
        {
            step = FireClipCore.kStepGone;
            bool walkBlock;
            Route near = FrNear(actor, hp, out walkBlock);
            if (near != null) actor.DoRoute(near);
            if (walkBlock && (actor.HasBeenDestroyed || actor.HasExitReason())) return null;
            if (!FrGrace(actor, FrFailedAt(hp))) return null;
            Vector3 to, fwd;
            bool face, seen;
            Route r = FrSteps(actor, hp, out step, out to, out fwd, out face, out seen);
            if (r != null || step != FireClipCore.kStepSnap) return r;
            // The snap is due and nothing moved yet. It fades when seen (the fade sleeps), so it runs here, in a frame that holds the
            // token and game values only, never in FrSteps / FrSnap with the policy (review 2026-12-20, G3 #1).
            HhSnap(actor, to, fwd, face, seen);
            return FrSnapPlan(actor);
        }

        static int FrFailedAt(long hp) { FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp); return p == null ? System.Environment.TickCount - int.MaxValue / 2 : p.FailedAtMs; }  // gone: no grace left, FrSteps then ends

        // The walk toward the tile: the plan when one is needed and found (Walked set), walkBlock = the game's walk-needed branch was taken.
        static Route FrNear(Sim actor, long hp, out bool walkBlock)
        {
            Vector3 pos; float nearMax; ulong lot;
            walkBlock = FrNearAsk(actor, hp, out pos, out nearMax, out lot);
            if (!walkBlock) return null;
            Route near = actor.CreateRoute();
            near.DoRouteFail = false;
            near.SetOption(Route.RouteOption.UseMostDirectPath, true);
            if (near.PlanToPointRadialRange(pos, 0f, nearMax, RouteDistancePreference.PreferNearestToRouteDestination,
                RouteOrientationPreference.TowardsObject, lot, null).Succeeded() && FrWalked(hp))
                return near;
            return null;
        }

        static bool FrNearAsk(Sim actor, long hp, out Vector3 pos, out float nearMax, out ulong lot)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            pos = default(Vector3); nearMax = 0f; lot = 0;
            if (p == null || (actor.LotCurrent == p.Lot && BuFlat(actor.Position, p.Fire.Position) <= p.Max + p.Slack)) return false;
            pos = p.Fire.Position; nearMax = p.NearMax; lot = p.Lot.LotId;
            return true;
        }

        static bool FrWalked(long hp)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            if (p != null) p.Walked = true;
            return p != null;
        }

        // step = kStepSnap with a null route: the snap to `to` is picked, not made.
        // The plans (FrPlan, FcpPickTile, PlanToPoint) sleep: this frame holds hp only, each use of the policy is its own helper.
        static Route FrSteps(Sim actor, long hp, out int step, out Vector3 to, out Vector3 fwd, out bool face, out bool seen)
        {
            step = FireClipCore.kStepGone;
            to = fwd = default(Vector3); face = seen = false;
            Lot lot; float min, max; bool stale;
            if (!FrLot(hp, out lot, out min, out max, out stale)) return null;
            if (stale) { bool locked; Fire f = FcpPickTile(lot, actor, min, max, out locked); if (!FrSetFire(hp, f, locked)) return null; }
            Fire[] fires = lot.GetObjects<Fire>();
            for (step = FireClipCore.kStepPlace; step != FireClipCore.kStepGiveUp; step = FireClipCore.Next(step))
            {
                Route r = null;
                bool clipOk, snapOk; Vector3 firePos;
                if (!FrState(hp, out clipOk, out snapOk, out firePos)) break;
                if (step == FireClipCore.kStepPlace)
                {
                    if (FrOk(hp, fires, actor.Position))
                    {
                        r = actor.CreateRoute();  // in reach already: a plan to where it stands
                        r.DoRouteFail = false;
                        if (!r.PlanToPoint(actor.Position).Succeeded()) r = null;
                        else RuFace(actor, firePos);
                    }
                    if (r == null) r = FrPlan(actor, hp, fires, false, true, true) ?? FrPlan(actor, hp, fires, false, false, true);
                }
                else if (FireClipCore.Clips(step))
                {
                    if (!clipOk) continue;
                    r = FrPlan(actor, hp, fires, true, step == FireClipCore.kStepClipRoom, true);
                    if (r != null) FrSeen(hp, UcOnScreen(actor));
                }
                else if (snapOk && FrSnapHeld(actor, hp, fires, out to, out fwd, out face, out seen)) return null;
                if (r != null) return r;
            }
            if (SaveHold.Get<FireReachPolicy>(hp) == null) step = FireClipCore.kStepGone;
            return null;
        }

        static bool FrLot(long hp, out Lot lot, out float min, out float max, out bool stale)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            lot = null; min = max = 0f; stale = false;
            if (p == null) return false;
            lot = p.Lot; min = p.Min; max = p.Max; stale = p.Fire.HasBeenDestroyed || !p.Fire.CanExtinguish();
            return true;
        }

        static bool FrSetFire(long hp, Fire f, bool locked)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            if (p == null) return false;
            p.Fire = f;
            if (f == null) return false;
            p.RoomLocked = locked;
            return true;
        }

        static bool FrState(long hp, out bool clipOk, out bool snapOk, out Vector3 firePos)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            clipOk = snapOk = false; firePos = default(Vector3);
            if (p == null) return false;
            clipOk = p.ClipOk; snapOk = p.SnapOk; firePos = p.Fire.Position;
            return true;
        }

        static void FrSeen(long hp, bool seen)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            if (p != null) p.Seen = seen;
        }

        static bool FrSnapHeld(Sim actor, long hp, Fire[] fires, out Vector3 to, out Vector3 fwd, out bool face, out bool seen)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            to = fwd = default(Vector3); face = seen = false;
            return p != null && FrSnapPrep(actor, p, fires, out to, out fwd, out face, out seen);
        }

        // The last-resort snap toward the tile onto a place in reach. Null: no snap.
        static bool FrSnapPrep(Sim actor, FireReachPolicy p, Fire[] fires, out Vector3 to, out Vector3 fwd, out bool face, out bool seen)
        {
            to = fwd = default(Vector3); face = seen = false;
            Vector3 at = actor.Position, g = p.Fire.Position;
            float px, pz, moved;
            if (!FireClipCore.SnapPoint(at.x, at.z, g.x, g.z, p.Max - p.Slack, p.SnapMaxM, out px, out pz, out moved)) return false;
            to = new Vector3(px, at.y, pz);
            if (LotManager.GetLotAtPoint(to) != p.Lot || !FrPlaceOk(p, fires, to) || RuWall(p.Lot.LotId, at, to)) return false;
            if (HhDoorLockedAgainst(actor, p.Lot, World.GetRoomId(to))) return false;
            seen = HhSnapSeen(actor, to);
            if (seen && p.SnapUnseenOnly) { p.SnapRefusedSeen = true; return false; }
            Vector3 dir = new Vector3(g.x - to.x, 0f, g.z - to.z);
            face = dir.x * dir.x + dir.z * dir.z > 0.0001f;
            fwd = face ? dir.Normalize() : actor.ForwardVector;
            p.Seen = seen;
            return true;
        }

        // After the snap: a plan to where it now stands, objects ignored (it may stand in one). Null: none .
        static Route FrSnapPlan(Sim actor)
        {
            Route r = actor.CreateRoute();  // a plan to where it now stands, objects ignored (it may stand in one)
            r.DoRouteFail = false;
            r.SetOption(Route.RouteOption.PassThroughObjects, true);
            return r.PlanToPoint(actor.Position).Succeeded() ? r : null;
        }
    }
}

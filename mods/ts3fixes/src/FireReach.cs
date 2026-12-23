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
        static Route FrPlan(Sim actor, FireReachPolicy p, Fire[] fires, bool clip, bool room, bool spots)
        {
            Route r = FrRoute(actor, clip);
            RoutePlanResult pr = r.PlanToPointRadialRange(p.Fire.Position, p.Min, p.Max, RouteDistancePreference.PreferNearestToRouteDestination,
                RouteOrientationPreference.TowardsObject, p.Lot.LotId, room ? new int[] { p.Fire.RoomId } : null);
            if (pr.Succeeded() && FrPlaceOk(p, fires, pr.mDestination) && !(clip && BuSimAt(pr.mDestination, actor, p.Lot))) return r;
            if (!spots) return null;
            List<Vector3> at = FrSpots(actor, p, fires, room);
            for (int i = 0; i < at.Count && i < kFrSpotTries; i++)
            {
                r = FrRoute(actor, clip);
                pr = r.PlanToPoint(at[i]);
                // a clip plan runs without the game's end test (CheckForFootprintsNearGoals off): no end on a Sim (review 1211 r2-clip #4, sibling)
                if (pr.Succeeded() && BuFlat(pr.mDestination, at[i]) <= kFrSpotSnapM && FrPlaceOk(p, fires, pr.mDestination) && !(clip && BuSimAt(pr.mDestination, actor, p.Lot))) return r;
            }
            return null;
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

        // The grace, counted from FailedAtMs: false when the Sim is gone or has an exit reason (FcpMustStop).
        static bool FrGrace(Sim actor, Lot lot, int t0)
        {
            int grace = HhGraceMs();
            for (int i = 0; i < 2000 && FireClipCore.GraceLeftMs(System.Environment.TickCount - t0, grace) > 0; i++)
            {
                Simulator.Sleep(10);
                if (FcpMustStop(actor, lot)) return false;
            }
            return !FcpMustStop(actor, lot);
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
            Lot lot = FrLot(hp);
            if (walkBlock && FcpMustStop(actor, lot)) return null;
            if (!FrGrace(actor, lot, FrFailedAt(hp))) return null;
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

        static Lot FrLot(long hp) { FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp); return p == null ? null : p.Lot; }  // gone: no lot, any exit reason stops

        // The walk toward the tile: the plan when one is needed and found (Walked set), walkBlock = the game's walk-needed branch was taken.
        static Route FrNear(Sim actor, long hp, out bool walkBlock)
        {
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            walkBlock = false;
            if (p == null) return null;
            if (actor.LotCurrent != p.Lot || BuFlat(actor.Position, p.Fire.Position) > p.Max + p.Slack)
            {
                walkBlock = true;
                Route near = actor.CreateRoute();
                near.DoRouteFail = false;
                near.SetOption(Route.RouteOption.UseMostDirectPath, true);
                if (near.PlanToPointRadialRange(p.Fire.Position, 0f, p.NearMax, RouteDistancePreference.PreferNearestToRouteDestination,
                    RouteOrientationPreference.TowardsObject, p.Lot.LotId, null).Succeeded())
                {
                    p.Walked = true;
                    return near;
                }
            }
            return null;
        }

        // step = kStepSnap with a null route: the snap to `to` is picked, not made.
        static Route FrSteps(Sim actor, long hp, out int step, out Vector3 to, out Vector3 fwd, out bool face, out bool seen)
        {
            step = FireClipCore.kStepGone;
            to = fwd = default(Vector3); face = seen = false;
            FireReachPolicy p = SaveHold.Get<FireReachPolicy>(hp);
            if (p == null) return null;
            if (p.Fire.HasBeenDestroyed || !p.Fire.CanExtinguish()) { bool locked; p.Fire = FcpPickTile(p.Lot, actor, p.Min, p.Max, out locked); if (p.Fire == null) return null; p.RoomLocked = locked; }
            Fire[] fires = p.Lot.GetObjects<Fire>();
            for (step = FireClipCore.kStepPlace; step != FireClipCore.kStepGiveUp; step = FireClipCore.Next(step))
            {
                Route r = null;
                if (step == FireClipCore.kStepPlace)
                {
                    if (FrPlaceOk(p, fires, actor.Position))
                    {
                        r = actor.CreateRoute();  // in reach already: a plan to where it stands
                        r.DoRouteFail = false;
                        if (!r.PlanToPoint(actor.Position).Succeeded()) r = null;
                        else RuFace(actor, p.Fire.Position);
                    }
                    if (r == null) r = FrPlan(actor, p, fires, false, true, true) ?? FrPlan(actor, p, fires, false, false, true);
                }
                else if (FireClipCore.Clips(step))
                {
                    if (!p.ClipOk) continue;
                    r = FrPlan(actor, p, fires, true, step == FireClipCore.kStepClipRoom, true);
                    if (r != null) p.Seen = UcOnScreen(actor);
                }
                else if (p.SnapOk && FrSnapPrep(actor, p, fires, out to, out fwd, out face, out seen)) return null;
                if (r != null) return r;
            }
            return null;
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
            // the end rules of every snap: the Sim's room and level, 2 m, lock, privacy, no Sim, no crib (HhShared.cs; review 1211 r2-clip #2, #3, sibling)
            if (HhSnapEnd(actor, to, p.SnapMaxM) != HhSharedCore.kEndOk) return false;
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

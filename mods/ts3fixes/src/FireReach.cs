using System;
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
    // burning tile, never through a wall, snap <= 1.5 m allowed (household: only unseen at both points).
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
        // A plan to a place in reach of the tile. clip: furniture and fire footprints ignored (walls kept). room: the tile's room only.
        static Route FrPlan(Sim actor, FireReachPolicy p, Fire[] fires, bool clip, bool room)
        {
            Route r = actor.CreateRoute();
            r.DoRouteFail = false;
            r.SetOption(Route.RouteOption.UseMostDirectPath, true);
            r.SetOption(Route.RouteOption.CheckForFootprintsNearGoals, !clip);
            if (clip) r.SetOption(Route.RouteOption.PassThroughObjects, true);
            RoutePlanResult pr = r.PlanToPointRadialRange(p.Fire.Position, p.Min, p.Max, RouteDistancePreference.PreferNearestToRouteDestination,
                RouteOrientationPreference.TowardsObject, p.Lot.LotId, room ? new int[] { p.Fire.RoomId } : null);
            return pr.Succeeded() && FrPlaceOk(p, fires, pr.mDestination) ? r : null;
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
        static Route FireReachResolve(Sim actor, FireReachPolicy p, out int step)
        {
            step = FireClipCore.kStepGone;
            if (actor.LotCurrent != p.Lot || BuFlat(actor.Position, p.Fire.Position) > p.Max + p.Slack)
            {
                Route near = actor.CreateRoute();
                near.DoRouteFail = false;
                near.SetOption(Route.RouteOption.UseMostDirectPath, true);
                if (near.PlanToPointRadialRange(p.Fire.Position, 0f, p.NearMax, RouteDistancePreference.PreferNearestToRouteDestination,
                    RouteOrientationPreference.TowardsObject, p.Lot.LotId, null).Succeeded())
                {
                    p.Walked = true;
                    actor.DoRoute(near);
                }
                if (actor.HasBeenDestroyed || actor.HasExitReason()) return null;
            }
            if (!FrGrace(actor, p.FailedAtMs)) return null;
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
                    if (r == null) r = FrPlan(actor, p, fires, false, true) ?? FrPlan(actor, p, fires, false, false);
                }
                else if (FireClipCore.Clips(step))
                {
                    if (!p.ClipOk) continue;
                    r = FrPlan(actor, p, fires, true, step == FireClipCore.kStepClipRoom);
                    if (r != null) p.Seen = UcOnScreen(actor);
                }
                else if (p.SnapOk) r = FrSnap(actor, p, fires);
                if (r != null) return r;
            }
            return null;
        }

        // The last-resort snap toward the tile onto a place in reach. Null: no snap.
        static Route FrSnap(Sim actor, FireReachPolicy p, Fire[] fires)
        {
            Vector3 at = actor.Position, g = p.Fire.Position;
            float px, pz, moved;
            if (!FireClipCore.SnapPoint(at.x, at.z, g.x, g.z, p.Max - p.Slack, p.SnapMaxM, out px, out pz, out moved)) return null;
            Vector3 to = new Vector3(px, at.y, pz);
            if (LotManager.GetLotAtPoint(to) != p.Lot || !FrPlaceOk(p, fires, to) || RuWall(p.Lot.LotId, at, to)) return null;
            if (HhDoorLockedAgainst(actor, p.Lot, World.GetRoomId(to))) return null;
            bool seen = HhSnapSeen(actor, to);
            if (seen && p.SnapUnseenOnly) { p.SnapRefusedSeen = true; return null; }
            Vector3 dir = new Vector3(g.x - to.x, 0f, g.z - to.z);
            bool face = dir.x * dir.x + dir.z * dir.z > 0.0001f;
            HhSnap(actor, to, face ? dir.Normalize() : actor.ForwardVector, face, seen);
            p.Seen = seen;
            Route r = actor.CreateRoute();  // a plan to where it now stands, objects ignored (it may stand in one)
            r.DoRouteFail = false;
            r.SetOption(Route.RouteOption.PassThroughObjects, true);
            return r.PlanToPoint(actor.Position).Succeeded() ? r : null;
        }
    }
}

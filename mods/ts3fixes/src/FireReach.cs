using System;
using System.Collections.Generic;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // FireReach (docs/629 §3, docs/624 §5): the reach steps fireclip needs, behind one function (FireReachResolve). The
    // shared steps are ReachAssist's (policy kTaskFire): the goal repair, the doorway and ring places of the tile's room
    // (NearFirst: a normal walk to the doorway before any clip walk), the clip walk in the tile's room. Fire's own parts
    // stay here: the first walk up and the grace counted from the failed plan, the place test (reach = EA's
    // kMaxExtinguishDistance 2.5 m, never on a burning tile, never across a wall, a door of the tile's room is an opening,
    // only inside a room the player locked), and the snap toward the tile onto a place in reach (<= 1.5 m; household:
    // only unseen at both points).
    sealed class FireReachPolicy
    {
        public Lot Lot; public Fire Fire;
        public float Min, Max, NearMax, SnapMaxM, Slack, MaxDy;
        public bool ClipOk, SnapOk, SnapUnseenOnly;
        public bool RoomLocked;                      // the player locked the tile's room against this Sim: only places inside it (no spraying through that door)
        public List<RaOpening> Ops;                  // the openings of the tile room's doors (ReachDoor.cs RaOpenings)
        public int FailedAtMs;                       // the grace counts from here (the failed plan)
        public bool Walked, Seen, SnapRefusedSeen;   // answers: a near walk was made; the clip walk / snap could be seen
    }

    public static partial class Fixes
    {
        // FcpPickTile's test: the game's radial plan from any room (its one goal nearest the tile) passes the fire policy.
        static Route FrPlan(Sim actor, FireReachPolicy p, Fire[] fires)
        {
            Route r = actor.CreateRoute();
            r.DoRouteFail = false;
            r.SetOption(Route.RouteOption.UseMostDirectPath, true);
            RoutePlanResult pr = r.PlanToPointRadialRange(p.Fire.Position, p.Min, p.Max, RouteDistancePreference.PreferNearestToRouteDestination,
                RouteOrientationPreference.TowardsObject, p.Lot.LotId, null);
            return pr.Succeeded() && FrPlaceOk(p, fires, pr.mDestination) ? r : null;
        }

        // A place to spray from under the fire policy: FcpPlaceOk (reach, level, not a burning tile, no wall between; the
        // openings of the tile room's doors are no wall, so the doorway side of the room counts) and, when the player
        // locked the room, inside it.
        static bool FrPlaceOk(FireReachPolicy p, Fire[] fires, Vector3 at)
        {
            if (!FcpPlaceOk(p.Lot, fires, p.Fire, at, p.Max, p.Ops)) return false;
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

        // The steps: a normal walk as close as the game routes, the grace, then ReachAssist (kTaskFire) on the game's own
        // plan (the tile's room, footprints checked): the goal repair, the doorway and ring places, the clip walk in the
        // tile's room, each under FrPlaceOk; last a short snap (FrSnap). step = the FireClipCore step that gave the plan
        // (kStepGiveUp: none, kStepGone: the Sim or the tiles went). Walks and waits on the Sim's own task.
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
            if (p.Fire.HasBeenDestroyed || !p.Fire.CanExtinguish())
            {
                bool locked;
                p.Fire = FcpPickTile(p.Lot, actor, p.Min, p.Max, out locked);
                if (p.Fire == null) return null;
                p.RoomLocked = locked;
                p.Ops = RaOpenings(actor, p.Lot, p.Fire.Position, p.Fire.RoomId);
            }
            Fire[] fires = p.Lot.GetObjects<Fire>();
            step = FireClipCore.kStepPlace;
            if (FrPlaceOk(p, fires, actor.Position))
            {
                Route here = actor.CreateRoute();  // in reach already: a plan to where it stands
                here.DoRouteFail = false;
                if (here.PlanToPoint(actor.Position).Succeeded()) { RuFace(actor, p.Fire.Position); return here; }
            }
            Route r = FrAssist(actor, p, fires, out step);
            if (r != null) return r;
            step = FireClipCore.kStepSnap;
            r = p.SnapOk ? FrSnap(actor, p, fires) : null;
            if (r == null) step = FireClipCore.kStepGiveUp;
            return r;
        }

        // ReachAssist on the game's own plan (Fire.PlanRouteToExtinguish's first try: EA's reach, the tile's room,
        // footprints near the goal checked). Its answer: kRepair / kNear = a normal place (kStepPlace), kClip = a clip walk
        // in the tile's room; else null.
        static Route FrAssist(Sim actor, FireReachPolicy p, Fire[] fires, out int step)
        {
            step = FireClipCore.kStepPlace;
            Route failed = actor.CreateRoute();
            failed.DoRouteFail = false;
            failed.SetOption(Route.RouteOption.UseMostDirectPath, true);
            RoutePlanResult pr = failed.PlanToPointRadialRange(p.Fire.Position, p.Min, p.Max, RouteDistancePreference.PreferNearestToRouteDestination,
                RouteOrientationPreference.TowardsObject, p.Lot.LotId, new int[] { p.Fire.RoomId });
            if (pr.Succeeded())
            {
                if (FrPlaceOk(p, fires, pr.mDestination)) return failed;
                // the game's one goal fails the fire policy (on a burning tile, s2702): no goal under it
                pr.mType = RoutePlanResultType.FailedBecauseNoDestinationSpecified;
                failed.PlanResult = pr;
            }
            ReachPolicy pol = ReachAssistCore.Policy(ReachAssistCore.kTaskFire);
            // fireclip decided the scope already (FcpFallback: fireclip for NPCs, firecliphh for household Sims, each alone)
            pol.Switch = pol.HhSwitch = IsPlayerSim(actor) ? "firecliphh" : "fireclip";
            pol.Reach = p.Max + p.Slack; pol.MinDist = p.Min;
            pol.Grace = false;      // FrGrace waited, counted from the failed plan
            pol.SnapMax = 0f;       // FrSnap: toward the tile onto a place in reach, not onto the tile
            pol.NearFirst = true;   // the doorway before a walk through the burning room's furniture
            pol.ClipWalk = p.ClipOk;
            pol.PlaceOk = delegate(float x, float y, float z) { return FrPlaceOk(p, fires, new Vector3(x, y, z)); };
            ReachResult res = ReachAssist.TryResolve(actor, failed, actor.CurrentInteraction, p.Fire, p.Fire.Position, pol);
            int[] c = PatchCounters();
            c[kRdFireAssist]++;
            if (res.Step == ReachAssistCore.kKeep || res.Walk == null) return null;
            Vector3 end = res.Walk.PlanResult.mDestination;
            if (res.Step == ReachAssistCore.kClip) { step = FireClipCore.kStepClipRoom; p.Seen = UcOnScreen(actor); }
            if (BuValid(end) && World.GetRoomId(end) != p.Fire.RoomId) c[kRdFireDoor]++;
            return res.Walk;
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

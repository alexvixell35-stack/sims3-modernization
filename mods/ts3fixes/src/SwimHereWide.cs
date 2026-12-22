using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // swimherewide (tuning kSwimHereWide, ON by default; docs/2692). Swim Here into a pool fails at once when the clicked
    // spot is taken.
    //
    // [verified, decompiled SwimHere.RouteActorToDestination] The pool branch plans one radial goal around the clicked
    // point, radius 1 m (spacing 0.15, nearest first). When that plan fails the Sim walks to an outside slot of the pool
    // and always plays the route failure; the interaction ends. The ocean branch of the same method already retries
    // wider (first min(distance - 1, 10) m, then 20 m). A swimmer, a lounging Sim or the pool's own ladder / board within
    // 1 m of the click is enough for the pool branch to give up although the rest of the pool is free.
    // Fix: when EA's pool plan fails on the goal side (all goal points obstructed, blocked by a Sim, or no goal generated:
    // RoutePlanResultType 15 / 17 / 10), plan once more with the same route options (SwimHere's own SetSpecialRouteOptions)
    // and a wider ring, 1 to kSwhRadius m around the same point, nearest first, and take it only when its goal lies in the
    // SAME pool (Pool.GetPoolNearestPoint of the plan's end = the clicked pool). Otherwise, and for no-path and other
    // failures, EA's own failure path runs unchanged. The player's order is kept: the Sim swims in the pool that was
    // clicked, to the nearest free spot of it; never another pool, never a teleport. EA-plausible for household Sims too
    // (the ocean branch of the same method does the same), so it applies to every Sim.
    // The hook copies EA's pool branch (hydrophobic balloon, Daredevil diving-board choice, ghost drop-in, on-fire exit)
    // and hands the ocean branch to EA's own body. It goes in only when the switch is on at load; flipped off later the
    // copy runs EA's path and counts "would".
    // Counters: [29170] wider plan taken (fixed), [29171] would (switch off, goal-side failure seen), [29172] wider plan
    // found no spot in the clicked pool (EA's failure kept), [29173] errors. Check: SwimHereWideChecks.cs.
    public static partial class Fixes
    {
        const int kSwhFixed = 29170, kSwhWould = 29171, kSwhNone = 29172, kSwhErrors = 29173;
        internal const float kSwhRadius = 4f, kSwhMinRadius = 1f, kSwhSpacing = 0.5f;
        static Type sSwhType;
        static PropertyInfo sSwhDelta;
        static int sSwhMinute = -1, sSwhLogged;

        static void ApplySwimHereWide()
        {
            if (!ShortcutOn("swimherewide")) return;
            sSwhType = typeof(Pool).Assembly.GetType("Sims3.Gameplay.Pools.SwimHere");
            sSwhDelta = sSwhType == null ? null : sSwhType.GetProperty("DareDevilDivingBoardDelta", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (sSwhType == null || sSwhDelta == null) { AppliedLog().Add("swimherewide: SwimHere or DareDevilDivingBoardDelta not found, not patched"); return; }
            Patch(sSwhType, "RouteActorToDestination", Type.EmptyTypes, typeof(SwhHook), "RouteHook", "RouteOrig");
        }

        static void SwhLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sSwhMinute) { sSwhMinute = minute; sSwhLogged = 0; }
            if (sSwhLogged++ < 10) DiagLine("swimherewide: " + s);
        }

        // Pure (also used by the check): is EA's failed pool plan one the wider ring can help? Goal-side failures only.
        internal static bool SwhGoalSide(RoutePlanResultType t)
        {
            return t == RoutePlanResultType.FailedBecauseDestinationPointsAreAllObstructed || t == RoutePlanResultType.FailedDestinationBlockedBySim
                || t == RoutePlanResultType.FailedBecauseNoDestinationSpecified;
        }

        // Pure: is the wider plan's goal acceptable? Only in the clicked pool.
        internal static bool SwhSamePool(ulong clickedPool, ulong goalPool)
        {
            return clickedPool != 0 && clickedPool == goalPool;
        }

        public abstract class SwhHook : Terrain.GoHere
        {
            public bool RouteHook()
            {
                if (mDestinationType == DestinationType.OnSeaWater) return RouteOrig();  // ocean: EA's body (it already retries wider)
                // EA's pool branch from here (copy); changed: the wider retry in the failure branch
                bool onFire = FirefighterSituation.IsSimOnFire(Actor);
                if (Actor.HasTrait(TraitNames.Hydrophobic))
                {
                    ThoughtBalloonManager.BalloonData b = new ThoughtBalloonManager.BalloonData("balloon_swimmingpool");
                    b.LowAxis = ThoughtBalloonAxis.kDislike;
                    Actor.ThoughtBalloonManager.ShowBalloon(b);
                }
                bool ok = false;
                Route route = Actor.CreateRoute();
                SetSpecialRouteOptions(route);
                RadialRangeDestination rd = new RadialRangeDestination();
                rd.mCenterPoint = Destination;
                rd.mfMinRadius = 0f;
                rd.mfMaxRadius = 1f;
                rd.mfPreferredSpacing = 0.15f;
                rd.ScoreFunctionWeights[2] = 1f;
                route.AddDestination(rd);
                RoutePlanResult res = route.Plan();
                if (Actor.TraitManager.HasElement(TraitNames.Daredevil))
                {
                    Pool p = Pool.GetPoolNearestPoint(Destination);
                    if (p != null)
                    {
                        Route best = null;
                        RoutePlanResult bestRes = res;
                        float bestDist = res.mDistanceTotal;
                        float delta = (float)sSwhDelta.GetValue(null, null);
                        List<DivingBoard> boards = new List<DivingBoard>();
                        foreach (DivingBoard d in p.LotCurrent.GetObjects<DivingBoard>())
                            if (!d.InUse && d.GetSwimmingPool() == p) boards.Add(d);
                        foreach (DivingBoard d in boards)
                        {
                            Route r2 = Actor.CreateRoute();
                            SetSpecialRouteOptions(r2);
                            // EA reuses rd here (its new RadialRangeDestination is discarded); kept as EA has it
                            rd.mCenterPoint = Destination;
                            rd.mfMinRadius = 0f;
                            rd.mfMaxRadius = 1f;
                            rd.mfPreferredSpacing = 0.15f;
                            rd.ScoreFunctionWeights[2] = 1f;
                            r2.SetPreferredPortal(d.ObjectId);
                            r2.AddDestination(rd);
                            RoutePlanResult res2 = r2.Plan();
                            float dist = res2.mDistanceTotal - delta;
                            if (dist < bestDist && res2.Succeeded()) { bestDist = dist; best = r2; bestRes = res2; }
                        }
                        if (best != null) { route = best; res = bestRes; }
                    }
                }
                Route wide = null;
                Pool pool = null;
                if (!res.Succeeded())
                {
                    pool = Pool.GetPoolNearestPoint(Destination);
                    if (pool != null && SwhGoalSide(res.mType)) wide = SwhWide(pool, res.mType);
                }
                if (res.Succeeded() || wide != null)
                {
                    Actor.Inventory.TurnOfMP3();
                    ok = Actor.DoRoute(wide ?? route);
                    if (ok && Actor.SimDescription.IsGhost && !(Actor.Posture is SwimmingInPool))
                    {
                        Pool gp = Pool.GetPoolNearestPoint(Destination);
                        if (gp != null) gp.DropIn(Actor);
                    }
                }
                else if (pool != null)
                {
                    if (!(Actor.Posture is SwimmingInPool))
                    {
                        List<Slot> free = new List<Slot>();
                        foreach (Slot s in pool.PoolPortalComponent.GetRoutingSlotsForGroup(PoolPortalComponent.RoutingSlotGroup.Outside))
                            if (Route.IsSlotUnobstructed(Actor.ObjectId, pool.ObjectId, s, false, Route.RouteOption.None, ObjectGuid.InvalidObjectGuid, Actor.SimDescription.AgeGenderSpecies, false) == BlockedStatus.Unobstructed)
                                free.Add(s);
                        Route r3 = Actor.CreateRoute();
                        if (r3.PlanToSlot(pool, free.ToArray(), null, true).Succeeded())
                            Actor.RouteToPoint(pool.GetPositionOfSlot((Slot)r3.PlanResult.mDestSlotNameHash, Actor.SimDescription.AgeGenderSpecies, false));
                    }
                    Actor.PlayRouteFailure(pool.GetThoughtBalloonThumbnailKey());
                }
                if (ok && onFire)
                {
                    ok = false;
                    Pool fp = Pool.GetPoolNearestPoint(Destination);
                    if (fp != null)
                    {
                        Slot[] outside = fp.PoolPortalComponent.GetRoutingSlotsForGroup(PoolPortalComponent.RoutingSlotGroup.Outside);
                        Route r4 = Actor.CreateRoute();
                        if (r4.PlanToSlot(fp, outside, null, true).Succeeded())
                            ok = Actor.RouteToPoint(fp.GetPositionOfSlot((Slot)r4.PlanResult.mDestSlotNameHash, Actor.SimDescription.AgeGenderSpecies, true));
                    }
                }
                return ok;
            }

            // The wider retry: same options, ring kSwhMinRadius..kSwhRadius around the click, nearest first; its goal must lie
            // in the clicked pool. null = EA's failure path.
            Route SwhWide(Pool pool, RoutePlanResultType eaResult)
            {
                int[] c = PatchCounters();
                try
                {
                    if (!ShortcutOn("swimherewide")) { c[kSwhWould]++; return null; }
                    Route r = Actor.CreateRoute();
                    SetSpecialRouteOptions(r);
                    RadialRangeDestination d = new RadialRangeDestination();
                    d.mCenterPoint = Destination;
                    d.mfMinRadius = kSwhMinRadius;
                    d.mfMaxRadius = kSwhRadius;
                    d.mfPreferredSpacing = kSwhSpacing;
                    d.ScoreFunctionWeights[2] = 1f;
                    r.AddDestination(d);
                    RoutePlanResult wr = r.Plan();
                    Vector3 end;
                    Pool goalPool = null;
                    if (wr.Succeeded() && r.GetDestPoint(out end)) goalPool = Pool.GetPoolNearestPoint(end);
                    if (!wr.Succeeded() || goalPool == null || !SwhSamePool(pool.ObjectId.Value, goalPool.ObjectId.Value))
                    {
                        c[kSwhNone]++;
                        SwhLog("no spot " + Actor.FullName + ", pool 0x" + pool.ObjectId.Value.ToString("X") + ", EA " + eaResult + ", wide " + wr.mType
                            + (goalPool == null ? "" : ", goal pool 0x" + goalPool.ObjectId.Value.ToString("X")));
                        return null;
                    }
                    c[kSwhFixed]++;
                    SwhLog("wider spot " + Actor.FullName + ", pool 0x" + pool.ObjectId.Value.ToString("X") + ", EA " + eaResult + ", "
                        + ((r.GetDestPoint() - Destination).Length()).ToString("0.0") + " m from the click");
                    return r;
                }
                catch (ResetException) { throw; }
                catch (Exception ex) { c[kSwhErrors]++; SwhLog("error " + ex.GetType().Name); return null; }
            }

            public bool RouteOrig() { return false; } // SwimHere.RouteActorToDestination
        }
    }
}

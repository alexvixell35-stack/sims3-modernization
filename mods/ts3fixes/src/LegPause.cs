using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // legpause (docs/12766), ON by default (EA bug). No tuning change, nothing new in a save. [verified, decompiled; simler90's core has the same bodies]
    //
    // GameObject.CreateRoamingPathInternal (gallop, running dog or cat, wandering animal, boat, shark, water skier, bird) and GameObject.CreateGoForARidePath plan all
    // legs of a way in one tick, a ride up to ten road places for one leg as well. The sibling CreateCircularPath lets a tick pass after every leg.
    //
    // Fix: after any leg or road place one tick passes when more than 10 ms went by since the last pause and the caller may wait. Start, direction, length and number of
    // the legs stay EA's. A gallop on land with gallopturn on has the same pause in GtnPath (GallopTurn.cs).
    //
    // Counters: 125320 ways planned for more than 10 ms in one go (off) / 125321 ways with a pause (on) / 125322 errors / 125323 pauses (on) /
    // 125324 longest stretch without a pause of our own, microseconds (both; a plan that waits by itself is measured with its wait).
    public static partial class Fixes
    {
        const int kLpz = 125320, kLpzRideGoals = 20;
        const uint kLpzLong = 10000u;        // microseconds
        const ulong kLpzShark = 0x20uL;      // EA's mark for a shark: its first leg has a narrow cone

        static void ApplyLegPause()
        {
            Patch(typeof(GameObject), "CreateGoForARidePath", new Type[] { typeof(Sim), typeof(GameObject.RunAroundPathLengthTuning), typeof(ulong), typeof(Vector3), typeof(Vector3), typeof(Vector3) },
                typeof(LpzRideHook), "RideHook", "RideOrig");
        }

        // True = this stretch is a long one.
        static bool LpzStretch(uint since)
        {
            int us = unchecked((int)(SrcNowUs() - since));
            int[] c = PatchCounters();
            if (us > c[kLpz + 4]) c[kLpz + 4] = us;
            return us >= kLpzLong;
        }

        // True = a tick passed: the caller looks whether its object still exists and begins a new stretch.
        static bool LpzWait(GameObject o, uint since)
        {
            if (unchecked(SrcNowUs() - since) < kLpzLong || !MayYield()) return false;
            LpzStretch(since);
            PatchCounters()[kLpz + 3]++;
            if (sGtnWatch != null && (object)o == (object)sGtnWatch) sLpzWaits++;  // the check only
            Simulator.Sleep(0u);
            return true;
        }

        static void LpzEnd(uint since, int waits, bool rest, bool dragged)
        {
            if (LpzStretch(since)) dragged = true;
            if (waits > 0) PatchCounters()[kLpz + 1]++;
            else if (!rest && dragged) PatchCounters()[kLpz]++;
        }

        static Route LpzJoin(Route r, Route leg)
        {
            if (r == null) return leg;
            r.InsertRouteSubPathsAtIndex(r.GetNumPaths(), leg);
            leg.ClearPaths();
            return r;
        }

        // Where the next leg begins, and in which direction.
        static void LpzFrom(Route r, ref Vector3 at, ref Vector3 way)
        {
            if (r != null)
            {
                uint last = r.GetNumPaths() - 1;
                r.GetPathEndPoint(last, ref at);
                r.GetPathEndDirection(last, ref way);
            }
            way.Normalize();
        }

        // EA's legs for everything that roams, with pauses.
        static Route LpzPath(GameObject o, GameObject.RunAroundPathLengthTuning tuning, int[] rooms, ulong option, ulong option2, Vector3 start, Vector3 end, Vector3 startDir, Vector3 endDir)
        {
            bool boat = (option2 & kGtnBoat) != 0, shark = (option2 & kLpzShark) != 0;
            float min, max;
            tuning.GetValidatedSubPathLengths(out min, out max);
            Route r = null;
            int plans = 0, shut = 0, waits = 0, most = boat ? 2 * kGtnPlans : kGtnPlans;
            uint since = SrcNowUs();
            while ((r == null || r.GetDistanceRemaining() < tuning.fTotalLengthTarget) && plans < most && shut < kGtnShut)
            {
                Vector3 at = start, way = startDir;
                LpzFrom(r, ref at, ref way);
                if ((!boat || max <= 50f) && !GtnGround(o, at, max, ref way, boat))
                {
                    if (r != null) r.ClearPaths();
                    r = null;
                    break;
                }
                bool narrow = shark && r == null;
                float cone = tuning.fSubPathDirectionChangeConeAngleDegrees;
                Route leg = GtnLeg(o, rooms, option, option2, at, narrow ? startDir : way, min, max, MathUtils.Degree2Radian(narrow ? cone / 3f : cone));
                plans++;
                if (!leg.PlanResult.Succeeded()) shut++;
                else
                {
                    if (boat) shut = 0;
                    r = LpzJoin(r, leg);
                }
                if (!LpzWait(o, since)) continue;
                waits++;
                if (o.HasBeenDestroyed) return r ?? leg;
                since = SrcNowUs();
            }
            GtnFinish(o, ref r, true, rooms, end, endDir, option, option2);
            LpzEnd(since, waits, true, false);
            return r;
        }

        // null = our own way did not work, EA's goes on
        static Route LpzTry(GameObject o, GameObject.RunAroundPathLengthTuning tuning, int[] rooms, ulong option, ulong option2, Vector3 start, Vector3 end, Vector3 startDir, Vector3 endDir)
        {
            try { return LpzPath(o, tuning, rooms, option, option2, start, end, startDir, endDir); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLpz + 2]++; return null; }
        }

        static Route LpzRideLeg(GameObject o, ulong option, Vector3 at, Vector3 way, float min, float max, float cone)
        {
            RadialRangeDestination d = new RadialRangeDestination();
            d.ScoreFunctionWeights[6] = 1f;
            d.mCenterPoint = at;
            d.mfMinRadius = min;
            d.mfMaxRadius = max;
            d.mConeVector = way;
            d.mfConeAngle = cone;
            Route leg = o.CreateSubPath(option, 0uL);
            leg.AddDestination(d);
            leg.PlanFromPoint(at);
            return leg;
        }

        // A leg that ends on somebody's home lot is taken to the road instead: EA's places there, in EA's random order. null = the leg is fine as it is.
        static Vector3[] LpzRoad(Sim actor, Route leg, Vector3 at)
        {
            Vector3 to = leg.GetDestPoint();
            Lot lot = LotManager.GetLotAtPoint(to);
            if (lot == null || !lot.IsResidentialLot || lot == LotManager.GetLotAtPoint(at)) return null;
            Vector3[] places;
            Quaternion[] turns;
            if (!World.FindPlacesOnRoad(actor.Proxy, new ObjectGuid[0], to, FindPlaceOnRoadOption.HorseLane, 10u, 3f, out places, out turns)) return new Vector3[0];
            List<Vector3> list = new List<Vector3>(places);
            RandomUtil.RandomizeListOfObjects(list);
            return list.ToArray();
        }

        static Route LpzRide(GameObject o, Sim actor, GameObject.RunAroundPathLengthTuning tuning, ulong option, Vector3 start, Vector3 end, Vector3 endDir)
        {
            float min, max, cone = MathUtils.Degree2Radian(tuning.fSubPathDirectionChangeConeAngleDegrees);
            tuning.GetValidatedSubPathLengths(out min, out max);
            Route r = null;
            int plans = 0, shut = 0, waits = 0;
            uint since = SrcNowUs();
            while ((r == null || r.GetDistanceRemaining() < tuning.fTotalLengthTarget) && plans < kLpzRideGoals && shut < kGtnShut)
            {
                plans++;
                Vector3 at = start, way = o.ForwardVector;
                LpzFrom(r, ref at, ref way);
                Route leg = LpzRideLeg(o, option, at, way, min, max, cone);
                bool ok = leg.PlanResult.Succeeded();
                Vector3[] road = ok ? LpzRoad(actor, leg, at) : null;
                if (road != null)
                {
                    ok = false;
                    leg = o.CreateSubPath(option, 0uL);
                    for (int i = 0; i < road.Length && !ok; i++)
                    {
                        if (LpzWait(o, since))
                        {
                            waits++;
                            if (o.HasBeenDestroyed) return r ?? leg;
                            since = SrcNowUs();
                        }
                        ok = leg.PlanToPointFromPoint(at, road[i]).Succeeded();
                    }
                }
                if (ok) r = LpzJoin(r, leg);
                else shut++;
                if (!LpzWait(o, since)) continue;
                waits++;
                if (o.HasBeenDestroyed) return r ?? leg;
                since = SrcNowUs();
            }
            GtnFinish(o, ref r, false, null, end, endDir, option, 0uL);
            LpzEnd(since, waits, true, false);
            return r;
        }

        static Route LpzRideTry(GameObject o, Sim actor, GameObject.RunAroundPathLengthTuning tuning, ulong option, Vector3 start, Vector3 end, Vector3 endDir)
        {
            try { return LpzRide(o, actor, tuning, option, start, end, endDir); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLpz + 2]++; return null; }
        }

        public class LpzRideHook
        {
            public Route RideHook(Sim actor, GameObject.RunAroundPathLengthTuning tuning, ulong routeOptionAddFlags, Vector3 startPosition, Vector3 endPosition, Vector3 endDir)
            {
                Route r;
                if (ShortcutOn("legpause"))
                {
                    r = LpzRideTry((GameObject)(object)this, actor, tuning, routeOptionAddFlags, startPosition, endPosition, endDir);
                    return r != null ? r : RideOrig(actor, tuning, routeOptionAddFlags, startPosition, endPosition, endDir);
                }
                uint since = SrcNowUs();
                r = RideOrig(actor, tuning, routeOptionAddFlags, startPosition, endPosition, endDir);
                if (LpzStretch(since)) PatchCounters()[kLpz]++;
                return r;
            }
            public Route RideOrig(Sim actor, GameObject.RunAroundPathLengthTuning tuning, ulong routeOptionAddFlags, Vector3 startPosition, Vector3 endPosition, Vector3 endDir) { return null; }  // receives GameObject.CreateGoForARidePath's original body
        }
    }
}

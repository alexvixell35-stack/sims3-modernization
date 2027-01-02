using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // gallopturn (docs/12766), ON by default (EA bug). No tuning change, nothing new in a save. [verified, decompiled; simler90's core has the same body]
    //
    // GameObject.CreateRoamingPathInternal puts a gallop together from legs, each planned into a cone ahead. When a leg fails, nothing changes but two counters: the
    // same leg is planned again from the same place in the same direction, ten times in one go. 10 plans of 9-17 ms were one pause of about 0.17 s, and the horse gave
    // up although other directions were free [logged, 2027-01-02]. EA's version for boats (CreateRoamingBoatPath) turns by 90 degrees after a failure.
    //
    // Fix, for Sims and animals on land: after a shut leg the cone is turned by 90 degrees, at most four tries in one gallop, one per tick where the caller may wait.
    // Legs already found are kept. Near the edge of a lot EA mirrors a direction, so two turns can mean the same one: it is planned once only. With a first failure after k legs EA makes up to k + 10 plans; this never makes more. Until the first shut leg every step is EA's.
    // Left alone: boats (they turn already), sharks and birds (not Sims).
    //
    // Counters: 125300 calls that came back without a way or with a short one (off) / 125301 gallops with a shut leg that found another way (on) / 125302 errors /
    // 125303 gallops where no further leg was found after a shut one; legs found before are kept (on) / 125304 longest stretch without a pause in such a call, microseconds (both).
    public static partial class Fixes
    {
        const int kGtn = 125300;
        const int kGtnPlans = 20, kGtnShut = 10, kGtnTries = 4;  // EA's two limits on land, and its number of directions for boats
        const ulong kGtnBoat = 2uL;                              // EA's mark for a way on water

        delegate bool GtnPointFn(Vector3 pt, out ulong lot, bool boat);
        delegate bool GtnTurnFn(Vector3 from, float length, ref Vector3 way);
        delegate void GtnEndFn(ref Route r, bool rooms, int[] validRooms, Vector3 end, Vector3 endDir, bool smooth, ObjectGuid ignore, ulong option, ulong option2);

        static readonly MethodInfo sGtnPoint = typeof(GameObject).GetMethod("ValidRoamingPathPoint", kInstAll, null, new Type[] { typeof(Vector3), typeof(ulong).MakeByRefType(), typeof(bool) }, null),
            sGtnSame = typeof(GameObject).GetMethod("SameLotOrWorldLotForwardVectorAdjustment", kInstAll), sGtnOff = typeof(GameObject).GetMethod("OnLotToOffLotForwardVectorAdjustment", kInstAll),
            sGtnEnd = typeof(GameObject).GetMethod("RunAroundPathPostProcessing", kInstAll);

        static Sim sGtnWatch;           // the check only: count this Sim's plans
        static int sGtnWatched;
        static bool sGtnFirstOk;

        static void ApplyGallopTurn()
        {
            if (sGtnPoint == null || sGtnSame == null || sGtnOff == null || sGtnEnd == null) { AppliedLog().Add("gallopturn: not found: a helper of GameObject.CreateRoamingPathInternal"); return; }
            Patch(typeof(GameObject), "CreateRoamingPathInternal", new Type[] { typeof(GameObject.RunAroundPathLengthTuning), typeof(int[]), typeof(ulong), typeof(ulong), typeof(Vector3), typeof(Vector3),
                typeof(Vector3), typeof(Vector3) }, typeof(GtnHook), "TurnHook", "TurnOrig");
        }

        // RouteFailLog.RflPlan: after every plan of a Sim
        static void GtnPlan(Sim s, bool ok)
        {
            if (s != sGtnWatch) return;
            if (sGtnWatched++ == 0) sGtnFirstOk = ok;
            LpzSeen(ok);  // LegPauseChecks.cs
        }

        static int GtnUs(uint since) { return unchecked((int)(SrcNowUs() - since)); }

        static void GtnStop(uint since) { GtnStop(GtnUs(since)); }

        static void GtnStop(int us)
        {
            int[] c = PatchCounters();
            if (us > c[kGtn + 4]) c[kGtn + 4] = us;
        }

        // off: EA's answer is only looked at
        static void GtnSeen(Route r, GameObject.RunAroundPathLengthTuning tuning, uint since, bool oneGo)
        {
            try
            {
                if (r != null && r.PlanResult.Succeeded() && r.GetDistanceRemaining() >= tuning.fTotalLengthTarget) return;
                PatchCounters()[kGtn]++;
                if (oneGo) GtnStop(since);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGtn + 2]++; }
        }

        // EA's look at the far end of a leg: off the lot or in water the direction is mirrored. False = no direction here.
        static bool GtnGround(GameObject s, Vector3 at, float max, ref Vector3 way, bool boat)
        {
            ulong lot;
            if (((GtnPointFn)Bind(typeof(GtnPointFn), s, sGtnPoint))(at + way * max, out lot, boat)) return true;
            ulong here = s.LotCurrent.LotId;
            return ((GtnTurnFn)Bind(typeof(GtnTurnFn), s, lot == here || here == ulong.MaxValue ? sGtnSame : sGtnOff))(at, max, ref way);
        }

        // This direction was shut already, from the same place.
        static bool GtnAgain(Vector3[] tried, int n, Vector3 way)
        {
            for (int i = 0; i < n; i++) if (tried[i].x * way.x + tried[i].z * way.z > 0.99f) return true;
            return false;
        }

        static Route GtnLeg(GameObject s, int[] rooms, ulong option, ulong option2, Vector3 at, Vector3 way, float min, float max, float cone)
        {
            RadialRangeDestination d = new RadialRangeDestination();
            d.ScoreFunctionWeights[6] = 0.1f;
            d.mCenterPoint = at;
            d.mfMinRadius = min;
            d.mfMaxRadius = max;
            d.mConeVector = way;
            d.mfConeAngle = cone;
            Route leg = s.CreateSubPath(rooms, option, option2);
            leg.AddDestination(d);
            leg.PlanFromPoint(at);
            return leg;
        }

        static void GtnFinish(GameObject s, ref Route r, bool inRooms, int[] rooms, Vector3 end, Vector3 endDir, ulong option, ulong option2)
        {
            ((GtnEndFn)Bind(typeof(GtnEndFn), s, sGtnEnd))(ref r, inRooms, rooms, end, endDir, true, ObjectGuid.InvalidObjectGuid, option, option2);
        }

        static Route GtnPath(Sim s, GameObject.RunAroundPathLengthTuning tuning, int[] rooms, ulong option, ulong option2, Vector3 start, Vector3 end, Vector3 startDir, Vector3 endDir, bool rest)
        {
            float min, max, cone = MathUtils.Degree2Radian(tuning.fSubPathDirectionChangeConeAngleDegrees);
            tuning.GetValidatedSubPathLengths(out min, out max);
            Route r = null;
            int plans = 0, limit = kGtnPlans, shut = 0, turns = 0, n = 0, waits = 0;
            Vector3[] tried = new Vector3[kGtnTries];  // the n directions found shut from here, after the mirroring
            bool after = false;  // a leg was found after a shut one
            bool dragged = false;  // legpause off: a stretch of more than 10 ms
            uint since = SrcNowUs();
            int longest = 0;  // of the stretches that legpause ended
            while ((r == null || r.GetDistanceRemaining() < tuning.fTotalLengthTarget) && plans < limit && shut < kGtnTries)
            {
                Vector3 at = start, way = startDir;
                if (r != null)
                {
                    uint last = r.GetNumPaths() - 1;
                    r.GetPathEndPoint(last, ref at);
                    r.GetPathEndDirection(last, ref way);
                }
                way.Normalize();
                for (int i = 0; i < turns; i++) way = MathHelpers.RotateVectorNinetyDegrees(way, true);
                if (!GtnGround(s, at, max, ref way, false))
                {
                    if (shut > 0) { shut++; turns++; continue; }  // this side leaves the lot: the next one, no plan spent
                    if (r != null) r.ClearPaths();                // EA's end for a gallop that met no shut leg
                    r = null;
                    break;
                }
                if (GtnAgain(tried, n, way)) { shut++; turns++; continue; }
                Route leg = GtnLeg(s, rooms, option, option2, at, way, min, max, cone);
                plans++;
                if (leg.PlanResult.Succeeded())
                {
                    turns = n = 0;
                    if (shut > 0) after = true;
                    r = LpzJoin(r, leg);
                    int us = GtnUs(since);
                    if (!rest || !LpzWait(s, since)) continue;  // legpause (LegPause.cs)
                    waits++;
                    longest = Math.Max(longest, us);
                    if (s.HasBeenDestroyed) return r;
                    since = SrcNowUs();
                    continue;
                }
                if (shut == 0) limit = Math.Min(kGtnPlans, plans + kGtnShut - 1);  // where EA would have stopped
                tried[n++] = way;
                shut++;
                turns++;
                if (shut >= kGtnTries || plans >= limit || !Simulator.CheckYieldingContext(false)) continue;
                GtnStop(since);
                dragged |= LpzStretch(since);
                Simulator.Sleep(0u);
                if (s.HasBeenDestroyed) return r ?? leg;
                since = SrcNowUs();
            }
            if (shut > 0) GtnStop(Math.Max(longest, GtnUs(since)));
            GtnFinish(s, ref r, true, rooms, end, endDir, option, option2);
            LpzEnd(since, waits, rest, dragged);
            if (after) PatchCounters()[kGtn + 1]++;
            else if (shut > 0) PatchCounters()[kGtn + 3]++;
            return r;
        }

        // null = our own way did not work, EA's goes on
        static Route GtnTry(Sim s, GameObject.RunAroundPathLengthTuning tuning, int[] rooms, ulong option, ulong option2, Vector3 start, Vector3 end, Vector3 startDir, Vector3 endDir, bool rest)
        {
            try { return GtnPath(s, tuning, rooms, option, option2, start, end, startDir, endDir, rest); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGtn + 2]++; return null; }
        }

        public class GtnHook
        {
            public Route TurnHook(GameObject.RunAroundPathLengthTuning tuning, int[] validRooms, ulong routeOptionAddFlags, ulong routeOption2AddFlags, Vector3 startPosition, Vector3 endPosition,
                Vector3 startDir, Vector3 endDir)
            {
                Sim s = (object)this as Sim;
                bool land = s != null && (routeOption2AddFlags & kGtnBoat) == 0, turn = land && ShortcutOn("gallopturn"), rest = ShortcutOn("legpause");
                uint since = SrcNowUs();
                Route r = null;
                if (turn) r = GtnTry(s, tuning, validRooms, routeOptionAddFlags, routeOption2AddFlags, startPosition, endPosition, startDir, endDir, rest);
                else if (rest) r = LpzTry((GameObject)(object)this, tuning, validRooms, routeOptionAddFlags, routeOption2AddFlags, startPosition, endPosition, startDir, endDir);  // LegPause.cs
                bool own = r != null;
                if (!own) r = TurnOrig(tuning, validRooms, routeOptionAddFlags, routeOption2AddFlags, startPosition, endPosition, startDir, endDir);
                if (land && !turn) GtnSeen(r, tuning, since, !own);
                if (!turn && !rest && LpzStretch(since)) PatchCounters()[kLpz]++;
                return r;
            }
            public Route TurnOrig(GameObject.RunAroundPathLengthTuning tuning, int[] validRooms, ulong routeOptionAddFlags, ulong routeOption2AddFlags, Vector3 startPosition, Vector3 endPosition,
                Vector3 startDir, Vector3 endDir) { return null; }  // receives GameObject.CreateRoamingPathInternal's original body
        }
    }
}

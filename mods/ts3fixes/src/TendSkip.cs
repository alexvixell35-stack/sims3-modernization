using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // tendskip / tendskiphh (docs/891, default off). Tend Garden kept walking at a plant it cannot reach.
    //
    // [verified, decompiled] Plant.TendGarden<T>.Run wraps the plant's chores (harvest, weed, water, optimum
    // fertilize, emotion charge) one after another on its target. Each wrapped chore starts with
    // Plant.DoPlantRouteAndCheckInUse (a radial plan to the plant's soil, DoRoute, RouteFailed on a failed route).
    // After a failed chore the next one is still tried: IsChainingPermitted lets RouteFailed through and
    // TryWrappedInteraction clears the exit reasons first, so a boxed-in plant that needs three chores is planned three
    // times from the same spot, each with the route-fail balloon. Only after the last chore does the run add the plant
    // to IgnorePlants and continue with the nearest other plant. EA's own chains of one chore (WaterPlant, WeedPlant)
    // drop a plant after one failed route: that is the intent the wrapped loop misses.
    // [verified, player log 1209c] George's TendGarden planned to one frostable plant boxed in by a fairy floor lamp 5
    // times in two runs (3 in one run, the Sim standing still between tries).
    //
    // Fix: Plant.DoPlantRouteAndCheckInUse swapped. A final failed route (our DoRoute rules included) of a Sim whose
    // current interaction is a Tend Garden is remembered with that run and the object; a later route of the same run
    // to the same object answers at once as EA's failed route does (RouteFailed, false), with no plan and no balloon.
    // The run then ends its chores on that plant and goes on to the next plant as EA's loop does. The player's pick is
    // still tried first and keeps EA's full answer; no other target is chosen than EA's loop would choose.
    // Scope: tendskip = Sims the player does not control; tendskiphh = household and selected Sims, only with tendskip
    // on (Tend Garden is user-directed only, so in practice this is the household switch). Off = compare mode:
    // counted as "would". Installed only when tendskip is on at load (ApplyTuned).
    // Counters 8420-8424: skipped / would / exempt / remembered / errors. Check: TendSkipCheck.
    //
    // tendclip / tendcliphh (docs/891 §5, default off; hh only with tendclip). A player's wish: a Sim may clip through to
    // tend a boxed-in plant. [verified, decompiled] blockeduse does not see plant routes: Plant.DoPlantRoute plans a
    // RadialRangeDestination (a ring from 0.7 m round the soil, the plant's room), not a routing slot. reachuse's plant
    // kind only walks to a normal plan's nearest point in reach; a plant boxed in on every side by objects has none.
    // Same swap (Plant.DoPlantRouteAndCheckInUse; every plant chore routes through it: Tend Garden's wrapped chores and
    // the single Harvest / Weed / Water / Fertilize / Charge): the ring is planned as EA plans it; a plan that succeeds
    // is walked as EA walks it. A failed plan: (1) the shared grace (HhGraceMs, 2-3 s), then the same plan again;
    // (2) the plan with only the objects that block it ignored (Route.AddObjectToIgnoreForRoute: the planner's named
    // blocker, else the objects nearest the line from the Sim to the plant within kTcNear of the plant; at most 3;
    // never Sims, doors / stairs / any portal, cribs, the plant or its soil; no PassThroughObjects, so walls, locked doors
    // and Sims still block). Walked only when it ends at EA's tending ring (TendClipCore.EndOk: within 1.6 m of the
    // plant, its level), on no Sim and in no crib. No teleport. (3) otherwise EA's failed route (route-fail walk,
    // RouteFailed) and tendskip's memo as before. With reachuse on, tendclip runs first; reachuse still gets the failed
    // plan of step 3. Off = compare mode: a failed plant route counts as "would". Installed when tendskip or tendclip
    // is on at load. Counters 8630-8637: cases / grace walks / clip walks / kept / would / exempt / walk stopped /
    // errors. Check: TendSkipCheck (both rules).
    public static partial class Fixes
    {
        const int kTsSkipped = 8420, kTsWould = 8421, kTsExempt = 8422, kTsRemembered = 8423, kTsErrors = 8424;
        static readonly TendSkipCore sTs = new TendSkipCore();
        static bool sTsPatched;
        static string sTsLast = "none";
        static int sTsLines;
        const int kTsLineMax = 100;

        const int kTcCases = 8630, kTcGrace = 8631, kTcClip = 8632, kTcKept = 8633, kTcWould = 8634, kTcExempt = 8635, kTcStopped = 8636, kTcErrors = 8637;
        const float kTcNear = 1.6f;   // objects this close to the plant (flat) may be the ones that box it in
        static string sTcLast = "none";

        static void ApplyTendSkip()
        {
            if (!Instantiator.kTendSkip && !Instantiator.kTendClip) return;
            sTsPatched = Patch(typeof(Plant), "DoPlantRouteAndCheckInUse", new Type[] { typeof(Sim), typeof(IGameObject) }, typeof(TsRouteHook), "RouteHook", "RouteOrig");
        }

        // the run: the Tend Garden the Sim is running, 0 = none (other gardening chains keep EA's code)
        static int TsRun(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed) return 0;
            InteractionInstance ia = sim.CurrentInteraction;
            return ia is Plant.ITendGarden ? RuntimeHelpers.GetHashCode(ia) : 0;
        }

        static void TsLine(string s)
        {
            sTsLast = s;
            if (sTsLines++ < kTsLineMax) DiagLine("tendskip: " + s);
        }

        // true = answer as a failed route without planning
        static bool TsBefore(Sim sim, int run, IGameObject obj)
        {
            if (sTs.Count == 0 || !sTs.Skip(sim.ObjectId.Value, run, obj.ObjectId.Value)) return false;
            int[] c = PatchCounters();
            int d = TendSkipCore.Decide(ShortcutOn("tendskip"), ShortcutOn("tendskiphh"), IsPlayerSim(sim));
            string what = sim.FullName + " " + sim.CurrentInteraction.GetType().Name + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X");
            if (d == TendSkipCore.kWould) { c[kTsWould]++; TsLine("would skip (off): " + what + ", its route failed earlier in this run"); return false; }
            if (d == TendSkipCore.kExempt) { c[kTsExempt]++; return false; }
            c[kTsSkipped]++;
            TsLine(BuWho(sim) + " " + what + ": its route failed earlier in this run, not planned again");
            return true;
        }

        static void TsAfter(Sim sim, int run, IGameObject obj, bool ok)
        {
            ulong id = sim.ObjectId.Value, oid = obj.ObjectId.Value;
            if (ok) { if (sTs.Count != 0) sTs.Reached(id, run, oid); return; }
            if (!sim.HasExitReason(ExitReason.RouteFailed)) return;  // object in use, cancelled: not a reach problem
            if (sTs.Failed(id, run, oid)) PatchCounters()[kTsRemembered]++;
        }

        public static class TsRouteHook
        {
            public static bool RouteHook(Sim sim, IGameObject plantObj)
            {
                int run = 0;
                try
                {
                    if (plantObj != null && Instantiator.kTendSkip) run = TsRun(sim);
                    if (run != 0 && TsBefore(sim, run, plantObj))
                    {
                        sim.AddExitReason(ExitReason.RouteFailed);  // EA's answer for a failed plant route
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTsErrors]++; run = 0; }
                bool ok;
                int tc = TcDecide(sim, plantObj);
                if (tc == HhSharedCore.kGo) ok = TcRoute(sim, plantObj);
                else
                {
                    ok = RouteOrig(sim, plantObj);
                    if (!ok && tc == HhSharedCore.kWould && sim.HasExitReason(ExitReason.RouteFailed)) PatchCounters()[kTcWould]++;
                    else if (!ok && tc == HhSharedCore.kExempt && sim.HasExitReason(ExitReason.RouteFailed)) PatchCounters()[kTcExempt]++;
                }
                if (run != 0)
                {
                    try { TsAfter(sim, run, plantObj, ok); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTsErrors]++; }
                }
                return ok;
            }
            public static bool RouteOrig(Sim sim, IGameObject plantObj) { return false; }  // receives Plant.DoPlantRouteAndCheckInUse's body
        }

        // ---- tendclip / tendcliphh ----

        // kNone = not a plant route tendclip looks at (or tendclip not installed)
        static int TcDecide(Sim sim, IGameObject plantObj)
        {
            if (!Instantiator.kTendClip) return HhSharedCore.kNone;
            try
            {
                GameObject plant = plantObj as GameObject;
                if (sim == null || sim.HasBeenDestroyed || plant == null || plant.HasBeenDestroyed || !BuSimOk(sim)) return HhSharedCore.kNone;
                Lot lot = plant.LotCurrent;
                if (lot == null || lot.IsWorldLot) return HhSharedCore.kNone;
                return TendClipCore.Scope(sim.IsHuman, IsPlayerSim(sim), ShortcutOn("tendclip"), ShortcutOn("tendcliphh"));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTcErrors]++; return HhSharedCore.kNone; }
        }

        static void TcLine(string s)
        {
            sTcLast = s;
            if (sTsLines++ < kTsLineMax) DiagLine("tendclip: " + s);
        }

        // The plant's tending ring as Plant.DoPlantRoute asks for it (from 0.7 m, facing the plant, the plant's room).
        static Route TcPlantRoute(Sim sim, GameObject plant)
        {
            Route r = sim.CreateRoute();
            RadialRangeDestination d = new RadialRangeDestination();
            d.mTargetObject = plant;
            d.mCenterPoint = plant.Position;
            d.mfMinRadius = 0.7f;
            d.mfMaxRadius = -1f;
            d.mfPreferredSpacing = 0.03f;
            d.ScoreFunctionWeights[0] = 1f;
            d.mFacingPreference = RouteOrientationPreference.TowardsObject;
            r.SetValidRooms(plant.LotCurrent.LotId, new int[] { plant.RoomId });
            r.AddDestination(d);
            return r;
        }

        // DoPlantRouteAndCheckInUse's answer for a walk that ended (ok) or failed
        static bool TcAnswer(Sim sim, IGameObject plantObj, bool walked)
        {
            if (!walked) { sim.AddExitReason(ExitReason.RouteFailed); return false; }
            if (plantObj.InUse) { sim.AddExitReason(ExitReason.ObjectInUse); return false; }
            return true;
        }

        static bool TcCrib(Lot lot, Vector3 p)
        {
            if (lot == null) return false;
            foreach (Sims3.Gameplay.Objects.Beds.Crib c in lot.GetObjects<Sims3.Gameplay.Objects.Beds.Crib>())
                if (c != null && !c.HasBeenDestroyed && BuFlat(c.Position, p) < 0.9f && Math.Abs(c.Position.y - p.y) < 1f) return true;
            return false;
        }

        static bool TcIgnorable(GameObject o, GameObject plant, IGameObject plantObj, List<ObjectGuid> ignored)
        {
            if (o == null || o.HasBeenDestroyed) return false;
            bool target = o == plant || o == plantObj || o is Soil || o is Plant && BuFlat(o.Position, plant.Position) < 0.05f;
            return TendClipCore.Ignorable(o is Sim, target, o.PortalComponent != null, o is Sims3.Gameplay.Objects.Beds.Crib,
                o.InWorld && !o.InInventory && Math.Abs(o.Position.y - plant.Position.y) < 1f, ignored.Contains(o.ObjectId), ignored.Count);
        }

        // the next object to ignore: the planner's blocker, else the object near the plant closest to the Sim-plant line
        static GameObject TcNextBlocker(Sim sim, GameObject plant, IGameObject plantObj, RoutePlanResult pr, List<ObjectGuid> ignored)
        {
            GameObject named = pr.mBlockerObjectId != 0 ? GameObject.GetObject(new ObjectGuid(pr.mBlockerObjectId)) as GameObject : null;
            if (TcIgnorable(named, plant, plantObj, ignored)) return named;
            GameObject best = null;
            float bestD = float.MaxValue;
            Vector3 a = sim.Position, b = plant.Position;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(plant.Position, kTcNear))
            {
                if (!TcIgnorable(o, plant, plantObj, ignored) || o.LotCurrent != plant.LotCurrent) continue;
                float d = TcSegDist(o.Position, a, b);
                if (d < bestD) { bestD = d; best = o; }
            }
            return best;
        }

        static float TcSegDist(Vector3 p, Vector3 a, Vector3 b)
        {
            float vx = b.x - a.x, vz = b.z - a.z, l2 = vx * vx + vz * vz;
            float t = l2 > 1e-6f ? ((p.x - a.x) * vx + (p.z - a.z) * vz) / l2 : 0f;
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            float dx = a.x + t * vx - p.x, dz = a.z + t * vz - p.z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        // The grace: the Sim stands HhGraceMs (real time). False = cancelled, reset or destroyed meanwhile.
        static bool TcGrace(Sim sim)
        {
            int t0 = System.Environment.TickCount, ms = HhGraceMs();
            for (int i = 0; i < 2000 && System.Environment.TickCount - t0 < ms; i++)
            {
                Simulator.Sleep(10);
                if (sim.HasBeenDestroyed || sim.HasExitReason()) return false;
            }
            return true;
        }

        // The whole plant route for a Sim in tendclip's scope; DoPlantRouteAndCheckInUse's answer.
        static bool TcRoute(Sim sim, IGameObject plantObj)
        {
            GameObject plant = (GameObject)plantObj;
            int[] c = PatchCounters();
            Route r = null;
            RoutePlanResult saved = new RoutePlanResult();
            List<ObjectGuid> ignored = new List<ObjectGuid>();
            try
            {
                r = TcPlantRoute(sim, plant);
                RoutePlanResult pr = r.Plan();
                if (pr.Succeeded()) return TcAnswer(sim, plantObj, sim.DoRoute(r));  // EA's own walk
                saved = pr;
                c[kTcCases]++;
                string head = BuWho(sim) + " " + sim.FullName + " -> " + plant.GetType().Name + " 0x" + plant.ObjectId.Value.ToString("X") + " (" + pr.mType + ", blocker 0x" + pr.mBlockerObjectId.ToString("X") + ")";
                // 1. the grace, then the same plan
                bool graceOk = TcGrace(sim);
                if (graceOk)
                {
                    pr = r.Plan();
                    if (pr.Succeeded())
                    {
                        c[kTcGrace]++;
                        TcLine(head + ": open after the grace, walks");
                        return TcAnswer(sim, plantObj, sim.DoRoute(r));
                    }
                }
                // 2. only the blocking objects ignored
                bool planned = false, endOk = false;
                Vector3 end = Vector3.Invalid;
                if (graceOk)
                {
                    GameObject b = TcNextBlocker(sim, plant, plantObj, pr, ignored);
                    while (b != null)
                    {
                        ignored.Add(b.ObjectId);
                        r.AddObjectToIgnoreForRoute(b.ObjectId);
                        pr = r.Plan();
                        if (pr.Succeeded()) { planned = true; break; }
                        b = TcNextBlocker(sim, plant, plantObj, pr, ignored);
                    }
                    if (planned)
                    {
                        end = pr.mDestination;
                        endOk = TendClipCore.EndOk(BuFlat(end, plant.Position), end.y - plant.Position.y, BuSimAt(end, sim, plant.LotCurrent), TcCrib(plant.LotCurrent, end));
                    }
                }
                if (TendClipCore.Step(false, planned, endOk) == TendClipCore.kClip)
                {
                    c[kTcClip]++;
                    TcLine(head + ": walks through " + ignored.Count + " object(s) to " + BuAt(end));
                    bool walked = sim.DoRoute(r);
                    if (!walked) c[kTcStopped]++;
                    return TcAnswer(sim, plantObj, walked);
                }
                // 3. EA's failed route
                foreach (ObjectGuid g in ignored) r.RemoveObjectToIgnoreForRoute(g);
                ignored.Clear();
                c[kTcKept]++;
                TcLine(head + ": kept, " + (!graceOk ? "cancelled in the grace" : planned ? "the walk would end off the ring, on a Sim or in a crib at " + BuAt(end) : "no plan with the blockers ignored (" + pr.mType + ")"));
                r.PlanResult = saved;
                return TcAnswer(sim, plantObj, sim.DoRoute(r));
            }
            catch (ResetException) { throw; }
            catch (Exception)
            {
                c[kTcErrors]++;
                if (r != null) foreach (ObjectGuid g in ignored) r.RemoveObjectToIgnoreForRoute(g);
                return TsRouteHook.RouteOrig(sim, plantObj);
            }
        }

        // repro tendskip-check: "run" the rule with controls (no game state), "result" counters and the last line
        public static string TendSkipCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
                return "tendskip: patched=" + sTsPatched + " on=" + ShortcutOn("tendskip") + " hh=" + ShortcutOn("tendskiphh") + " skipped=" + c[kTsSkipped]
                    + " would=" + c[kTsWould] + " exempt=" + c[kTsExempt] + " remembered=" + c[kTsRemembered] + " errors=" + c[kTsErrors] + " last: " + sTsLast
                    + "; tendclip: on=" + ShortcutOn("tendclip") + " hh=" + ShortcutOn("tendcliphh") + " cases=" + c[kTcCases] + " grace=" + c[kTcGrace] + " clip=" + c[kTcClip]
                    + " kept=" + c[kTcKept] + " would=" + c[kTcWould] + " exempt=" + c[kTcExempt] + " stopped=" + c[kTcStopped] + " errors=" + c[kTcErrors] + " last: " + sTcLast;
            TendSkipCore m = new TendSkipCore();
            bool controls = TendSkipCore.Decide(false, true, true) == TendSkipCore.kWould && TendSkipCore.Decide(true, false, true) == TendSkipCore.kExempt
                && TendSkipCore.Decide(true, false, false) == TendSkipCore.kGo && TendSkipCore.Decide(true, true, true) == TendSkipCore.kGo
                && !m.Skip(1, 7, 9) && m.Failed(1, 7, 9) && !m.Skip(1, 7, 10) && !m.Skip(1, 8, 9) && m.Count == 0;
            m.Failed(1, 7, 9);
            bool repeat = m.Skip(1, 7, 9);
            int d = TendSkipCore.Decide(ShortcutOn("tendskip"), ShortcutOn("tendskiphh"), true);
            bool fixedNow = repeat && d == TendSkipCore.kGo;
            controls &= TendClipCore.Scope(true, true, false, true) == HhSharedCore.kWould && TendClipCore.Scope(true, true, true, false) == HhSharedCore.kExempt
                && TendClipCore.Scope(true, false, true, false) == HhSharedCore.kGo && TendClipCore.EndOk(0.9f, 0f, false, false)
                && !TendClipCore.EndOk(3f, 0f, false, false) && !TendClipCore.EndOk(0.9f, 0f, true, false) && !TendClipCore.EndOk(0.9f, 0f, false, true)
                && !TendClipCore.Ignorable(true, false, false, false, true, false, 0) && !TendClipCore.Ignorable(false, false, true, false, true, false, 0)
                && !TendClipCore.Ignorable(false, false, false, false, true, false, TendClipCore.kMaxIgnored);
            int dc = TendClipCore.Scope(true, true, ShortcutOn("tendclip"), ShortcutOn("tendcliphh"));
            return "tendskip check: controls ok=" + controls + ", tendclip household decision " + dc + ", members found=" + sTsPatched + ", household decision " + d + ", verdict: " + (fixedNow ? "FIXED" : "BROKEN");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // burnttilefloor (tuning kBurntTileFloor, ON by default since 2026-12-03, PR #837; docs/277 §3, §4.1, §8). EA bug fix.
    //
    // Sim+MopBurntTiles (MopFloor, solo, hidden "clean up burnt floor") asks its definition's GetMoppableLocations(lot)
    // = World.GetBurntTiles(lot) in both its Test (offer while any tile passes CanMopPuddle) and its Run (pushes
    // Terrain.MopBurnt for the first valid tile); MopBurnt's RouteToPuddle plans a radial goal around the tile, limited to the
    // tile's room and level, and retries once with CheckForFootprintsNearGoals off [verified, decompiled]. On the SV-Spring
    // Keaton lot all 432 MopBurnt plans in our logs (async and one sync, so not our async planner) aimed at the same goal
    // 1064.7,52.8,1243.2 and ended FailedBecauseNoDestinationSpecified; the tile stays burnt, so autonomy offers it again.
    //
    // Design 2 (2026-11-17, docs/277 §8): the first design dropped burnt tiles above the ground floor with no solid floor;
    // the SV list step counted 80 burnt tiles, no floor 0, while 20 MopBurnt plans failed, so that guess matched no real tile.
    // Now EA's own planner decides: when the last plan of an autonomous MopBurnt (footprint check off, EA's fallback) ends
    // FailedBecauseNoDestinationSpecified, its goal tile is learned as unreachable for kBtMemoHours sim-hours (7 sim-days), and
    // GetMoppableLocations leaves learned tiles out. Test then answers false when only such tiles are left, and Run goes to
    // the next tile. Learned tiles are forgotten when build/buy adds or removes an object on that lot (stairs, ladders,
    // doors), after kBtMemoHours, and at world quit.
    // Household rule: only autonomous mop targets go. MopBurntTiles is only ever autonomous in EA code (solo ad, imaginary
    // friend push, both isAutonomous true [verified]); a player-ordered Terrain.MopBurnt (click on a tile) is never learned
    // from and never filtered. A plan with no Sim or no lot (unknown scope) learns nothing. The visible outcome equals
    // vanilla's: EA's planner already said no destination, so the tile is never mopped either way. Nothing is written: the
    // tile stays burnt in the save. Other GetBurntTiles callers are untouched.
    // Counters (registry fixes-1135, fixes-1139): [1135] tiles left out, [1136] lists that lost a tile, [1137] lists left
    // empty, [1138] errors, [1139] tiles learned unreachable, [1140] NoDestination fails on a tile already learned (0 = the
    // memo held). Harness check: BurntTileCheck ("list", "push", "result"), repro burnt-tile-floor.
    //
    // Design 3 (2026-12-04, docs/277 §8.5): learn a room, not only a tile. SV logs: after every load the household walked all 80
    // burnt tiles (L2, room 0) one by one, 2 failed plans each, 10-24 in a row from one spot, because mopunreachable's copy of
    // Mopping.Run goes on to the next closest tile of the same room and level after each failure; NRaas Overwatch counts that
    // as a stuck Sim and resets it. Now, when a tile is learned and the failing Sim stood on another level of the same lot,
    // every burnt tile of that room on that level is inferred unreachable too (EA's RouteToPuddle limits the goals to the
    // tile's room and level, and a cross-level NoDestination is the "no route up" case; a same-level failure may be one
    // blocked spot and stays per tile). Inferred tiles leave MopBurntTiles' list and mopunreachable's run walk. A succeeded
    // plan of any Sim that ends in that room and level marks it reached: the inference is dropped and never made again there
    // until a build/buy object change on the lot. Same expiry and forget rules as the learned tiles; nothing is written.
    // Household rule: an inferred tile was never tried by EA's planner, so household, selected and unknown-scope Sims keep
    // design 2 (per tile) unless burnttilefloorhh (default off). Counters 5480-5487 (BurntTileCheck "result").
    // shortcut: a room split in two on one level (e.g. two decks in room 0, only one reachable) is refused whole until a Sim
    // plans into it; a per-tile canary would close that if it ever shows up.
    public static partial class Fixes
    {
        const int kCBtDropped = 1135, kCBtLists = 1136, kCBtEmpty = 1137, kCBtErr = 1138, kCBtLearned = 1139, kCBtRepeat = 1140;
        const int kCBtInfTiles = 5480, kCBtInfRegions = 5481, kCBtInfDropped = 5482, kCBtInfKept = 5483, kCBtInfRun = 5484,
            kCBtInfReleased = 5485, kCBtInfSame = 5486, kCBtInfErr = 5487;
        // lot -> (level, room) -> sim-hour inferred, or -1 = a Sim planned into it (reachable); lot -> tile key -> (level, room)
        static readonly Dictionary<ulong, Dictionary<int, float>> sBtRegion = new Dictionary<ulong, Dictionary<int, float>>();
        static readonly Dictionary<ulong, Dictionary<int, int>> sBtInfer = new Dictionary<ulong, Dictionary<int, int>>();
        // 7 sim-days: 24 sim-hours expired within ~2 real minutes at ultra speed (rerun2 on arm: every learned tile failed again
        // 122-155 s after it was learned, docs/277 §8.3); build/buy object changes on the lot still forget at once
        const float kBtMemoHours = 168f;
        static bool sBtReady;
        // lot -> tile key -> sim-hour learned (main thread only: plan results and autonomy tests)
        static readonly Dictionary<ulong, Dictionary<int, float>> sBtUnreach = new Dictionary<ulong, Dictionary<int, float>>();

        static void ApplyBurntTileFloor()
        {
            Type mop = typeof(Sim).GetNestedType("MopBurntTiles", BindingFlags.Public | BindingFlags.NonPublic);
            Type def = mop != null ? mop.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic) : null;
            if (def == null) { AppliedLog().Add("burnttilefloor: Sim+MopBurntTiles+Definition not found"); return; }
            sBtReady = Patch(def, "GetMoppableLocations", new Type[] { typeof(ulong) }, typeof(BurntTileHook), "LocHook", "LocOrig");
        }

        static int BtKey(LotLocation l) { return (l.mLevel & 0xFF) << 24 | (l.mX & 0xFFF) << 12 | (l.mZ & 0xFFF); }

        static bool BtLearned(ulong lot, LotLocation l)
        {
            Dictionary<int, float> m;
            float at;
            if (!sBtUnreach.TryGetValue(lot, out m) || !m.TryGetValue(BtKey(l), out at)) return false;
            float now = SimClock.ElapsedTime(TimeUnit.Hours);
            if (now >= at && now - at < kBtMemoHours) return true;
            m.Remove(BtKey(l));
            return false;
        }

        // RouteFailLog.RflPlan, after every failed plan: learn the goal tile of an autonomous MopBurnt whose last try found no destination
        static void BtPlanFailed(ScriptCore.Route r, Sim sim, RoutePlanResult res)
        {
            if (!sBtReady || res.mType != RoutePlanResultType.FailedBecauseNoDestinationSpecified) return;
            Terrain.MopBurnt mb = sim.CurrentInteraction as Terrain.MopBurnt;
            if (mb == null || !mb.Autonomous || !ShortcutOn("burnttilefloor")) return;
            int[] c = PatchCounters();
            try
            {
                if (r.GetOption(Route.RouteOption.CheckForFootprintsNearGoals)) return;  // EA retries with the footprint check off; only that answer counts
                Vector3 goal = r.GetApproximateOriginalDestination();
                LotLocation l = LotLocation.Invalid;
                ulong lot = World.GetLotLocation(goal, ref l);
                World.GetLotLocationAtFloor(goal, ref l);  // the level EA's RouteToPuddle limits the goals to
                if (lot == 0 || lot == ulong.MaxValue) return;  // unknown scope: keep
                if (BtLearned(lot, l)) { c[kCBtRepeat]++; return; }
                Dictionary<int, float> m;
                if (!sBtUnreach.TryGetValue(lot, out m)) sBtUnreach[lot] = m = new Dictionary<int, float>();
                if (m.Count >= 256) return;  // a lot with more unreachable tiles than that keeps EA's behaviour for the rest
                m[BtKey(l)] = SimClock.ElapsedTime(TimeUnit.Hours);
                c[kCBtLearned]++;
                BtInferRegion(lot, l, sim, c);
            }
            catch (Exception) { c[kCBtErr]++; }
        }

        static int BtRegionKey(LotLocation l) { return (l.mLevel & 0xFF) << 16 | (l.mRoom & 0xFFFF); }

        static bool BtFresh(float at)
        {
            float now = SimClock.ElapsedTime(TimeUnit.Hours);
            return at >= 0f && now >= at && now - at < kBtMemoHours;
        }

        // design 3: the learned tile l stands for every burnt tile of its room on its level, if the Sim stood on another level
        static void BtInferRegion(ulong lot, LotLocation l, Sim sim, int[] c)
        {
            int rk = BtRegionKey(l);
            Dictionary<int, float> rm;
            float was;
            if (sBtRegion.TryGetValue(lot, out rm) && rm.TryGetValue(rk, out was) && (was < 0f || BtFresh(was))) return;  // reached, or already inferred
            Vector3 pos = sim.Position;
            LotLocation s = LotLocation.Invalid;
            if (World.GetLotLocation(pos, ref s) != lot) { c[kCBtInfSame]++; return; }
            World.GetLotLocationAtFloor(pos, ref s);
            if (s.mLevel == l.mLevel) { c[kCBtInfSame]++; return; }
            LotLocation[] t = World.GetBurntTiles(lot, LotLocation.Invalid);
            Dictionary<int, int> im;
            if (!sBtInfer.TryGetValue(lot, out im)) sBtInfer[lot] = im = new Dictionary<int, int>();
            int n = 0;
            for (int i = 0; t != null && i < t.Length && im.Count < 1024; i++)
            {
                if (t[i].mLevel != l.mLevel) continue;
                Vector3 p = Vector3.Invalid;
                World.GetWorldPosition(lot, t[i], ref p);
                LotLocation r = LotLocation.Invalid;
                World.GetLotLocationAtFloor(p, ref r);
                if (r.mRoom != l.mRoom || r.mLevel != l.mLevel) continue;  // the room as the list step and RouteToPuddle read it
                im[BtKey(t[i])] = rk;
                n++;
            }
            if (rm == null) sBtRegion[lot] = rm = new Dictionary<int, float>();
            rm[rk] = SimClock.ElapsedTime(TimeUnit.Hours);
            c[kCBtInfRegions]++;
            c[kCBtInfTiles] += n;
        }

        static bool BtInferred(ulong lot, LotLocation t)
        {
            Dictionary<int, int> im;
            Dictionary<int, float> rm;
            int rk;
            float at;
            return sBtInfer.TryGetValue(lot, out im) && im.TryGetValue(BtKey(t), out rk) && sBtRegion.TryGetValue(lot, out rm)
                && rm.TryGetValue(rk, out at) && BtFresh(at);
        }

        // inferred tiles were never tried by EA's planner: household, selected and unknown-scope Sims keep them unless burnttilefloorhh
        static bool BtInferScope(Sim s) { return ShortcutOn("burnttilefloorhh") || !HouseholdExempt(s); }

        // RouteFailLog.RflPlan, after a succeeded plan while some lot has an inferred room: a plan that ends in a room and level
        // of that lot proves it reachable (inference dropped, never made again there until build/buy)
        static void BtPlanOk(ScriptCore.Route r)
        {
            try
            {
                Vector3 d = r.GetDestPoint();
                LotLocation l = LotLocation.Invalid;
                Dictionary<int, float> rm;
                if (!sBtRegion.TryGetValue(World.GetLotLocation(d, ref l), out rm)) return;
                World.GetLotLocationAtFloor(d, ref l);
                int rk = BtRegionKey(l);
                float at;
                bool had = rm.TryGetValue(rk, out at);
                if (had && at < 0f) return;
                if (had && BtFresh(at)) PatchCounters()[kCBtInfReleased]++;
                if (had || rm.Count < 64) rm[rk] = -1f;
            }
            catch (Exception) { PatchCounters()[kCBtInfErr]++; }
        }

        // MopUnreachable's run (MuClosest, MopBurnt only): for a Sim in scope, learned and inferred tiles are not walked to either
        static bool BtRunSkip(ulong lot, Vector3 v, Sim actor)
        {
            if (!sBtReady || !sBtUnreach.ContainsKey(lot) || !ShortcutOn("burnttilefloor")) return false;
            try
            {
                LotLocation l = LotLocation.Invalid;
                World.GetLotLocation(v, ref l);
                World.GetLotLocationAtFloor(v, ref l);
                if ((!BtLearned(lot, l) && !BtInferred(lot, l)) || !BtInferScope(actor)) return false;
                PatchCounters()[kCBtInfRun]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kCBtInfErr]++; return false; }
        }

        // RouteFailLog.RflObjectEvent in build/buy, and world quit (lot null = all)
        static void BtForget(ulong lot)
        {
            if (sBtUnreach.Count == 0) return;
            if (lot == 0) { sBtUnreach.Clear(); sBtRegion.Clear(); sBtInfer.Clear(); }
            else { sBtUnreach.Remove(lot); sBtRegion.Remove(lot); sBtInfer.Remove(lot); }
        }

        public class BurntTileHook
        {
            public LotLocation[] LocHook(ulong lotId)
            {
                LotLocation[] all = LocOrig(lotId);
                if (!sBtReady || all == null || all.Length == 0 || sBtUnreach.Count == 0 || OnWorker() || !ShortcutOn("burnttilefloor")) return all;
                int[] c = PatchCounters();
                try
                {
                    if (!sBtUnreach.ContainsKey(lotId)) return all;
                    int keep = 0, inf = 0, scope = 0;  // scope: 0 not asked yet, 1 the asking Sim may skip inferred tiles, 2 it keeps them
                    bool[] drop = new bool[all.Length];
                    for (int i = 0; i < all.Length; i++)
                    {
                        drop[i] = BtLearned(lotId, all[i]);
                        if (!drop[i] && BtInferred(lotId, all[i]))
                        {
                            if (scope == 0) scope = BtInferScope(RrTaskSim()) ? 1 : 2;  // Test and Run run on the asking Sim's task
                            if (scope == 1) { drop[i] = true; inf++; }
                        }
                        if (!drop[i]) keep++;
                    }
                    c[kCBtInfDropped] += inf;
                    if (scope == 2) c[kCBtInfKept]++;
                    if (keep == all.Length) return all;
                    LotLocation[] r = new LotLocation[keep];
                    for (int i = 0, k = 0; i < all.Length; i++) if (!drop[i]) r[k++] = all[i];  // EA's order kept
                    c[kCBtDropped] += all.Length - keep; c[kCBtLists]++;
                    if (keep == 0) c[kCBtEmpty]++;
                    return r;
                }
                catch (Exception) { c[kCBtErr]++; return all; }
            }
            public LotLocation[] LocOrig(ulong lotId) { return null; } // receives Sim+MopBurntTiles+Definition.GetMoppableLocations's original header
        }

        // Harness check (test only, agent reflect_call), on the active Sim's lot:
        //   list    burnt tiles: count, levels, solid floor, learned unreachable; the first 12 with world position and room
        //   push    queues EA's MopBurntTiles (autonomous, as EA pushes it) on every household Sim on that lot, with why not
        //   result  counters 1135-1140
        public static object BurntTileCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
                return "burnttilefloor: tiles left out 1135=" + c[kCBtDropped] + ", lists 1136=" + c[kCBtLists] + ", left empty 1137=" + c[kCBtEmpty]
                    + ", errors 1138=" + c[kCBtErr] + ", learned 1139=" + c[kCBtLearned] + ", repeat 1140=" + c[kCBtRepeat]
                    + "; inferred tiles 5480=" + c[kCBtInfTiles] + ", rooms 5481=" + c[kCBtInfRegions] + ", inferred left out 5482=" + c[kCBtInfDropped]
                    + ", lists kept for household 5483=" + c[kCBtInfKept] + ", run skips 5484=" + c[kCBtInfRun] + ", rooms reached 5485=" + c[kCBtInfReleased]
                    + ", same-level learns 5486=" + c[kCBtInfSame] + ", errors 5487=" + c[kCBtInfErr]
                    + " (burnttilefloorhh " + (ShortcutOn("burnttilefloorhh") ? "on" : "off") + ")";
            Sim sim = Sim.ActiveActor;
            Lot lot = sim != null ? sim.LotCurrent : null;
            if (lot == null || lot.IsWorldLot) return "burnttilefloor check: no active Sim on a lot";
            if (what == "list")
            {
                LotLocation[] t = World.GetBurntTiles(lot.LotId, LotLocation.Invalid);
                StringBuilder b = new StringBuilder();
                int nf = 0, learned = 0, inferred = 0;
                int[] lv = new int[8];
                for (int i = 0; i < t.Length; i++)
                {
                    bool floor = World.HasSolidFloor(lot.LotId, t[i]);
                    bool un = BtLearned(lot.LotId, t[i]);
                    if (!floor) nf++;
                    if (un) learned++;
                    else if (BtInferred(lot.LotId, t[i])) inferred++;
                    lv[t[i].mLevel & 7]++;
                    if (i >= 12) continue;
                    Vector3 p = Vector3.Invalid;
                    World.GetWorldPosition(lot.LotId, t[i], ref p);
                    LotLocation at = LotLocation.Invalid;
                    World.GetLotLocationAtFloor(p, ref at);
                    b.Append(" [").Append(t[i].mX).Append(',').Append(t[i].mZ).Append(" L").Append(t[i].mLevel).Append(" r").Append(at.mRoom)
                        .Append(" at ").Append(V(p)).Append(floor ? " floor" : " nofloor").Append(un ? " unreachable]" : "]");
                }
                StringBuilder lvs = new StringBuilder();
                for (int i = 0; i < lv.Length; i++) if (lv[i] > 0) lvs.Append(" L").Append(i).Append('=').Append(lv[i]);
                return "burnttilefloor: lot " + lot.LotId.ToString("X") + " burnt tiles " + t.Length + ", levels" + lvs + ", no floor " + nf
                    + ", learned unreachable " + learned + ", inferred " + inferred + " (switch " + (ShortcutOn("burnttilefloor") ? "on" : "off") + "):" + b;
            }
            if (what == "push")
            {
                int n = 0, other = 0, pet = 0, noIa = 0, refused = 0;
                foreach (Sim s in lot.GetSims())
                {
                    if (s == null || s.Household != sim.Household) { other++; continue; }
                    if (s.IsPet) { pet++; continue; }
                    InteractionInstance ii = Sim.MopBurntTiles.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    if (ii == null) noIa++;
                    else if (s.InteractionQueue.Add(ii)) n++;
                    else refused++;
                }
                return "burnttilefloor: MopBurntTiles queued for " + n + " household Sims on lot " + lot.LotId.ToString("X") + " (not household " + other + ", pets " + pet
                    + ", no instance " + noIa + ", queue refused " + refused + "; switch " + (ShortcutOn("burnttilefloor") ? "on" : "off") + ")";
            }
            return "burnttilefloor <list|push|result>";
        }
    }
}

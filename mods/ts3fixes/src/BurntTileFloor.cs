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
    // Design 2 (2026-11-17, docs/277 §8): EA's own planner decides: the goal tile of an autonomous MopBurnt whose last plan
    // (footprint check off, EA's fallback) ends FailedBecauseNoDestinationSpecified is learned as unreachable.
    // Design 3 (2026-12-03, docs/277 §8.5, review docs/data/dalexlol-review-wave2-1203.md Q5): one NoDestination result can
    // come from a temporary blocker (a Sim standing there, an object briefly in the way), and design 2 then hid a reachable
    // tile from every Sim on the lot for 7 sim-days, household included. Now (BtMemo, BurntTileFloorCore.cs): only plans of
    // non-household Sims teach (Fixes.HouseholdExempt; unknown scope = household); a tile is hidden only after a second such
    // failure at least 1 sim-hour after the first (a first failure with no second within 24 sim-hours is forgotten); it stays
    // hidden 6 sim-hours; and it is hidden only from non-household Sims, through MopFloor.IsLocationMoppableBySim (the
    // per-Sim check EA's Test and Run make on every listed tile; MopUnreachable.cs owns that hook and calls BtWithhold).
    // Household Sims always get EA's answer. Learned tiles are also forgotten when build/buy adds or removes an object on
    // that lot (stairs, ladders, doors) and at world quit. A player-ordered Terrain.MopBurnt never teaches (MopBurntTiles is
    // only ever autonomous in EA code [verified]). Nothing is written: the tile stays burnt in the save.
    // shortcut: the check sees a location, not which list it came from, so a puddle lying on a hidden burnt tile is also
    // withheld from non-household puddle mops for those hours; split per definition if that ever shows up.
    // Counters (registry fixes-1135, fixes-1139): [1135] answers withheld from a non-household Sim, [1136] answers on a
    // hidden tile kept for a household Sim (exempt), [1137] first failures held pending (not hidden), [1138] errors,
    // [1139] tiles learned (hidden), [1140] NoDestination fails on a tile already hidden. Harness check: BurntTileCheck
    // ("list", "push", "result"), repros burnt-tile-floor*, burnttile-blocker-hh.
    public static partial class Fixes
    {
        const int kCBtDropped = 1135, kCBtHhKept = 1136, kCBtPending = 1137, kCBtErr = 1138, kCBtLearned = 1139, kCBtRepeat = 1140;
        static bool sBtReady;  // set by ApplyMopUnreachable when its MopFloor.IsLocationMoppableBySim hook is in
        static readonly BtMemo sBtMemo = new BtMemo();  // main thread only: plan results and autonomy tests
        static ulong sBtTestLot;  // harness only: the tile BurntTileCheck("burnhere") burnt
        static LotLocation sBtTestLoc;

        static int BtKey(LotLocation l) { return (l.mLevel & 0xFF) << 24 | (l.mX & 0xFFF) << 12 | (l.mZ & 0xFFF); }
        static float BtNow() { return SimClock.ElapsedTime(TimeUnit.Hours); }

        // RouteFailLog.RflPlan, after every failed plan: learn from the goal tile of an autonomous MopBurnt whose last try found no destination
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
                switch (sBtMemo.Fail(lot, BtKey(l), BtNow(), HouseholdExempt(sim)))
                {
                    case BtMemo.kPending: c[kCBtPending]++; break;
                    case BtMemo.kLearned: c[kCBtLearned]++; break;
                    case BtMemo.kRepeat: c[kCBtRepeat]++; break;
                }
            }
            catch (Exception) { c[kCBtErr]++; }
        }

        // MopUnreachable.MopFloorHook, after EA said yes: true = answer no for this Sim (a hidden burnt tile, non-household Sim)
        static bool BtWithhold(Sim actor, Lot lot, LotLocation l)
        {
            if (!sBtReady || sBtMemo.Count == 0 || lot == null || OnWorker() || !sBtMemo.HasLot(lot.LotId) || !ShortcutOn("burnttilefloor")) return false;
            int[] c = PatchCounters();
            try
            {
                if (!sBtMemo.Learned(lot.LotId, BtKey(l), BtNow())) return false;
                if (HouseholdExempt(actor)) { c[kCBtHhKept]++; return false; }
                c[kCBtDropped]++;
                return true;
            }
            catch (Exception) { c[kCBtErr]++; return false; }
        }

        // RouteFailLog.RflObjectEvent in build/buy, and world quit (lot 0 = all)
        static void BtForget(ulong lot) { if (sBtMemo.Count > 0) sBtMemo.Forget(lot); }

        // Harness check (test only, agent reflect_call), on the active Sim's lot:
        //   list    burnt tiles: count, levels, solid floor, learned (hidden from non-household Sims); the first 12 with world position and room
        //   push    queues EA's MopBurntTiles (autonomous, as EA pushes it) on every household Sim on that lot, with why not
        //   result  counters 1135-1140
        //   burnhere / teach / unburn  repro burnttile-blocker-hh: burn the tile in front of the active Sim; two synthetic non-household
        //           NoDestination failures on it (a temporary blocker's result) and the live per-Sim answer; report whether it was mopped, clear it
        public static object BurntTileCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
                return "burnttilefloor: withheld npc 1135=" + c[kCBtDropped] + ", household kept 1136=" + c[kCBtHhKept] + ", pending 1137=" + c[kCBtPending]
                    + ", errors 1138=" + c[kCBtErr] + ", learned 1139=" + c[kCBtLearned] + ", repeat 1140=" + c[kCBtRepeat];
            Sim sim = Sim.ActiveActor;
            Lot lot = sim != null ? sim.LotCurrent : null;
            if (lot == null || lot.IsWorldLot) return "burnttilefloor check: no active Sim on a lot";
            if (what == "list")
            {
                LotLocation[] t = World.GetBurntTiles(lot.LotId, LotLocation.Invalid);
                StringBuilder b = new StringBuilder();
                int nf = 0, learned = 0;
                int[] lv = new int[8];
                float now = BtNow();
                for (int i = 0; i < t.Length; i++)
                {
                    bool floor = World.HasSolidFloor(lot.LotId, t[i]);
                    bool un = sBtMemo.Learned(lot.LotId, BtKey(t[i]), now);
                    if (!floor) nf++;
                    if (un) learned++;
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
                    + ", learned unreachable " + learned + " (switch " + (ShortcutOn("burnttilefloor") ? "on" : "off") + "):" + b;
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
            if (what == "burnhere" || what == "teach" || what == "unburn")
            {
                if (what == "burnhere")
                {
                    Vector3 p = sim.Position + sim.ForwardVector * 1.5f;  // a reachable floor tile in front of the Sim
                    LotLocation l = LotLocation.Invalid;
                    if (World.GetLotLocation(p, ref l) != lot.LotId) return "burnttilefloor burnhere: tile in front is not on the lot";
                    World.GetLotLocationAtFloor(p, ref l);
                    World.SetBurnt(lot.LotId, l, true);
                    sBtTestLot = lot.LotId; sBtTestLoc = l;
                    return "burnttilefloor burnhere: burnt " + l.mX + "," + l.mZ + " L" + l.mLevel + " burnt now " + World.IsBurnt(lot.LotId, l);
                }
                if (sBtTestLot != lot.LotId) return "burnttilefloor " + what + ": no burnhere tile on this lot";
                if (what == "unburn") { bool was = World.IsBurnt(lot.LotId, sBtTestLoc); World.SetBurnt(lot.LotId, sBtTestLoc, false); sBtMemo.Forget(lot.LotId); sBtTestLot = 0; return "burnttilefloor unburn: was burnt " + was; }
                // teach: two NoDestination failures of non-household Sims 1.5 sim-hours apart (what a temporary blocker would give), then the live answers
                int k = BtKey(sBtTestLoc);
                float now = BtNow();
                int a = sBtMemo.Fail(lot.LotId, k, now - 1.5f, false), b2 = sBtMemo.Fail(lot.LotId, k, now, false);
                bool live = sMuMoppable != null && (bool)sMuMoppable.Invoke(null, new object[] { sim, lot, sBtTestLoc });  // through our hook, as EA's Test asks
                return "burnttilefloor teach: fail1 " + a + " fail2 " + b2 + ", hidden npc " + sBtMemo.Hide(lot.LotId, k, now, false) + ", hidden household " + sBtMemo.Hide(lot.LotId, k, now, true)
                    + ", active Sim household " + HouseholdExempt(sim) + " moppable " + live + " (switch " + (ShortcutOn("burnttilefloor") ? "on" : "off") + ")";
            }
            return "burnttilefloor <list|push|result|burnhere|teach|unburn>";
        }
    }
}

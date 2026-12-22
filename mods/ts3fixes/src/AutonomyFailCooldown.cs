using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // autonomyfailcooldown (tuning kAutonomyFailCooldown, ON since the 2026-11-20 import; a cooldown, not an exact fix). Autonomy re-picks
    // interactions whose route keeps failing.
    // 11-17/18 runs, active-household autonomous failed plans: BP DoggySwimAround 1018, DoggyGetInPool 834, GetInPool 735
    // (Lala / Tiara Angelista), SV MopBurnt 678 (Keatons, 336 in one run), BP LookOutWindow 453, TB laundry 556, IP Scare 270;
    // 49-73% of the lines on a fixed target repeat the same Sim's previous failure. [verified, decompiled EA and simler90
    // UPDATE242] EA's only failure memory is per object for every Sim (GameObject.UpdateBlockTime from
    // InteractionQueue.ProcessOneInteraction when an ExitReason.CausesBlocking bit is set: IsBlocked 1 sim-minute, then
    // GetBlockingScore fades back over 30 sim-minutes), so the same Sim picks the same unreachable target again.
    //
    // Fix: when the same Sim's autonomous run of one interaction definition on one target object ends unsucceeded with a
    // failed route twice within kAfcWinMin sim-minutes, autonomy's scoring call for that (Sim, definition type, target) is
    // answered 0 for kAfcLenMin sim-minutes (InteractionObjectPair.TestAndCalculateScore, the one scoring entry for
    // autonomy pairs; the Test is not even run). A different object (another pool, window) stays open.
    // - Failure (InteractionQueue.DeQueue(false), AibHook): the head interaction is autonomous (InteractionFlags.Autonomous),
    //   not Cancelled, its Sim has no ExitReason.CancelExternal bit (player cancel, higher priority, script, posture), and a
    //   route failed: EA's ExitReason.RouteFailed (DoRoute with a failed plan) or the Sim's last plan failed while this
    //   interaction was the head (RflPlan, RouteFailLog.cs). A succeeded run (DeQueue(true)) clears the row.
    // - Refusal: only scoring calls whose search flags are Autonomous and not UserDirected (Autonomy.GetDefaultSearchFlags
    //   gives the PieMenuChoices search UserDirected); player-queued interactions never pass this method and are never
    //   counted (not Autonomous). A refused offer is only a pick autonomy does not make: no route, plan or running interaction
    //   changes. Household rule (2026-12-17, docs/1024): a skip applies to all Sims, so household, selected and
    //   unknown-scope Sims are recorded and refused as NPCs, counted apart [5470/5471] (autonomyfailcooldownhh does nothing).
    // - A continuation counts against the autonomous interaction that pushed it (2026-11-18): EA's continuation takes the
    //   pusher's GroupId (InteractionQueue.PushAsContinuation -> SetAsContinuation) [verified, decompiled]. A success with
    //   a continuation of its group queued behind it clears nothing; the continuation's end is the verdict, on the pusher's
    //   (definition, target) row. Its first example, the MopBurntTiles chain, never took this path (Immediate offers, below).
    // - Not keyed on their own: Terrain targets (MopBurnt, PlayInPuddle): each try goes to a new tile; burnttilefloor learns
    //   those tiles, and one counts on its Sim's offer (Immediate offers, below).
    // - Immediate offers (2026-12-05; plan-loops-1204 job sv-afc-hh-force: 3 failed MopBurnt runs of one household Sim
    //   inside the test window and 0 cooldowns, while a pet's PetBegForFood row started one). The continuation rule never
    //   saw the mop and pet puddle chains [verified, decompiled EA]: Sim+MopFloor (MopBurntTiles, MopPuddles) and
    //   Sim+PetPuddleInteraction (DrinkPuddle, PlayInPuddle) are ImmediateInteractions, and Autonomy.PerformInteraction
    //   hands an IImmediateInteraction to a Simulator task instead of InteractionQueue.Add. The offer is never a queue head:
    //   no DeQueue, no pusher, and its Terrain follow-up takes the group of whatever head is locked then, or none
    //   (PushAsContinuation). And Terrain.Mopping.Run returns true whatever its routes did (MopTile only adds
    //   ExitReason.RouteFailed; MopUnreachable.cs's copy returns true too), so a failed mop left the queue as a success.
    //   Now an autonomous, not Hidden head whose definition is Terrain.MopBurnt, MopPuddle, DrinkPuddle or PlayInPuddle
    //   counts on its Sim's offer row (the offer's definition type, target the Sim), with or without a recorded pusher.
    //   Its end (AfcRow.FollowUpEnd): unsucceeded as any head; succeeded with ExitReason.RouteFailed is a route failure;
    //   succeeded with another exit reason changes nothing; succeeded with no exit reason is a success. A run that mopped
    //   some tiles and failed at the next one ends RouteFailed too: counted. Until 2026-12-05 "succeeded with RouteFailed"
    //   also needed a failed last plan. plan-loops-1204b SV natural: 250 household MopBurntTiles picks, 247 failed MopBurnt
    //   routes, no MopBurnt row, because that flag was never set at DeQueue [verified, decompiled EA]:
    //   SimRoutingComponent.DoRoute answers a failed plan with DoRouteFailureBehavior, which plans a turn-to-face route
    //   (no blocker) or a walk to the blocker before DoRoute adds RouteFailed, and AfcPlan took that plan's success for the
    //   head's. The forced job's two cooldowns print "last RouteFailed" right after two failed plans: the same cleared
    //   flag. That job counted all the same [verified, decompiled the core mod package the test game loads, simler90
    //   UPDATE242 build]: it switches mopunreachable off, and that core has a Mopping.Run of its own, which returns false
    //   when nothing was mopped and RouteFailed is set. Natural play runs MopUnreachable.cs's copy of EA's Run (true).
    //   Also [verified, same code]: DoRoute's RouteFailed ends mopunreachable's run at the first failed route
    //   (MuStep sees an exit reason), so one pick is one tile (routefailflagfix, RouteFailFlagCore.cs); and burnttilefloor
    //   learns each tile, so SV's 494 MopBurnt lines were three passes over the same 80 tiles, 168-176 sim-hours apart
    //   (its 7 sim-day memo).
    //   Switches (AfcRow.ImmGate): a head of any Sim (household too, docs/1024) is taken only with autonomyfailcooldownimm (tuning
    //   kAutonomyFailCooldownImm, off; needs autonomyfailcooldown): autonomyfailcooldown has shipped on without these heads
    //   since 2026-11-20, so off, an NPC head runs none of this and ends as before (self-test: gate table, source guard).
    // - All targets (2026-11-18): route failures of one Sim's runs of one definition type on kDistinct (3) different targets
    //   within kAfcWinMin also refuse that definition's offers on every target for kAfcLenMin (AfcDefRow). The per-target rows
    //   are unchanged; a success clears both.
    // - LookOutWindow is not a failing interaction (2026-11-18, etl14f af18-bp-31361-m, household dog Roxy, 18 failed plans on
    //   WindowEuroMullion2x1, 0 rows). Windows+LookOutWindow is autonomy-scored (only Windows.OnStartup adds it; pets: same level,
    //   LookOutWindowFunScoring 1) and one run is one window [verified, decompiled EA = simler90 UPDATE242, callgraph]. Its
    //   RouteToWindow plans the paws spot on both sides of the window (PlanToMatrix each) and follows the one that planned; only
    //   if that DoRoute fails does it try the front-of-window cone, and Run returns false only when the cone's DoRoute fails too
    //   (SimRoutingComponent.DoRoute adds ExitReason.RouteFailed for a failed plan). The 13 NoDestinationSpecified plans are the
    //   outside spot of an upstairs window (goal room 0, mid-air); Roxy's next route end ("gohere end: cmd 4") was "route ok" at
    //   the inside spot 12 times: DeQueue(true), the row cleared, correctly. The other runs (the 5 NoPathToDestination plans
    //   included) ended "route false exit HigherPriorityNext" (a push of higher priority, an ExitReason.CancelExternal bit:
    //   never counted) or "route ok" [verified, log]. Counting a succeeded run whose last plan failed would cool down windows
    //   she reaches, so it is not done. A real LookOutWindow failure (cone route failed, no cancel) counts as any other.
    // - Script pushes (2026-11-18): a Hidden head was never picked from a scored offer (AfcRow.OwnRow): its failure records no
    //   row [1369]. DoggySwimAround: SwimmingInPool.SwimAroundCallback pushes it Hidden from a repeating posture alarm (every
    //   kMinumumMinutesToSatisfySwimming = 30 sim-minutes); simler90's Run ends at the first failed Wander, so each failure is
    //   its own run [verified, decompiled simler90 UPDATE242]. etl14f m: 12 of Roxy's cooldown lines were DoggySwimAround on
    //   one Pool [inferred: the alarm's pushes]. Pool.OnStartup also offers it to autonomy (Test: swimming in that pool); those
    //   picks are not Hidden and still count.
    // - Locked doors (2026-11-18): a failure within kAfcLockMin (10) sim-minutes of a FailedBecauseDestinationPortalLocked
    //   plan of that Sim never counts [1368]. etl14e af19-ap-31373-j: household Birds' CustomUseToilet on ToiletRanch failed
    //   8 times PortalLocked (+1 PlanFromPoint NoPath fallback), the bathroom door locked for privacy while another Sim was in,
    //   and the cooldown refused their only toilet for 120 sim-minutes (bladder risk). A lock clears on its own; a door that
    //   stays locked keeps EA's behaviour (no cooldown), the same as before this fix.
    // - Not from an autonomy search (2026-11-18 [1374]): EA labels an instance's origin by its AutonomySearchType, None for
    //   script, situation, reaction and continuation pushes (InteractionInstanceParameters.GetDisplayInfo); autonomy's picks
    //   carry the search running when they were made (Autonomy.RunAutonomy sets Autonomy, FindBestAction Generic, ...)
    //   [verified, decompiled]. A failed head with search type None records no row: its offer is never scored, so a cooldown
    //   refuses nothing. etl14h af18-bp-31361-n: townie Brigid Steele started 97 cooldowns on one GrandPiano, all
    //   PianistPerform, pushed Autonomous with RequiredNPCBehavior priority by Piano.PushRoleStartingInteraction from
    //   Pianist.SimulateRole (RoleManagerTask) [verified, decompiled]. A head pushed while its Sim's own search was yielded
    //   inherits that search type and still counts (rare; the old behaviour).
    // - Pianist re-push loop (2026-11-18 [1375], NPCs only): Pianist.SimulateRole re-pushes PianistPerform on every role
    //   pass while the pianist is on the lot and not on a break, with no memory of a failed route. Brigid's first plan each
    //   visit failed FailedBecauseDestinationPortalLocked (dh 72 m, the lounge on a tower) and the later runs failed at once
    //   with no plan line, ~194 failed runs in 27 min. When an NPC's role-pushed PianistPerform ends with a failed route (no
    //   cancel), EA's own Pianist.TakeABreak (the AskToTakeBreak social's call) pauses the re-push for kAfcPianistBreakMin
    //   sim-minutes; the next role pass retries. Household Sims too (docs/1024); gated by this switch.
    // - Household (2026-12-04, autonomyfailcooldownhh, tuning kAutonomyFailCooldownHh, off; needs autonomyfailcooldown).
    //   RETIRED 2026-12-10 (review of #979): the refusal is a skip of an autonomous pick, which the household rule forbids; the switch
    //   is kept so old ini files load but does nothing: household, selected and unknown-scope Sims are never recorded or refused.
    //   The text below is the design as contributed.
    //   12-03/12-04 natural runs, failed plans of one household Sim per hour [verified, logs]: IP a pet's RunAround
    //   477-570; BP a pet's RunAround 151-180, DoggyGetInPool 90-92, DoggySwimAround 83-96, DrinkPuddle 71-87 (one goal),
    //   a Sim's GetInPool 88-94; SV a pet's RunAround 52-157; TB DoLaundry 15-49 per Sim on 5 Sims. All EA code, no copy
    //   of ours [verified, decompiled]: Sim+RunAround's circular path (GameObject.CreateCircularPath) plans one radial
    //   goal per ring point around the pet, every one fails in a room smaller than the ring, and Run returns false;
    //   DoggyGetInPool.Run is one PlanToSlot; Sim+DrinkPuddle pushes Terrain.DrinkPuddle on the first valid puddle of
    //   the lot with no reach test (the immediate-offer rule above puts its failure on the pet's offer); WashingMachine+DoLaundry
    //   goes on to the next hamper after a failed route. EA remembers none of it, so autonomy picks each again. NRaas
    //   Overwatch's Stuck Check V2 counts every failed plan of a Sim that stays put and resets it (docs/07) [inferred
    //   for these loops: no log line records a reset]. With the switch on, household, selected and unknown-scope Sims
    //   are recorded and refused like NPCs (the player's own commands never pass the scoring call). Off: unchanged,
    //   counted [1364] only. Not covered: DoggySwimAround (Hidden alarm push [1369]; its Run tries every wander
    //   whatever the last one did), a RunAround that ends succeeded after failed sub-paths, LookOutWindow (above).
    //   Limit: the refusal lasts kAfcLenMin even when the way opens earlier (a moved object), also for a need object;
    //   the player's own commands are never refused.
    //   Household socials (2026-12-05, AfcRow.Records): a row whose definition type is SocialInteractionA.Definition itself
    //   is never recorded for a household, selected or unknown-scope Sim. plan-loops-1204b TBPRO: 6 of the 9 household
    //   cooldowns were SocialInteractionA on a housemate, 925 offers refused, while socials were 19 of the household's 226
    //   failed-plan lines. SocialInteractionA.Definition is one type for every social (its ActionKey field) [verified,
    //   decompiled EA], so one row refused every social toward that Sim for kAfcLenMin, and the target walks on, so two
    //   failed routes say little about the next try. Not ActionKey in the key: the next of EA's actions toward the same
    //   Sim would be picked at once. A social with a definition class of its own keeps its row, it refuses one interaction:
    //   a pet's Sim+PetBegForFood+Definition (5 household cooldowns in those logs), GiveGift, AskForHand [verified,
    //   decompiled: subclasses of SocialInteractionA.Definition; rows compare the exact type]. NPC rows have the same key
    //   and are unchanged (autonomyfailcooldown is on by default; no NPC row on a Sim in the 1204b logs).
    //   Harness check: AfcHhCheck ("push", "result", "window N", "len N"), repros afc-hh-force and afc-hh-natural.
    // In memory only (never saved), capped, cleared at world quit and load.
    // Counters [1360] autonomous offers refused, [1361] would have been refused (switch off), [1362] route failures recorded,
    // [1363] cooldowns started, [1364] route failures of a household, selected or unknown-scope Sim not recorded, [1365] errors, [1366] route failures of a
    // continuation recorded on its pusher or of a follow-up on its immediate offer, [1367] all-targets cooldowns started ("... on all targets for ..." line), [1368]
    // route failures not counted after a locked door, [1369] route failures of a Hidden (script-pushed) head not recorded,
    // [1374] route failures of a head not made by an autonomy search (search type None) not recorded, [1375] NPC pianist
    // breaks after a failed PianistPerform route.
    // [5470] household offers refused (autonomyfailcooldownhh on), [5471] household offers that would have been refused (rows
    // of an on phase, a switch off), [5472] household cooldowns started, [5473] household all-targets cooldowns started.
    // One "routefail autonomyfailcooldown:" line per new cooldown (first kAfcLines): the
    // "routefail" prefix has its own ts3native cap (userdiag.cpp); plain lines share one 400-line cap that play/nearvenue/
    // iaoutcome lines use up early (etl14d j: capped at log line 1709, first cooldown at 19041, 0 lines). Self-test:
    // tools/selftest/autonomyfailcooldown.
    public static partial class Fixes
    {
        const float kAfcWinMin = 60f, kAfcLenMin = 120f;
        const int kAfcSims = 256, kAfcRowsPerSim = 16, kAfcLines = 200;
        const float kAfcPianistBreakMin = 30f;
        // Sim object id -> rows
        static readonly Dictionary<ulong, List<AfcRow>> sAfcRows = new Dictionary<ulong, List<AfcRow>>();
        // Sim object id -> per-definition rows (failed targets, all-targets cooldown); same caps as sAfcRows
        static readonly Dictionary<ulong, List<AfcDefRow>> sAfcDefRows = new Dictionary<ulong, List<AfcDefRow>>();
        // Sim -> (head interaction, result) of its last plan when that plan failed and the head was autonomous
        static readonly Dictionary<Sim, KeyValuePair<InteractionInstance, RoutePlanResultType>> sAfcPlanFail = new Dictionary<Sim, KeyValuePair<InteractionInstance, RoutePlanResultType>>();
        // Sim object id -> the autonomous interaction whose success pushed a continuation (its group, definition type, target)
        static readonly Dictionary<ulong, AfcPusher> sAfcPusher = new Dictionary<ulong, AfcPusher>();
        sealed class AfcPusher { public ulong Group; public Type Def; public IGameObject Target; public string Name; }
        static long sAfcUntilMax, sAfcWin, sAfcLen;
        static int sAfcLogged;

        static void ApplyAutonomyFailCooldown()
        {
            Patch(typeof(InteractionObjectPair), "TestAndCalculateScore", new Type[] { typeof(AutonomyT), typeof(AutonomySearchType), typeof(InteractionFlags) },
                typeof(AutonomyFailCooldownHook), "ScoreHook", "ScoreOrig");
            // the failure side rides AibHook (AutonomyInUseBlock.cs, InteractionQueue.DeQueue) and RflPlan (RouteFailLog.cs)
        }

        public class AutonomyFailCooldownHook
        {
            public float ScoreHook(AutonomyT autonomy, AutonomySearchType autonomySearchType, InteractionFlags flags)
            {
                if ((sAfcUntilMax != 0 || sAfcAnySticky) && AfcRefuse((InteractionObjectPair)(object)this, autonomy, flags)) return 0f;
                return ScoreOrig(autonomy, autonomySearchType, flags);
            }

            // ScoreHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public float ScoreHook_v036(AutonomyT autonomy, AutonomySearchType autonomySearchType, InteractionFlags flags)
            {
                if (sAfcUntilMax != 0 && AfcRefuse((InteractionObjectPair)(object)this, autonomy, flags)) return 0f;
                return ScoreOrig(autonomy, autonomySearchType, flags);
            }
            public float ScoreOrig(AutonomyT autonomy, AutonomySearchType autonomySearchType, InteractionFlags flags) { return 0f; } // InteractionObjectPair.TestAndCalculateScore
        }

        // Sim object id -> sim tick of its last FailedBecauseDestinationPortalLocked plan (privacy-locked bathroom door)
        static readonly Dictionary<ulong, long> sAfcLock = new Dictionary<ulong, long>();
        const float kAfcLockMin = 10f;

        static void AfcClear() { sAfcRows.Clear(); sAfcDefRows.Clear(); sAfcPlanFail.Clear(); sAfcPusher.Clear(); sAfcLock.Clear(); sAfcUntilMax = 0; sAfcAnySticky = false; }

        // ---- afcsticky (tuning kAfcSticky, default off; docs/2080; needs autonomyfailcooldown) ----
        // A (Sim, definition, target) row whose cooldowns end in the same route failures (AfcRow.kStickAfter cooldowns in a
        // row, no success between) is held, not cooled again: its autonomous offers are refused until the target's place
        // changes (moved, or its lot edited in build/buy: Lot.TimeOfLastBuildBuy) or a run succeeds. Player-directed picks
        // never pass this scoring call. 12-17 player log: two household Sims picked PlayWithSprinkler on one sprinkler whose
        // slot a soil plot blocked, every sim-hour for 4+ hours (FailedBecauseNoPathToDestination, blocker Soil).
        // Counters [9915] holds started, [9916] offers refused by a hold, [9917] holds ended (place changed), [9918] would
        // hold (switch off), [9919] errors.
        static bool sAfcAnySticky;  // any hold started this world (in memory only, cleared with the rows)

        static long AfcPlace(IGameObject t)
        {
            Lot lot = t.LotCurrent;
            Vector3 p = t.Position;
            return AfcRow.PlaceKey(p.x, p.z, t.Level, lot != null ? lot.TimeOfLastBuildBuy.Ticks : 0L);
        }

        // Agent check (repro afcsticky-check): switches and counters.
        public static string AfcStickyCheck(string what)
        {
            int[] c = PatchCounters();
            return "afcsticky " + what + ": switch=" + (ShortcutOn("afcsticky") ? 1 : 0) + " cooldown=" + (ShortcutOn("autonomyfailcooldown") ? 1 : 0)
                + " holds=" + c[9915] + " refused=" + c[9916] + " ended=" + c[9917] + " would=" + c[9918] + " errors=" + c[9919];
        }

        static AfcDefRow AfcDefFind(List<AfcDefRow> rows, object def)
        {
            for (int i = 0; i < rows.Count; i++) if (rows[i].Def == def) return rows[i];
            return null;
        }

        static float sAfcWinMin = kAfcWinMin;  // kAfcWinMin unless a harness check changed it (AfcHhCheck "window", test only)
        static long AfcWin() { if (sAfcWin <= 0) sAfcWin = SimClock.ConvertToTicks(sAfcWinMin, TimeUnit.Minutes); return sAfcWin; }
        static float sAfcLenMin = kAfcLenMin;  // kAfcLenMin unless a harness check changed it (AfcHhCheck "len", test only)
        static long AfcLen() { if (sAfcLen <= 0) sAfcLen = SimClock.ConvertToTicks(sAfcLenMin, TimeUnit.Minutes); return sAfcLen; }

        // Immediate offers (header): the Terrain follow-up's definition -> the Sim solo offer that pushes it
        static readonly string[] kAfcImmName = { "MopBurntTiles", "MopPuddles", "DrinkPuddle", "PlayInPuddle" };
        static InteractionDefinition[] sAfcImmDef;
        static Type[] sAfcImmType;  // the offer's definition type, the row key AfcRefuse sees; null = not found, that follow-up as before

        static AfcPusher AfcImmOffer(InteractionDefinition d, Sim a)
        {
            if (sAfcImmDef == null)
            {
                Type[] ty = new Type[kAfcImmName.Length];
                try
                {
                    for (int k = 0; k < ty.Length; k++)
                    {
                        Type n = typeof(Sim).GetNestedType(kAfcImmName[k], BindingFlags.Public | BindingFlags.NonPublic);  // the two pet offers are private
                        FieldInfo f = n != null ? n.GetField("Singleton", BindingFlags.Public | BindingFlags.Static) : null;
                        object s = f != null ? f.GetValue(null) : null;
                        ty[k] = s != null ? s.GetType() : null;
                    }
                }
                catch (Exception) { PatchCounters()[1365]++; }  // once: the offers not found stay null
                sAfcImmType = ty;
                sAfcImmDef = new InteractionDefinition[] { Terrain.MopBurnt.Singleton, Terrain.MopPuddle.Singleton, Terrain.DrinkPuddle.Singleton, Terrain.PlayInPuddle.Singleton };
            }
            for (int k = 0; k < sAfcImmDef.Length; k++)
            {
                if (sAfcImmDef[k] != d || sAfcImmType[k] == null) continue;
                AfcPusher p = new AfcPusher();
                p.Def = sAfcImmType[k]; p.Target = a; p.Name = kAfcImmName[k];
                return p;
            }
            return null;
        }

        static AfcRow AfcFind(List<AfcRow> rows, object def, ulong target)
        {
            for (int i = 0; i < rows.Count; i++) if (rows[i].Target == target && rows[i].Def == def) return rows[i];
            return null;
        }

        // scoring side: true = answer 0 (refused)
        static bool AfcRefuse(InteractionObjectPair p, AutonomyT a, InteractionFlags flags)
        {
            try
            {
                long now = SimClock.CurrentTicks;
                if (now >= sAfcUntilMax && !sAfcAnySticky) return false;
                if (a.OverrideInteractionParameters.HasValue) flags |= a.OverrideInteractionParameters.Value.Flags;  // as EA's body does
                if (!AfcRow.AutonomousOffer((flags & InteractionFlags.Autonomous) != 0, (flags & InteractionFlags.UserDirected) != 0)) return false;
                Sim s = a.Actor;
                List<AfcRow> rows = null;
                List<AfcDefRow> drows = null;
                if (s == null) return false;
                bool have = sAfcRows.TryGetValue(s.ObjectId.Value, out rows);
                if (sAfcDefRows.Count > 0 && sAfcDefRows.TryGetValue(s.ObjectId.Value, out drows)) have = true;
                if (!have) return false;
                IGameObject t = p.Target;
                InteractionDefinition d = p.InteractionDefinition;
                if (t == null || d == null) return false;
                AfcRow r = rows != null ? AfcFind(rows, d.GetType(), t.ObjectId.Value) : null;
                bool cool = r != null && r.Cooling(now, AfcLen());
                bool held = false;
                if (!cool && r != null && r.Sticky)
                {
                    try
                    {
                        held = r.Held(AfcPlace(t));
                        if (!held) PatchCounters()[9917]++;
                    }
                    catch (Exception) { PatchCounters()[9919]++; }
                    cool = held && ShortcutOn("afcsticky");
                }
                if (!cool && drows != null)
                {
                    AfcDefRow dr = AfcDefFind(drows, d.GetType());
                    cool = dr != null && dr.Cooling(now, AfcLen());  // the definition on every target (3 distinct targets failed)
                }
                if (!cool) return false;
                // household, selected or unknown-scope Sims are refused as NPCs (docs/1024), counted apart
                int v = AfcRow.Verdict(ShortcutOn("autonomyfailcooldown"), IsPlayerSim(s), ShortcutOn("autonomyfailcooldownhh"));
                PatchCounters()[AfcRow.VerdictCounter(v)]++;
                if (held && AfcRow.Refused(v)) PatchCounters()[9916]++;
                return AfcRow.Refused(v);
            }
            catch (Exception) { PatchCounters()[1365]++; return false; }
        }

        // RflPlan (RouteFailLog.cs): after every plan of a Sim
        static void AfcPlan(Sim sim, bool ok, RoutePlanResultType t)
        {
            if (ok) { if (sAfcPlanFail.Count > 0) sAfcPlanFail.Remove(sim); return; }
            if (t == RoutePlanResultType.FailedBecauseDestinationPortalLocked)
            {
                if (sAfcLock.Count >= kAfcSims) sAfcLock.Clear();
                sAfcLock[sim.ObjectId.Value] = SimClock.CurrentTicks;  // kept past later plans: EA's fallback plans after a locked door fail other ways
            }
            InteractionQueue q = sim.InteractionQueue;
            InteractionInstance h = q != null ? q.GetHeadInteraction() : null;
            if (h == null || !h.Autonomous && !h.PushedAsContinuation) { if (sAfcPlanFail.Count > 0) sAfcPlanFail.Remove(sim); return; }  // a continuation: AfcDeQueue checks its pusher
            if (sAfcPlanFail.Count >= 64) sAfcPlanFail.Clear();  // a Sim reset mid-run never reaches DeQueue
            sAfcPlanFail[sim] = new KeyValuePair<InteractionInstance, RoutePlanResultType>(h, t);
        }

        // AibHook.DeQueueHook (AutonomyInUseBlock.cs): before EA's DeQueue(ok), the head still queued
        static void AfcDeQueue(InteractionQueue q, bool ok)
        {
            try
            {
                InteractionInstance i = q.GetHeadInteraction();
                Sim a = i != null ? i.InstanceActor : null;
                if (a == null) return;
                KeyValuePair<InteractionInstance, RoutePlanResultType> pf = new KeyValuePair<InteractionInstance, RoutePlanResultType>(null, RoutePlanResultType.Unknown);
                bool planFail = sAfcPlanFail.Count > 0 && sAfcPlanFail.TryGetValue(a, out pf) && pf.Key == i;
                if (planFail) sAfcPlanFail.Remove(a);
                ulong sid = a.ObjectId.Value;
                AfcPusher pu = null;
                bool ofPusher = i.PushedAsContinuation && sAfcPusher.Count > 0 && sAfcPusher.TryGetValue(sid, out pu) && pu != null && pu.Group == i.GroupId;
                // immediate offers (header): a follow-up head counts on its Sim's offer, whatever pushed it and whatever its Run returned
                AfcPusher imm = AfcRow.ImmGate(i.Autonomous, i.Hidden, ShortcutOn("autonomyfailcooldownimm")) ? AfcImmOffer(i.InteractionDefinition, a) : null;  // any Sim's only with the switch
                if (imm != null)
                {
                    if (ofPusher) sAfcPusher.Remove(sid);
                    int end = AfcRow.FollowUpEnd(ok, a.HasExitReason(), a.HasExitReason(ExitReason.RouteFailed));
                    if (end == AfcRow.kEndNeither) return;
                    ok = end == AfcRow.kEndOk;
                    pu = imm;
                    ofPusher = true;
                }
                bool rf = !ok && (planFail || a.HasExitReason(ExitReason.RouteFailed));
                if (rf && i.Autonomous && !i.Cancelled && !a.HasExitReason(ExitReason.CancelExternal)) AfcRoleBreak(a, i);
                bool unscored = rf && i.Autonomous && !i.Hidden && !AfcFromSearch(i);  // a script push: autonomy never scored it
                bool own = AfcRow.OwnRow(i.Autonomous, i.Hidden || unscored, ok);
                if (!own && !ofPusher)
                {
                    if (rf && i.Autonomous) PatchCounters()[unscored ? 1374 : 1369]++;  // a Hidden or search-less script push: no offer to refuse
                    return;
                }
                IGameObject t = i.Target;
                InteractionDefinition d = i.InteractionDefinition;
                InteractionInstance nx = ok ? q.GetNextInteraction() : null;  // EA's AddNext puts a continuation right behind the locked head
                bool contQueued = nx != null && nx.PushedAsContinuation && nx.GroupId == i.GroupId;
                int row = AfcRow.Row(ok, own, ofPusher, contQueued, t is Terrain);
                if (row == AfcRow.kWait)
                {
                    if (!ofPusher && i.Autonomous && !i.Hidden && t != null && d != null && !(t is Terrain) && AfcFromSearch(i))
                    {
                        if (sAfcPusher.Count >= kAfcSims) sAfcPusher.Clear();
                        AfcPusher np = new AfcPusher();
                        np.Group = i.GroupId; np.Def = d.GetType(); np.Target = t; np.Name = i.GetType().Name;
                        sAfcPusher[sid] = np;
                    }
                    return;
                }
                if (ofPusher) sAfcPusher.Remove(sid);  // the group's last continuation: its verdict is the pusher's
                if (row == AfcRow.kNone || sAfcRows.Count == 0 && sAfcDefRows.Count == 0 && ok) return;
                Type dt = null;
                string what = null;
                if (row == AfcRow.kPusher) { t = pu.Target; dt = pu.Def; what = pu.Name + " via " + i.GetType().Name; }
                else if (d != null) { dt = d.GetType(); what = i.GetType().Name; }
                if (t == null || dt == null) return;
                if (ok)
                {
                    List<AfcRow> have = null;
                    AfcRow done = sAfcRows.TryGetValue(sid, out have) ? AfcFind(have, dt, t.ObjectId.Value) : null;
                    if (done != null) done.Ok();
                    List<AfcDefRow> dhave = null;
                    AfcDefRow ddone = sAfcDefRows.Count > 0 && sAfcDefRows.TryGetValue(sid, out dhave) ? AfcDefFind(dhave, dt) : null;
                    if (ddone != null) ddone.Ok();
                    return;
                }
                bool routeFailed = a.HasExitReason(ExitReason.RouteFailed);
                long lockAt = 0;
                bool recentLock = sAfcLock.Count > 0 && sAfcLock.TryGetValue(sid, out lockAt) && SimClock.CurrentTicks - lockAt < SimClock.ConvertToTicks(kAfcLockMin, TimeUnit.Minutes);
                if (recentLock && (routeFailed || planFail)) PatchCounters()[1368]++;
                if (!AfcRow.CountsAsRouteFailure(true, i.Cancelled, a.HasExitReason(ExitReason.CancelExternal), routeFailed, planFail, recentLock)) return;
                bool hh = IsPlayerSim(a);  // household rows count apart (5472/5473); recorded and refused as NPC rows (docs/1024)
                List<AfcRow> rows = null;
                if (!sAfcRows.TryGetValue(sid, out rows))
                {
                    // shortcut: more than 256 Sims with failures drops every row (in memory only anyway); grow if [1362] climbs while [1363] stalls
                    if (sAfcRows.Count >= kAfcSims) sAfcRows.Clear();
                    rows = new List<AfcRow>();
                    sAfcRows[sid] = rows;
                }
                AfcRow r = AfcFind(rows, dt, t.ObjectId.Value);
                if (r == null)
                {
                    if (rows.Count >= kAfcRowsPerSim) rows.RemoveAt(0);
                    r = new AfcRow();
                    r.Target = t.ObjectId.Value;
                    r.Def = dt;
                    rows.Add(r);
                }
                int[] c = PatchCounters();
                if (!hh) { c[1362]++; if (row == AfcRow.kPusher) c[1366]++; }  // household failures stay in [1364]
                long now = SimClock.CurrentTicks;
                bool one = r.Fail(now, AfcWin(), AfcLen());
                AfcDefRow dr = null;
                bool all = AfcDefFail(sid, dt, t.ObjectId.Value, now, out dr);
                if (!one && !all) return;
                if (one && r.Until > sAfcUntilMax) sAfcUntilMax = r.Until;
                int hold = AfcRow.kHoldNone;
                if (one)
                {
                    try { hold = r.Hold(ShortcutOn("afcsticky"), AfcPlace(t)); }
                    catch (Exception) { c[9919]++; }
                    if (hold == AfcRow.kHoldStarted) { c[9915]++; sAfcAnySticky = true; }
                    else if (hold == AfcRow.kHoldWould) c[9918]++;
                }
                if (all && dr.Until > sAfcUntilMax) sAfcUntilMax = dr.Until;
                if (one) c[hh ? 5472 : 1363]++;
                if (all) c[hh ? 5473 : 1367]++;
                string who = a.FullName + ", " + what + " on " + t.GetType().Name + " 0x" + t.ObjectId.Value.ToString("X");
                string last = " (last " + (planFail ? pf.Value.ToString() : "RouteFailed") + "), " + (hh ? "household, " : "") + "autonomous offers "
                    + AfcRow.VerdictText(AfcRow.Verdict(ShortcutOn("autonomyfailcooldown"), hh, ShortcutOn("autonomyfailcooldownhh")));
                // "routefail" prefix: ts3native's own line cap (header); no ", route " in the line, so no job fields are appended
                if (hold == AfcRow.kHoldStarted && sAfcLogged < kAfcLines)
                {
                    sAfcLogged++;
                    DiagLine("routefail autonomyfailcooldown: " + who + ": " + r.Cools + " cooldowns in a row ended in failed routes" + last + ", held until the target moves or its lot is edited (afcsticky)");
                }
                if (one && sAfcLogged < kAfcLines)
                {
                    sAfcLogged++;
                    DiagLine("routefail autonomyfailcooldown: " + who + ": 2 failed routes within " + sAfcWinMin + " sim-minutes" + last + " for " + sAfcLenMin + " sim-minutes");
                }
                if (all && sAfcLogged < kAfcLines)
                {
                    sAfcLogged++;
                    DiagLine("routefail autonomyfailcooldown: " + who + ": failed routes on " + AfcDefRow.kDistinct + " different targets within " + sAfcWinMin + " sim-minutes" + last + " on all targets for " + sAfcLenMin + " sim-minutes");
                }
            }
            catch (Exception) { PatchCounters()[1365]++; }
        }

        // Harness check (test only, agent reflect_call), on the active Sim's lot:
        //   push    queues EA's MopBurntTiles on every household Sim there as an autonomy pick (search type Autonomy). Through the
        //           queue, where autonomy runs its own pick in a Simulator task; either way the failed MopBurnt counts on the
        //           Sim's MopBurntTiles offer (header, Immediate offers)
        //   result  counters 1360-1365 and 5470-5473, and the rows a failure can stop at before it is recorded (1368, 1369, 1374)
        //   len N   test only: the cooldown in sim-minutes, 0 = kAfcLenMin again. plan-loops-1204 12-05: the harness's game ran
        //           about 435 ticks a real second (log), 37.5 ticks a sim-minute (SimClock.ConvertToTicks), so kAfcLenMin is about
        //           10 real seconds and may end before the Sim's next autonomy search scores the offer [inferred]
        //   window N  test only: the failure window in sim-minutes, 0 = kAfcWinMin again. plan-loops-1204: at the harness's game
        //           speed the household's own failing MopBurnt picks came 6.4 and 23.8 sim-hours apart (ticks in the log), never
        //           twice in kAfcWinMin, and EA's queue refused every push (13 of 13 over all runs); push now names EA's test result
        public static object AfcHhCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
                return "autonomyfailcooldownhh: refused 5470=" + c[5470] + ", would 5471=" + c[5471] + ", cooldowns 5472=" + c[5472] + ", all targets 5473=" + c[5473]
                    + ", household failures 1364=" + c[1364] + ", errors 1365=" + c[1365] + ", npc refused 1360=" + c[1360] + ", npc cooldowns 1363=" + c[1363]
                    + ", npc recorded 1362=" + c[1362] + ", after a locked door 1368=" + c[1368] + ", hidden head 1369=" + c[1369] + ", not from a search 1374=" + c[1374] + ", window " + sAfcWinMin + " sim-minutes"
                    + ", cooldown " + sAfcLenMin + " sim-minutes (switches " + (ShortcutOn("autonomyfailcooldown") ? "on" : "off") + " / hh " + (ShortcutOn("autonomyfailcooldownhh") ? "on" : "off") + ")";
            if (what.StartsWith("window "))
            {
                int m;
                if (!int.TryParse(what.Substring(7), out m) || m < 0) return "autonomyfailcooldownhh window <sim-minutes, 0 = default>";
                sAfcWinMin = m > 0 ? m : kAfcWinMin;
                sAfcWin = 0;  // AfcWin reads it again
                return "autonomyfailcooldownhh: failure window " + sAfcWinMin + " sim-minutes" + (m > 0 ? " (test only)" : " (default)");
            }
            if (what.StartsWith("len "))
            {
                int m;
                if (!int.TryParse(what.Substring(4), out m) || m < 0) return "autonomyfailcooldownhh len <sim-minutes, 0 = default>";
                sAfcLenMin = m > 0 ? m : kAfcLenMin;
                sAfcLen = 0;  // AfcLen reads it again; going back to the default ends the longer cooldowns (AfcRow.Cooling)
                return "autonomyfailcooldownhh: cooldown " + sAfcLenMin + " sim-minutes" + (m > 0 ? " (test only)" : " (default)");
            }
            if (what != "push") return "autonomyfailcooldownhh <push|result|window N|len N>";
            Sim sim = Sim.ActiveActor;
            Lot lot = sim != null ? sim.LotCurrent : null;
            if (lot == null || lot.IsWorldLot) return "autonomyfailcooldownhh check: no active Sim on a lot";
            InteractionDefinition def = Sim.MopBurntTiles.Singleton as InteractionDefinition;
            if (def == null) return "autonomyfailcooldownhh check: MopBurntTiles is not an InteractionDefinition";
            int n = 0, skipped = 0, noIa = 0, refused = 0;
            string why = "";
            foreach (Sim s in lot.GetSims())
            {
                if (s == null || s.Household != sim.Household || s.IsPet) { skipped++; continue; }
                InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, s), s,
                    new InteractionPriority(InteractionPriorityLevel.Autonomous), AutonomySearchType.Autonomy, InteractionFlags.Autonomous, new GameObjectHit(GameObjectHitType.Object), null, false);
                InteractionInstance ii = def.CreateInstanceFromParameters(ref p);
                if (ii == null) noIa++;
                else if (s.InteractionQueue.Add(ii)) n++;
                else { refused++; why += " " + AfcTestName(ii); }
            }
            return "autonomyfailcooldownhh: MopBurntTiles queued as an autonomy pick for " + n + " household Sims on lot " + lot.LotId.ToString("X")
                + " (skipped " + skipped + ", no instance " + noIa + ", queue refused " + refused + (why.Length > 0 ? ":" + why : "") + ")";
        }

        // EA's queue refuses an instance whose Test fails (InteractionQueue.InsertInteraction) and keeps the result to itself.
        static string AfcTestName(InteractionInstance ii)
        {
            try
            {
                InteractionInstanceParameters ip = ii.GetInteractionParameters();
                GreyedOutTooltipCallback cb = null;
                return ii.InteractionDefinition.Test(ref ip, ref cb).ToString();
            }
            catch (Exception e) { return e.GetType().Name; }
        }

        // made by an autonomy search (EA's origin label, header); an unreadable instance counts as one (the old behaviour)
        static bool AfcFromSearch(InteractionInstance i)
        {
            try { return i.GetInteractionParameters().AutonomySearchType != AutonomySearchType.None; }
            catch (Exception) { return true; }
        }

        // NPC pianist whose role-pushed PianistPerform route failed: EA's Pianist.TakeABreak stops SimulateRole's re-push (header)
        static int sAfcPianistLogged = 0;
        static void AfcRoleBreak(Sim a, InteractionInstance i)
        {
            if (i.GetType().Name != "PianistPerform" || i.GetType().FullName != "Sims3.Gameplay.Objects.HobbiesSkills.Piano+PianistPerform") return;
            if (!ShortcutOn("autonomyfailcooldown")) return;
            Sims3.Gameplay.Roles.Pianist p = a.SimDescription != null ? a.SimDescription.AssignedRole as Sims3.Gameplay.Roles.Pianist : null;
            if (p == null || p.IsOnBreak()) return;
            p.TakeABreak(SimClock.ConvertToTicks(kAfcPianistBreakMin, TimeUnit.Minutes));
            PatchCounters()[1375]++;
            if (sAfcPianistLogged < 20)
            {
                sAfcPianistLogged++;
                DiagLine("routefail afcpianist: " + a.FullName + " townie, PianistPerform route failed, role re-push paused for " + kAfcPianistBreakMin + " sim-minutes (Pianist.TakeABreak)");
            }
        }

        // the definition's distinct failed targets (AfcDefRow); true = an all-targets cooldown started
        static bool AfcDefFail(ulong sid, Type dt, ulong target, long now, out AfcDefRow dr)
        {
            List<AfcDefRow> rows = null;
            if (!sAfcDefRows.TryGetValue(sid, out rows))
            {
                if (sAfcDefRows.Count >= kAfcSims) sAfcDefRows.Clear();  // shortcut as sAfcRows: more than 256 Sims drops every row
                rows = new List<AfcDefRow>();
                sAfcDefRows[sid] = rows;
            }
            dr = AfcDefFind(rows, dt);
            if (dr == null)
            {
                if (rows.Count >= kAfcRowsPerSim) rows.RemoveAt(0);
                dr = new AfcDefRow();
                dr.Def = dt;
                rows.Add(dr);
            }
            return dr.Fail(target, now, AfcWin(), AfcLen());
        }
    }
}

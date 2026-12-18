using System;

namespace Ts3Fixes
{
    // Game-independent part of autonomyfailcooldown (AutonomyFailCooldown.cs), kept free of game types so the offline
    // self-test (tools/selftest/autonomyfailcooldown) compiles it alone. Times are sim ticks.
    //
    // One row per Sim, interaction definition type and target object: the earlier route failure still inside the window.
    // The second route failure inside the window starts a cooldown of len; a run of it that succeeds clears the row.
    public sealed class AfcRow
    {
        public ulong Target;  // target object id
        public object Def;    // interaction definition type (object: no game types here)
        public long F0;       // the earlier failure, valid when N == 1
        public int N;
        public long Until;    // end of the cooldown, 0 = none
        // afcsticky (docs/2080): cooldowns started in a row with no success between, and the hold that follows them
        public int Cools;
        public bool Sticky;
        public long Place;    // the target's place when the hold started (position, level, its lot's last build/buy)

        // a route failure at now; true = this failure started the cooldown
        public bool Fail(long now, long win, long len)
        {
            if (N == 1 && now - F0 > win) N = 0;
            if (N == 1) { Until = now + len; N = 0; Cools++; return true; }
            F0 = now;
            N = 1;
            return false;
        }

        // a run that succeeded: the target works again
        public void Ok() { N = 0; Until = 0; Cools = 0; Sticky = false; }

        // afcsticky: the target failed again right after its cooldown (kStickAfter cooldowns in a row, no success between).
        // A cooldown only waits a fixed time; when the way is blocked for good (an object on the target's slot, an upstairs
        // Sim with no route down) every cooldown ends in the same failures. The row is then held until the target's place
        // changes (moved, or its lot edited in build/buy mode) or a run of it succeeds. No tuning: EA's own data (the
        // route failures, the target's position and Lot.TimeOfLastBuildBuy). Returns 0 nothing, 1 hold started, 2 would
        // (switch off).
        public const int kStickAfter = 2;
        public const int kHoldNone = 0, kHoldStarted = 1, kHoldWould = 2;
        // mutant: ["first cooldown holds","Cools < kStickAfter","Cools < 1"]
        // mutant: ["off holds","if (!on) return kHoldWould;","if (false) return kHoldWould;"]
        public int Hold(bool on, long place)
        {
            if (Sticky || Cools < kStickAfter) return kHoldNone;
            if (!on) return kHoldWould;
            Sticky = true;
            Place = place;
            return kHoldStarted;
        }

        // is the row held for the target's place now? A changed place ends the hold and the count (the way may be open).
        // mutant: ["moved still held","place == Place) return true;","true) return true;"]
        public bool Held(long place)
        {
            if (!Sticky) return false;
            if (place == Place) return true;
            Sticky = false;
            Cools = 0;
            return false;
        }

        // the place key: target position (decimetres), level and its lot's last build/buy tick
        public static long PlaceKey(float x, float z, int level, long lastBuildBuy)
        {
            long px = (long)Math.Round(x * 10f), pz = (long)Math.Round(z * 10f);
            return unchecked(((px * 73856093L) ^ (pz * 19349663L) ^ ((long)level * 83492791L)) * 31L + lastBuildBuy);
        }

        // inside the cooldown, and it ends no more than len ahead (a clock that went back never keeps a Sim out longer)
        public bool Cooling(long now, long len) { return Until != 0 && now < Until && Until - now <= len; }

        // the head interaction left the queue unsucceeded: does it count as a route failure? Only autonomous runs, never a
        // cancel (the player, a higher-priority push or a script: Cancelled or an ExitReason.CancelExternal bit), and only
        // when a route failed: EA's ExitReason.RouteFailed (SimRoutingComponent.DoRoute with a failed plan) or the Sim's last
        // plan, made while this interaction was the head, failed (Runs that check the plan and return without DoRoute).
        public static bool CountsAsRouteFailure(bool autonomous, bool cancelled, bool cancelReason, bool routeFailedReason, bool lastPlanFailed)
        {
            return CountsAsRouteFailure(autonomous, cancelled, cancelReason, routeFailedReason, lastPlanFailed, false);
        }

        // recentLock: the Sim had a FailedBecauseDestinationPortalLocked plan in the last kAfcLockMin sim-minutes (a bathroom
        // door locked for privacy while another Sim is inside). That clears on its own; cooling down the only toilet would
        // leave the Sim without one for the whole cooldown, so it never counts (EA's own retry behaviour stays).
        public static bool CountsAsRouteFailure(bool autonomous, bool cancelled, bool cancelReason, bool routeFailedReason, bool lastPlanFailed, bool recentLock)
        {
            return autonomous && !cancelled && !cancelReason && !recentLock && (routeFailedReason || lastPlanFailed);
        }

        // which row a head leaving the queue counts on: none, its own (definition, target), its pusher's (a continuation of the
        // group whose autonomous pusher was recorded), or wait (a success with a continuation of its group queued behind it:
        // the continuation's end decides, so EA's MopBurntTiles "success" that only pushed MopBurnt clears nothing)
        public const int kNone = 0, kOwn = 1, kPusher = 2, kWait = 3;
        public static int Row(bool ok, bool autonomous, bool ofPusher, bool continuationQueued, bool terrainTarget)
        {
            if (ok && continuationQueued) return kWait;
            if (ofPusher) return kPusher;
            return autonomous && !terrainTarget ? kOwn : kNone;
        }

        // does the immediate-offer rule (AutonomyFailCooldown.cs header, "Immediate offers") take this head? Autonomous and not
        // Hidden; any Sim's (household too, docs/1024) only with autonomyfailcooldownimm (default off).
        // mutant: ["npc ignored","!hidden && npcOn","!hidden"]
        // mutant: ["hidden ignored","autonomous && !hidden","autonomous"]
        // mutant: ["autonomous ignored","autonomous && !hidden","!hidden"]
        public static bool ImmGate(bool autonomous, bool hidden, bool npcOn) { return autonomous && !hidden && npcOn; }

        // How the follow-up head of an immediate offer ended. EA's
        // Terrain.Mopping.Run returns true whatever its routes did (MopTile only adds ExitReason.RouteFailed), so "succeeded"
        // with that reason set is a route failure, nothing to learn when another exit reason ended the run, a success with
        // no exit reason. The head's last plan is not asked (2026-12-05, plan-loops-1204b SV: 250 household MopBurntTiles
        // picks, 247 failed MopBurnt routes, no row): after a failed plan EA's SimRoutingComponent.DoRoute runs
        // DoRouteFailureBehavior, which plans a turn-to-face route or a walk to the blocker, and that plan succeeds
        // [verified, decompiled EA], so "the last plan failed" was false for every such head. A blocker on a reached tile
        // counts too, as it always did for a pet puddle head (its Run returns false there).
        public const int kEndOk = 0, kEndFail = 1, kEndNeither = 2;
        public static int FollowUpEnd(bool ok, bool anyExitReason, bool routeFailedReason)
        {
            if (!ok || routeFailedReason) return kEndFail;  // CountsAsRouteFailure decides, as for any head
            return anyExitReason ? kEndNeither : kEndOk;
        }

        // may the head's own (definition, target) row change? Autonomous only. A Hidden head was pushed by script code, never
        // picked from a scored offer: no Sims3.Gameplay.Autonomy.Autonomy method sets InteractionInstance.Hidden [verified, EA
        // callgraph; simler90 UPDATE242 inferred the same, fail-safe: a missed cooldown], and SwimmingInPool.SwimAroundCallback
        // pushes DoggySwimAround Hidden from a posture alarm [verified, decompiled EA and simler90]. A cooldown has nothing to
        // refuse there: its failure is not recorded [1369]. Its success still clears (the target works).
        public static bool OwnRow(bool autonomous, bool hidden, bool ok) { return autonomous && (ok || !hidden); }

        // an autonomy scoring call may be refused: the search's flags say autonomous and not user-directed (EA:
        // Autonomy.GetDefaultSearchFlags gives PieMenuChoices UserDirected, every other search Autonomous)
        public static bool AutonomousOffer(bool autonomousFlag, bool userDirectedFlag) { return autonomousFlag && !userDirectedFlag; }

        // What a cooling row does to an offer. household = household, selected or unknown scope: refused as NPCs, counted apart (2026-12-17,
        // docs/1024: a skip applies to all Sims); hhOn is ignored.
        public const int kRefuse = 0, kWould = 1, kRefuseHh = 2, kWouldHh = 3;
        // mutant: ["hh not refused","household) return on ? kRefuseHh : kWouldHh;","household) return kWouldHh;"]
        // mutant: ["hh swapped","return on ? kRefuseHh : kWouldHh;","return on ? kWouldHh : kRefuseHh;"]
        // mutant: ["npc swapped","return on ? kRefuse : kWould;","return on ? kWould : kRefuse;"]
        public static int Verdict(bool on, bool household, bool hhOn)
        {
            if (household) return on ? kRefuseHh : kWouldHh;  // counted apart, refused as NPCs (docs/1024)
            return on ? kRefuse : kWould;
        }
        public static bool Refused(int verdict) { return verdict == kRefuse || verdict == kRefuseHh; }
        public static int VerdictCounter(int verdict) { return verdict == kRefuse ? 1360 : verdict == kWould ? 1361 : verdict == kRefuseHh ? 5470 : 5471; }
        public static string VerdictText(int verdict)
        {
            return Refused(verdict) ? "refused" : verdict == kWould ? "would be refused (switch off)" : "would be refused (household, switch off)";
        }
    }

    // One row per Sim and interaction definition type (2026-11-18): the distinct targets whose route failed inside the window,
    // newest failure each. kDistinct of them start a cooldown of the definition on every target (a Sim hopping from one
    // unreachable object to the next). Its motivating case was wrong: etl14f af18-bp-31361-m shows Roxy Dog's LookOutWindow
    // "failures" are plans of the window's outside paws spot that EA rejects in a run that then reaches the inside spot, or runs
    // cancelled by HigherPriorityNext (AutonomyFailCooldown.cs header), so no real failure of hers is missed.
    public sealed class AfcDefRow
    {
        public const int kDistinct = 3;
        public object Def;
        public readonly ulong[] T = new ulong[kDistinct];  // target ids, 0 = free
        public readonly long[] At = new long[kDistinct];   // that target's last failure
        public long Until;                                 // end of the all-targets cooldown, 0 = none

        // a route failure on target at now; true = this failure started the all-targets cooldown
        public bool Fail(ulong target, long now, long win, long len)
        {
            int slot = -1, n = 0;
            for (int i = 0; i < kDistinct; i++)
            {
                if (T[i] != 0 && (now - At[i] > win || now < At[i])) T[i] = 0;  // out of the window (or a clock that went back)
                if (T[i] == 0) { if (slot < 0) slot = i; continue; }
                if (T[i] == target) { At[i] = now; return false; }
                n++;
            }
            T[slot] = target;  // a free slot exists: a full row of kDistinct already started the cooldown and was emptied
            At[slot] = now;
            if (n + 1 < kDistinct) return false;
            for (int i = 0; i < kDistinct; i++) T[i] = 0;  // counting starts over after the cooldown
            Until = now + len;
            return true;
        }

        // a run of the definition that succeeded: forget the failed targets and any cooldown
        public void Ok() { for (int i = 0; i < kDistinct; i++) T[i] = 0; Until = 0; }

        public bool Cooling(long now, long len) { return Until != 0 && now < Until && Until - now <= len; }
    }
}

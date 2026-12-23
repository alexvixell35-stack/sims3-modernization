namespace Ts3Fixes
{
    // routefailflagfix (tuning kRouteFailFlagFix, off; 2026-12-05, the sibling sweep after plan-loops-1204b). The
    // game-independent rules; self-test tools/selftest/routefailflagfix.
    //
    // [verified, decompiled EA] SimRoutingComponent.DoRoute answers a route whose plan failed with DoRouteFailureBehavior and
    // only then adds ExitReason.RouteFailed. The behaviour plans a route of its own: with no blocker in the plan result a
    // turn-to-face route at the Sim's own position (RoutingComponent.PlanRouteTurnToFace, PlanToMatrix), with one a walk to
    // the blocker. A walk that fails later (a replan) gets no exit reason from DoRoute. Two of our readers took that plan
    // or that reason for news about the Sim's own route:
    // - watchdog (RouteFixes.cs NotePlanResult): any successful plan dropped the Sim's failed-plan count (sRouteFails), so
    //   the "route plans failing" rule (10 failed plans from one spot) and hiddenroomnpc's "it tried to leave and could not"
    //   never added up for a Sim whose failed routes end with EA's turn. On: a successful plan whose goal is under 1 m from
    //   the Sim (a turn in place; the D5 memo beside it has that rule since docs/151) leaves the count alone.
    // - mopunreachable (MopUnreachable.cs RunFixed): the reason DoRoute adds looked like a cancel (MuStep), so the run ended
    //   at the first failed route: no skip, no memo, one tile per pick (plan-loops-1204b SV natural: 250 MopBurntTiles
    //   picks, 247 failed routes). Its skip only ever ran for a blocked tile. On: after a failed route only an exit reason
    //   besides RouteFailed is a cancel; the tile is skipped and RouteFailed taken off again, as slotretry does
    //   (SlotRetry.cs SlrDecide). The run still ends RouteFailed when it mopped nothing.
    // Off: both as before. Household Sims: the watchdog only reports them ([2066]); the mop run is mopunreachable's, every Sim.
    // The same sweep found no other reader that misses the failure [verified, source]: autonomyfailcooldown's rows take
    // RouteFailed itself (AfcRow.FollowUpEnd since e824af98, CountsAsRouteFailure before); burnttilefloor, poolfailmemo,
    // objfailmemo, petstartleskip, wildlotskip, trashoutsidefallback and reachcache act at the failed plan; puddlereach and
    // boatroamcap read Run's result; blockeduse's RouteEnded runs after a walk; slotretry already sets RouteFailed aside.
    // No counters of its own: [2766] (puddles skipped in a run) and [51] / [2066] (watchdog) show it. Since 2026-12-05 one:
    // [5474] learned burnt tiles left out of a mop run's next-tile pick (RunLeavesLearnedOut).
    public static class RouteFailFlagCore
    {
        public const float kTurnM = 1f;

        // a successful plan with its goal this near the Sim is a turn in place: it says nothing about the Sim's routes
        public static bool Turn(bool goalKnown, float goalDistance) { return goalKnown && goalDistance < kTurnM; }

        // does a successful plan drop the Sim's failed-plan count?
        public static bool OkClears(bool on, bool turn) { return !(on && turn); }

        // a mop run after one tile: is the Sim's exit reason a cancel? routeFailed = this tile's route failed
        public static bool MopCancelled(bool on, bool routeFailed, bool anyReason, bool onlyRouteFailedReason)
        {
            return anyReason && !(on && routeFailed && onlyRouteFailedReason);
        }

        // burnttilefloor (BurntTileFloor.cs) leaves its learned tiles out of MopBurntTiles' list, not out of the mop run's own
        // tile walk: MopBurnt.GetValidTiles is World.GetBurntTiles [verified, decompiled]. With the run going on after a failed
        // route, an autonomous MopBurnt run tried every learned tile again (plan-loops-1204c SV natural, on: [2766] 479 tiles
        // skipped, [2767] 0 runs that mopped after a skip, burnttile repeat 244). On, with burnttilefloor on: such a run leaves
        // the learned tiles out of its next-tile pick. A player-ordered MopBurnt is never filtered, as in burnttilefloor.
        public static bool RunLeavesLearnedOut(bool on, bool burnttilefloor, bool burntRun, bool autonomous)
        {
            return on && burnttilefloor && burntRun && autonomous;
        }
    }
}

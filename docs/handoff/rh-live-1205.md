# Handoff: rabbit-hole lots clouded in live mode (docs/370 §55), 2026-12-05

Branch `gaps/rh-live-1205` (on `gaps/reader-proxy-1205`), worktree `.claude/worktrees/rh-live-1205` (game-copy junction made).

## Done
- §55 choke-point table (one static RE pass), `kCloudedRabbitHoleLive` (default off): `CloudedRabbitHoleLive.cs`,
  `CloudedRhLiveCore.cs`, hooks in `CloudedProxy.cs` (mark career map, scan rule, per-Sim rebind), harness ops `rhlive`,
  `rhquery`, `rhjoblist`, `rhrecloud`. Self-test `tools/selftest/rhlive` (10/10 mutants). selftest-all 0 FAIL after
  `swap-stack-audit --recompute`.
- Build `ts3fixes.clouded-rhlive-1205` (registered), staged at `game-copy/ts3fixes.package.clouded-rhlive-1205`; native unchanged.
- Queue `clouded-rhlive-1205.json` NOT ARMED, dry-run clean.

## Next
1. Native selftest on a quiet machine (not run: game chains were running). Then run the queue.
2. Wire `RhRecloudRefusal` / `RhRecloudDetach` / `RhRecloudRowBits` into `gaps/f2-recloud-desim-1205` at merge (§55.4) and add a
   re-cloud-while-at-work step (needs that branch's `recloud:<lot>` op).
3. Measure how often live play runs a rabbit-hole query (`rhlive page-in lots=N why=`): if map tags / shopping fire it at once,
   the gain is world-load only; then consider narrowing the query hook per `RabbitHoleType` (needs a type record on the row).
4. Rodney: OK for the household rule (household-bound rows always in; commute-only paging is for unseen NPCs)?

## §56 deferred queries (2026-12-05, second agent)
- `kCloudedRabbitHoleDeferredQuery` (off): `CloudedRhQuery.cs`, `CloudedRhQueryCore.cs`, native skip-list `r` records (`clouded.cpp`
  ops 7/8, IC `RhRec`). Self-test `tools/selftest/rhquery` (8/8 mutants); native selftest ok (`out-rhquery1205`).
- Builds `ts3fixes.clouded-rhquery-1205` (on), `ts3fixes.clouded-rhquery-off-1205`, `native.clouded-rhquery-1205`; queue
  `clouded-rhquery-1205.json` NOT ARMED (on/off, SV + BP; `rhqstats` = the page-in count).
- Next: run the queue; then per-caller hooks for the ~25 random picks and `CheckAndUpdateRouteForStations` (docs/370 §56.3 Open).

## §56.4 pick-one sites + route stations (2026-12-05, third agent)
- Built (docs/370 §56.4): padded answers for 26 random-pick query sites (RNG peek via native IC `CloudedNative.Rng`, winner's lot
  only), `paddraw` for the bar-brawl police draw, route station hook (`CheckAndUpdateRouteForStations`), mark records every rabbit
  hole in global query order (rank = record index), `rhqstats` with lookups n/us and classes pad / paddraw / station.
- Builds rebuilt under the same names (`ts3fixes.clouded-rhquery-1205`, `-off-1205`, `native.clouded-rhquery-1205`); the native
  build's selftest ran inside build.cmd while a game job ran (ok).
- Next: run `clouded-rhquery-1205` (the mark must be fresh: game 1 marks with the new world-wide records); read `pad fallback`
  sites and `lookups` us; map tags after `gaps/clouded-identity-1205` lands (base-getter hooks + reattach entry, §56.4).

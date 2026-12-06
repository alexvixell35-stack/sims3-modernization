# Lane C: clouded rabbit holes under "clouded = away" (2026-12-05)

Branch `gaps/lane-c-rabbitholes-1205` (worktree `.claude/worktrees/lane-c-rabbitholes-1205`), off `gaps/clouded-integ-1205b`
(9196a2430). Pushed to remote `dev` only. Design + facts: docs/370 §79, ledger docs/51 §672, rule docs/376 §11.

## Built
- `kCloudedRhAway` (Instantiator, default off; needs `kCloudedRabbitHoleDeferredQuery`). Code `mods/ts3fixes/src/CloudedRhAway.cs`,
  `CloudedRhQueryCore.Away` / `IsModSite` (pure), hook lines in `CloudedRhQuery.cs` (H3 helper) and `CloudedRabbitHoleLive.cs`
  (GetObjects, `Career.Locations`).
- 4 of the 48 still-paging query sites are AWAY (NPC / world only), 44 stay PLAN: `docs/data/clouded-rhq48-sites-1205.tsv`.
- Mod callers (frame outside `Sims3.` / `ScriptCore.` / `System.` / ours) that are unclassified get not-there (NRaas broad walks).
- NPC job search: `Career.FindClosestCareerLocation(SimDescription, OccupationNames)` wrapped; outside household scope the
  `Career.Locations` read pages nothing in (NRaas StoryProgression FindJob, EA townies). Household scope = `IsPlayerSim` /
  `IsPlayerDesc`, unknown or throw = household.
- ProSports: no code. It is the plan (held via `RhHhNoPark` + must-load page-in, already built). Facts in §79.1.
- Harness ops `rhaway`, `prosports-join`. Self-test `tools/selftest/rhquery` (+6 core cases, +4 mutants, +shape checks).

## Builds / queue
- `ts3fixes.clouded-rhaway-1205` = integ on-set + `kCloudedRhAway` (`build-fixes.ts --on ... --tag clouded-rhaway-1205 --name
  ts3fixes-rhaway-1205`), staged `game-copy/ts3fixes.package.clouded-rhaway-1205`; native unchanged (`native.clouded-integ-1205b`).
- Queue `tools/harness/queues/clouded-rhaway-1205.json`, NOT ARMED, dry-run ok: `sv-rhaway-prosports` (repro
  `clouded-rhaway-sv-prosports`), `sv-rhaway-sp` (repro `clouded-rhaway-sv-sp`, mod set `lc7-nraas-1123` = SP + SP Career +
  Woohooer; `compat-sp-1122` was refused: it carries ErrorTrap / Overwatch, already in the user Mods).

## Next
1. Arm after the integ chain: `node tools/harness/chain.ts start lanec-rhaway --after <last chain> <worktree>:tools/harness/queues/clouded-rhaway-1205.json`.
2. If `sv-rhaway-sp` shows `away 0` (soft step), SP found no job during the 2 sim-days: lengthen, or force a FindJob via SP's own
   menu (no NRaas file patch).
3. GC-9: stadium season alarm (`StartNewGame`) = rule-5 pin; catch-up candidate one `StartNewGame` per missed game day (§79.1).
4. Household-switch window for a ProSports career with the stadium out (I-672-5).
5. The 44 PLAN sites keep paging in; a later pass could lend per caller.

# Handoff: map tags design C (gaps/maptag-c-1205, 2026-12-05)

Branch `gaps/maptag-c-1205` (on `gaps/rh-live-1205`), worktree `.claude/worktrees/maptag-c-1205`. Design and state: docs/370 §62 (§62.8 = second step).
Switch `kCloudedMapTags` (off). Packages built with
`--on kCloudedBorn,kCloudedVacant,kCloudedDesimStub,kCloudedOwnables,kCloudedReaderProxy,kCloudedRabbitHoleHold,kCloudedRabbitHoleLive,kCloudedRabbitHoleDeferredQuery,kCloudedMapTags`.
Not run in game.

## Builds and queues
- First step: `ts3fixes.clouded-maptag-1205` + `native.clouded-rhquery-1205`, queue `clouded-maptag-1205.json` (ARMED in chain
  night1205-maptag by the orchestrator; do not change that build or queue while it may run).
- Second step (§62.8): `ts3fixes.clouded-maptag-1205b` + `native.clouded-maptag-1205b` (staged `game-copy/ts3fixes.package.clouded-maptag-1205b`,
  `game-copy/ts3native.asi.clouded-maptag-1205b`), queue `clouded-maptag-1205b.json` + repros `clouded-maptag-b-sv/bp` (NOT ARMED, dry-run clean).

## Done
§62.4-62.6 (first step); §62.8: born draw point (native Mark op 9), shells (EA `ShellMapTag` served from the `Lot`), City Hall
at Reset from records; harness ops `maptagshells`, `maptagch`, `maptagch-in`.

## Left
1. Run `clouded-maptag-1205b`; if `maptagpos` differs, `GetMapTagInfo` gave no box at mark time (then: mark later, e.g. first
   live tick, before any page-out).
2. Re-cloud keeps the tag: add the steps once gaps/f2-recloud-desim-1205 is in.
3. Fold `sMt` into the §58.3 identity catalogue (`kCustom` entry `maptag`) at the identity merge.
4. Ledger ids at merge for the §62.4 / §62.7 / §62.8 candidates (docs/51).

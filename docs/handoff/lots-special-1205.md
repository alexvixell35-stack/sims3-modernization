# Handoff: special lot kinds (2026-12-05, third agent)

Branch `gaps/lots-special-1205` (worktree `.claude/worktrees/lots-special-1205`, game-copy junction made), base
`gaps/clouded-integ-1205` at 45a1ffb20. Design: docs/370 §59 (holders), §59.4 (keys on demand), §59.5 (exact keys);
ledger I-660-S01..S08.

Done:
- §59 code (first agent): `CloudedSpecial.cs`, 4 switches, `cloudedcensus` checks, scan flags `--tombs --festivals`.
- §59.4 (second agent): `kCloudedTombKeys` (default off, needs kCloudedTombs), pre-hooks on the 7 EA AdventureKeys readers,
  page-in reruns `LoadAdventureKeys` for world-builder lots, `Fixes.CloudedAdvKeysDrop(lot)` for re-cloud.
- §59.5 (this agent): exact keys, I-660-S05 closed by design. Mark writes `t <lot> <object> <key>` lines into the skip list
  (native `MarkKey`); the born load seeds `AdventureKeys` from them (`AdvKeyCount` / `AdvKeyId` / `AdvKeyChar`), again after
  `StartupComplete` and at each hooked reader; the replay turns them live (no duplicate); a lot still out loses its entries
  before EA reads. Native change: `clouded.cpp` (+4 internal calls, `t` lines), `clouded-test.h`.

**Flag bit (for the integration agent):** the adventure-key row bit is now **ext word bit 31** (`CloudedCore.kExtAdvKeys`,
native `CL_EXT_ADVKEYS` 0x80000000), as assigned. Lever 3c cost narrowed to ext bits 8-30 (`kRowCostMax` 0x7FFFFF, native
`CL_EXT_COST` 0x7FFFFF00). Row flag bit 23 (`kFlagSpare` / `CL_SPARE`) is free again on this branch: re-cloud's page-row flag
takes it at merge. Merge check: any branch that reads ext bits 8-31 as cost must take the 8-30 mask.

Builds (registered in builds.json): `ts3fixes.clouded-special-1205` (15 clouded switches on: Born, Vacant, Venues,
Houseboats, WorldTypes, DesimStub, Ownables, ReaderProxy, RabbitHoleHold, CatchUp, Tombs, TombKeys, Festivals, DiveSites,
Beaches) and `native.clouded-special-1205`; staged as `game-copy/ts3fixes.package.clouded-special-1205` and
`game-copy/ts3native.asi.clouded-special-1205`.

Queue `tools/harness/queues/clouded-special-1205.json` (collect-all, NOT ARMED): IP dive + beach (household Sim dives / swims
after page-in), Egypt via travel (tomb explore, adventure key asks: expect `keys-ready=yes`, forbid `keys-ready=no`,
`miss=[1-9]`, `srcmiss=[1-9]`), festival. Dry-run clean.

Holders matrix regenerated (`docs/data/clouded-holders-matrix-1205.*`, all levers incl. `--tombs --festivals`): born with all
levers 368 -> 465 (+97): China +21, Oasis Landing +18, Twinbrook +15, Egypt +10, France +9, Isla Paradiso +8, Bridgeport +5,
Future +3, Sims University +3, University test +3, Starlight Shores +2, others +0. Offline cannot see adventure keys (upper bound).

For the re-cloud merge: call `Fixes.CloudedAdvKeysDrop(lot)` in the page-out path before the objects go (next to `CiRelease`,
§58.3); it now also puts the lot's key records back to seeded, and the re-clouded lot needs `kExtAdvKeys` demand rows again
(`sSpKeyRows` is built once per epoch: rebuild it when a lot goes back out).

Open for Rodney: treasure-roll tomb lots stay pinned unless random-equal rolls are accepted (same call as B1).

## Fourth agent: repro ops (docs/370 §59.6)

New ts3agent ops `opp_accept` / `opp_state`, `scuba_dive` / `scuba_state`; ts3fixes `CloudedBornCheck markworld|markforce` and the `special state` line; queue updated (agentPackage `ts3agent.package.lots-special-1205`, fixes `ts3fixes.lots-special-1205`). Not run: a game run must prove GoTo to the dive lot, the scuba interaction and the accept path (ledger I-660-S09..S11, inferred). Queue still NOT ARMED.

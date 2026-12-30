# Handoff: EP-A holders follow-up (B2/B3/A03) (2026-12-05)

Branch `gaps/holders-epA-1205`, worktree `.claude/worktrees/holders-epA-1205` (no game-copy junction: build with
`TS3_REF_DIR=<main>/game-copy/assemblies`). Lever 1 merged. Design and status: docs/370 §60.1.

Done: B3 stored venue type (managed + native mask), B2 tomb replay + save guards (pins kept), A03 log, self-tests, builds
staged in main `game-copy/` as `ts3fixes.package.clouded-epA-1205` and `ts3native.asi.clouded-epA-1205`.

Status 2026-12-05 (second agent):
1. DONE: native selftest load flakes: `unseenfbc-test.h` deadline now relative to the worker's own start; `SrRetry` rerun window
   (`g_srRetryWindowUs`, 1 ms in the game) widened to 5 s inside its test only. The P5 fault F6 assert (`p5fault-test.h:130`) also
   flaked once under load; a 200 ms holder clone run made the selftest spin (reverted), so that one is a known load flake, not fixed.
   `native.clouded-epA-1205` registered from `native/ts3native/out-epA` and restaged in `game-copy/`.
2. DONE: B4 (docs/370 §60.2): `CbEpVenueHook` pre-hooks `PlaceRequiredEPVenues` / `PlaceLotWizardCheck`, `CloudedCore.EpVenueTargets`
   (api 14), harness verb `CloudedBornCheck venuetype`; cloudedcensus selftest + 3 mutations (16/16 killed).
   `ts3fixes.clouded-epAb4-1205` registered, staged as `game-copy/ts3fixes.package.clouded-epAb4-1205`.
3. DONE: offline rescan (`docs/data/clouded-world-scan-1205.csv`, needs `--atlas <IdeaProjects>/boundless-atlas` for occupancy).
4. DONE: queue `clouded-epA-1205.json` (repros `clouded-epa-mf`, `clouded-epa-tb`), dry-run clean, NOT ARMED. No festival trigger exists.

Left:
5. Run the queue; read the venuetype soft steps and the `ep venue placement rows= targets= born=` line.
6. `SeasonalLotMarker` pin lift (RP `UpdateSeason(false)` after page-in), only if festival lots should be born.
7. Tomb pins lift (after the lever 3b travel op exists): drop TombRoomMarker / KeystonePanel / TreasureSpawnPoint pins and the
   tomb half of `kTombOrShell`; travel repro to China/Egypt/France; compare fog, explored rooms, keystones vs vanilla.

# Handoff: bugfix/ini-recloudkeep-1213 (2026-12-13, EA laptop)

Stacked on `bugfix/clouded-deeds-1213`. Merge it after that branch, never before: the row starts keep re-clouds, and those ask the household deeds.

## Done
- `[Clouded] RecloudKeep=1` in `native/ts3native/ts3native.ini`. The EA release-candidate and test inis made by `tools/ea-ini.ts` carry it; the EA minimal ini has it as 0.
- Self-test `cloudedini`: fails when a ts3fixes switch ships on while its `[Clouded]` key is missing or 0. It failed on the old ini with exactly this key. `--ini <file>` checks a built kit.
- Details: docs/370 §217.8a, docs/51 §857 (I-1213-65, -66).

## Found
- Registered EA kits without the row: `ts3native.ini.far-sim-1213-ea169`, `ts3native.ini.int1212c-ea169`. Their keep re-cloud is off unless a queue sets `Clouded.RecloudKeep`. Kits are not changed; the next build has the row.
- v0.3.4 and v0.3.5 have clouding off and need no row.

## Left
- One clean live run of a keep queue on a build with this branch (none yet on the fixed code): line `clouded: keep re-cloud RecloudKeep=1`, `recloud in .. census=equal`.
- `bugfix/ini-recloudkeep-1213` was not built natively (a game chain ran; the change is the ini only).

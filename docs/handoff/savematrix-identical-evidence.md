# save matrix `identical` FAIL, third fold (bp-savematrix-third-fold, 2026-12-24)

- Verified: only `06b981ed` (OBJS, the world's script state) in the `.nhd` differed between off save 3 and on save 1. The release-mode arms differ only in `routeasync` and `discourage`. Control pair and per-fix (each switch alone, off saves around) were identical. The saves were deleted, so bytes and records are unknown.
- Inferred: a one-time change of script state between the two saves, not caused by the switches. Data loss is not shown and not ruled out. `bp-savematrix-v036rc4b-steam` had `identical: FAIL` too (resource unknown); rc5 passed.
- Next: run `tools/harness/queues/save-matrix-third-fold-rerun1-1224.json` from this branch. On a FAIL the line `identical evidence` says whether the closing off save matches the on save, and the saves are kept in `probe-out/save-matrix/kept/<t>`. Diff: `DETAIL=1 TS3_USER=<that dir> node tools/harness/save-diff.ts <off> <on>`, then name the OBJS classes with `save-sources.ts`.
- Do not release the fold on a clean rerun alone: three PASSes do not explain the FAIL.

## Cause found (12-24, rerun1 FAIL 3 of 3; replaces "Inferred" and "Next" above)
- Verified from the kept saves (copies in `%USERPROFILE%/ts3-evidence/savematrix-1224`): off save before -> on save loses 10 OBJS records (-191 bytes), same in all three runs: 2 `RoutingComponent+RouteActionsFinishedDelegate`, 2 strings `<SlAdd>`, the `Sim+ExitReasonsAddedCallback` entries and their arrays. The closing off save (switches off) equals the on save in OBJS. So not the switches.
- Verified in code: `<SlAdd>` is `SimGoneLoad.SlAdd` in ts3agent. Queue key `agentArm: sim_gone_load` hangs these delegates on the household Sims and `SlFinish` removes them 60 s after the load; a save in between writes them.
- Harness only: players have no ts3agent; no switch and no shipped code involved. Test saves made inside the window carry agent delegates.
- Inferred: rc4b failed for the same reason and rc5 passed by timing.
- Fix: save-matrix.ts waits for `sim_gone_load_done` before the first case. No rebuild. Rerun: `tools/harness/queues/save-matrix-third-fold-rerun2-1224.json` (not run).
- Build `thirdfold1223t-steam167` was recorded from 562e187ba3, not 8f12100049; no native/ or mods/ difference between the two.


# Handoff: MovieSetPiece slot miss (branch `bugfix/movieset-slot-1212` off `merge/integration-1212`)

Cause not proven; docs/370 220.5a has the evidence. Only the diagnostic is written. Stopped at the context cap.

Open, in order:
1. Compile ts3fixes (NOT compiled yet), run the cloudedcensus selftest, PLAN.md line, gate-check.
2. Register with `--lineage movieset-slot-1212 --no-repin`.
3. Write and dry-run a queue with bp-fargate-closed on that build, plus the repro fix from `bugfix/tpgate-unloading-retry-1212`. Not armed.
4. Read `:has=` in the `movieset-unpaired` line, then fix.

## Update 2026-12-12 (build + proof queue)
Done: ts3fixes compiled from f5134468c (merge of bugfix/tpgate-unloading-retry-1212), cloudedcensus selftest green, set `movieset-slot-1212` registered (`--lineage movieset-slot-1212 --no-repin`; asi 99620e42, ini d160b148, ts3fixes a7d2f16d, ts3agent 51106273; game-copy files `*.movieset-slot-1212`). Queue `tools/harness/queues/clouded-movieset-slot-1212.json` (bp-fargate-closed, ~13 min), dry-run rc 0, test-audit only the known wait-progress P line (same as the rerun2 source queue). NOT armed. Live queues and backlog hashed before/after: unchanged. No gate-check or PLAN/full selftest run here.
Next: arm the queue between jobs, read `:has=` in the `movieset-unpaired` line (job fails on the roundtrip-differs forbid while the cause is open; that is expected), then fix.

## Update 2026-12-13 (cause and fix, branch `bugfix/movieset-slot-relink-1213`)
The diag read `has=0x0`: slot empty. Cause, fix and what is not covered: docs/370 §220.5b. Built: `ts3fixes.package.movieset-slot-relink-1213`. Queue `clouded-movieset-slot-1212-rerun2-1213` uses the asi, ini and ts3agent of the save-paged-empty-1212 set, because 1212d has no build set yet; repin it when 1212d has one.
Save guard (`bugfix/save-paged-empty-1212`): by its source it does not refuse this lot, with or without this fix. The kept piece is a new object of the same class, and `Lost` takes it for the missing one; a deferred row adds it through `SgKeptPieces`. Not run in the game.
Open: run the queue, merge into 1212d (the guard branch also changes the `CbPageInMovieSetPaired(id, st);` call line and its check in `cloudedcensus/run.ts`: keep both).

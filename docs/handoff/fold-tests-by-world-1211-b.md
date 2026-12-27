# Handoff: fold tests by world, part 2 (2026-12-11)

Branch `feature/fold-tests-by-world-1211` (from dev/master 29b2eb344), worktree `fold-tests-1211`. Stopped at the context cap. Nothing has run in the game.

## Built
- `tools/harness/fold-queue.ts`: generator (world + switch-set groups, cap 8, shared born prefix, shared final save + reload, before/after numbers). `verify()` fails on a lost job, check or step. `--self-check --mutants`: 9 of 9 mutants killed, among them a lost check and a snapshot held over a load. Not yet recorded with `gate-check.ts --record-mutation`.
- `queue-rewind.ts`: `leavesWorld` (no rewind past a menu quit, load, travel or sweep), start plan `leave` (rewind, drop the snapshot, run the shared save + reload, new snapshot), a `sweepRewind` job may join a group.
- `queue.ts`: job keys `foldGroup`, `soloRepro`; `rewindAt: "Final"`; the snapshot is dropped before a job that leaves the world; a job that fails in a shared step runs again alone as `<id>-solo` and that run counts; two crashes in a row do not stop the queue inside a fold group.
- `snapshot-worlds.ts`: `commonIni`, `leaverLast`.
- Self-checks of fold-queue, snapshot-worlds, queue-rewind and queue.ts pass. No full selftest-all, no gate-check.

## Left
1. Trial on the 1208z queues. They, their repros and builds are not on dev/master, only on merge/1208z-1211 (c33a1bb4f). Worktree `fold-trial-1211` (local branch `feature/fold-trial-1211` at c33a1bb4f, clean): the cherry-pick of the code commit conflicts there and was aborted. Resolve by hand, then run `fold-queue.ts queues/*1208z.json --out queues/fold-trial-1211.json --repros-out repros.json`.
2. `fold-smoke-1211`: `--only sv-identity-keep-roundtrip,sv-venuetype,sv-farrhl1-holiday` style picks of one switch set (the F set differs from D, so check that the ids land in one group), 3-4 Sunset Valley jobs. Dry-run it, then write `probe-out/queue/backlog/27-fold-smoke.sh.hold` with the Write tool (pattern: 26-fargate-rerun.sh.hold).
3. `bugfix/desimsave-1211` moves while this was built: check its queue-rewind.ts for the same drop and keep one version at the merge.

## Known limits
- Jobs whose born repro has the `hold` step are a separate group: `hold` stops the background fill (CloudedBorn.cs sCbHold), so adding it to the others would change what they test. The design asked for one prefix per world; this gives up to two.
- Equal sweeps are not merged: merged checks would share one verdict.
- A FAIL line added after the main verdict does not trigger the solo rerun.
- `leave` after a rewind is untested in the game: the first smoke must prove it.

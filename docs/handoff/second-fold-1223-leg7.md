# Handoff: second fold, leg 7 (2026-12-23, NOT landed)

Earlier legs: `second-fold-1223.md`.

## Done
- `WARN side` 2e507ee581: nothing was lost. The first parent's `untouched` argument to `CloudedCarryCore.Redo` moved into `CloudedSaveBarrier.SbRunTwice` (`PageInCost(101)`, `if (!untouched) return r;`), pinned in `tools/selftest/cloudedcarry/run.ts`. Recorded in merge commit 2a2fe006e4.
- Merged duet/second-fold-mutants-1223 @69954a52d (sha checked on dev) without its mutation record files. Besides tests and records it has comment-only marker changes in `CloudedSaveBarrier.cs` and `savewrite.cpp`, a fixture line in `pre-gate.ts` and one LOCAL_ONLY line in `selftest-all.ts`. Its new `CloudedSaveBarrier.cs` markers replace the 4 stale ones. saveaudit selftest all PASS on the merge.
- `tools/publish-public.ts` equals HEAD. Its open journal was closed by a `gate-check.ts --run-mutants tools/harness/waitfor.ts` run (the run-mutants repair step).
- Set `second-fold-1223-steam167` (asi and ts3fixes rebuilt; ini and agent same bytes), `builds.ts check` 4/4.
- 58 queues of this worktree repinned (73ef25bbfc). `repin.ts --auto` itself refused on `.claude/worktrees/repairlostsim-on-1223` `repairlostsim-smoke-1223` (its repros are not in this fold; that is its own lane). 5 queues keep secfold1223e (other lineage or already started).

Mod source changed since 466ddb78bd: comments only (the two files above), but the blobs and the build changed, so a full selftest with TIMING is due on the new head.

## To land (only after the Ghidra run has finished and no game or chain is up)
1. Change `WAIVER_BRANCH` in `tools/harness/gate-check.ts` from `merge/clouding-fold-1221` to `merge/second-fold-1223` and commit. It moves the head, so do it first.
2. `node tools/selftest-trace.ts --stale`, then `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full`.
3. Mutation records: Duet's are the record files in commit 69954a52d. If the gate does not find them in the `records/mutation` store, place them in the main checkout's mutation record folder (the log guard refused that copy in this leg; it looks like a wrong refusal). Survivor "the world load clears the refusals" and the files leg 5 never mutated: check against the gate's mutation row.
4. One ts3-rule-reviewer on the final head (delta `git diff 7e2e531e86..HEAD`).
5. Waiver note on refs/notes/waivers as in dddd7d5c28: check=mutation, branch, sha = final head, who, date, reason. It covers only the mutation row of that one head.
6. Gate PASS, fast-forward master (keep the main checkout's uncommitted line in `docs/data/fix-ledger.jsonl`), push dev master and refs/notes, one PR #3 comment (check none is posted yet), then `agent-merge.cjs finish` per folded branch.

## Also open
- Triage catalog entries for the folded branches.
- `builds.ts add` prints regex-cases V for clouded-census-1204.
- EA 1.69 build.

No background run of this agent is left alive.

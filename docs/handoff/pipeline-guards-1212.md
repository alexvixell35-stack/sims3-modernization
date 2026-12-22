# Handoff: feature/pipeline-guards-1212 (2026-12-12, batch branch)

Batch (coordinator 12-12): this branch carries pipeline-guards + bugfix/audit-gaps-1212 (@2e5471b80) + bugfix/audit-gaps2-1212
(@efd01a6ac) + bugfix/repin-inline-1212 (@8b41aa923, in since d8b1882b0) + dev master 11db92593 (stamp carry). Merge to master
once, finish all four branches.

## Done (pushed to dev)
- db998a391 N3 as git notes (`gate-check noteGate`, refs/notes/gates; merger pushes it), rule 22 via `finding()` (lint-repro).
  Mutants: gate-check 9/9, lint-repro 1/1 (blobs before the merges: rerun).
- 4e merge of audit-gaps (3-way keep-both: gate-check rows F4/F5/F7 + checkAudit; selftest-all carry stampResult + partial
  stampFile; lint-repro rule 21 assert; docs/1015 F1 = §8, pipeline-guards = §9). New: `stampName`, a `--carry` run never
  replaces a fresh green full stamp of its tree (writes `<tree>.carried.json`).
- adebe2d3f merge of audit-gaps2 (PLAN, index, docs/1014, test-audit keep-both); wiring test got cases for judge.ts and split.ts.
- eedd114f8 killed-mutant-run safety: run-mutants journal + repair (`probe-out/mutation/inflight`), `mutantHashes` in records,
  gate-check row `mutant-left`.

## Master stamp 04:39Z (coordinator question)
d3dceafd8 stamp with 2 FAIL came from the daily experimental build (`probe-out/experimental/wt`, log
`probe-out/experimental/experimental.log`): FAIL `tools/harness/reap-watchers.ts`, `tools/harness/track.ts`, same pair in
every experimental run since 12-11. Both pass standalone in that worktree: machine-state dependent (live watchers / chains).

## Left (next agent)
1. audit-gaps open items (its handoff on this branch: docs/handoff/audit-gaps-1212.md): reap-watchers "foreign tail" fix
   unconfirmed in a full run; selftest-all self-check "--failed without a stamp" failure; lint-flake survivor assert.
2. `gate-check.ts --run-mutants` on every changed file with its final content: gate-check.ts, run-mutants.ts, selftest-all.ts,
   audit/lint-repro.ts, test-audit.ts, plus audit-gaps2's regex-freshness.ts, audit/judge.ts, audit/split.ts, apply-queue.ts
   (the last three have only internal MUTANTS lists, no `// mutant:` markers: add markers, keep the lists). Checks for audit
   modules: `--check "node <file> --self-check && node tools/harness/test-audit.ts --self-check"`.
3. ONE full `TS3_SELFTEST_PRIORITY=1 node tools/selftest-all.ts --timing`, `gate-check --branch feature/pipeline-guards-1212
   --base master --full-timing`; merge to dev master if no game job runs; `agent-merge.cjs finish` for pipeline-guards,
   audit-gaps, audit-gaps2, repin-inline; push master + `refs/notes/gates`; fast-forward the main checkout. Not public.
4. Note: the audit-gaps-1212 worktree had uncommitted mutant leftovers (gate-check.ts runChecks without checkAudit,
   reap-watchers.ts `killed: 0`) at 13:30 PHT: restore them before finish (`git -C <wt> checkout -- <files>`).

## Resolved 12-12 (finisher)
- audit-gaps worktree: clean at start (no mutant leftovers to restore).
- reap-watchers.ts + track.ts daily experimental FAIL: real cause is the scheduled task's PATH (Windows PATH only, no Git
  `usr\bin`: tail, sh, kill and bash's own sleep missing; reproduced with that PATH, both pass from Git Bash). selftest-all
  appends Git `usr\bin` to the checks' PATH (`addGitUsr`); track uses Git's kill/bash by absolute path and waits on files
  instead of fixed sleeps; reap-watchers' real-orphan check uses per-run tagged node orphans (no other reaper kills them) and
  now proves a foreign orphan survives our reap.
- selftest-all "--failed without a stamp": not a stale master ref. proctree.ts names reap-watchers.ts, so a branch that
  changes reap-watchers.ts picks proctree via `--changed`; the check compares with `selectChanged` now.
- `// mutant:` markers in judge.ts, split.ts, apply-queue.ts (+ fold-queue, queue-merge, waitfor); "gate moment audited"
  made single-line (its `\n` never matched a CRLF checkout). audit/types.ts: type-only change, no mutants possible.

## Mutant results 12-12 (`gate-check --run-mutants`, head 5f8161a34; audit modules with `--check "node <file> --self-check && node tools/harness/test-audit.ts --self-check"`, fold-queue/queue-merge with `--check "node tools/harness/apply-queue.ts --self-check"`)
- All killed, record written: agent-merge.cjs 1, builds 8, apply-queue 6, audit/env 7, history 21, hollow 10, judge 10,
  lint-flake 9, lint-machine 6, lint-repro 9, lint-save 6, lint-timing 6, lint-util 4, pins 8, proposals 5, queue-lint 4,
  regex-freshness 1, split 8, chain-resume 7, cleanup 1, fold-queue 2, night-plan 7, queue-merge 2, reap-watchers 2, repin 8,
  run-mutants 8, test-audit 7, verdict 8, waitfor 1, merge-driver 5 (31 records written in total incl. track).
- track.ts: 6 killed, 1 survived: almost surely "kill from PATH" (equivalent from Git Bash, where `kill` is on PATH; it only
  differs under the scheduled task's PATH). Either list it as equivalent in its record with that reason, or kill it with a
  self-check case that runs realTerm under a Windows-only PATH. Confirm the name in the record first.
- gate-check.ts and selftest-all.ts: the run printed NOTHING (no result line, no record): rerun each alone
  (`node tools/harness/gate-check.ts --run-mutants <file>`) and read the full output. Worktree was clean after the run.
- audit/types.ts: type-only change, no mutants possible.

## Open (next agent)
1. gate-check.ts + selftest-all.ts mutant runs (above); track.ts survivor.
2. ONE full `TS3_SELFTEST_PRIORITY=1 node tools/selftest-all.ts --timing` (not started), then `gate-check --branch
   feature/pipeline-guards-1212 --base master --full-timing`; merge to dev master if no game job runs; `agent-merge.cjs finish`
   for pipeline-guards, audit-gaps, audit-gaps2, repin-inline; push master + `refs/notes/gates`; ff the main checkout. Not public.

## Update 12-12 14:55 PHT (finisher 2)
- Mutant runs done, records written, all killed: gate-check 16/16, selftest-all 12/12 (survivor "failed names not added" killed: the --failed
  fixture now uses a check that --changed does not pick), track 7/7 (new assert: realTerm under a Windows-only PATH), fold-queue 3/3
  (restored "repros not appended"; apply-queue fixture now really folds: jobs use run.repro + born steps), apply-queue 6/6.
- Pushed to dev: c5dd3f5c1 and the fold-queue commit after it. No process of mine is alive.
- NOT started (coordinator: laptop restarts ~15-20 min, Windows Update; a run in flight would be lost): step 4. After the restart:
  ONE `TS3_SELFTEST_PRIORITY=1 node tools/selftest-all.ts --timing` (no external timeout), `gate-check --branch feature/pipeline-guards-1212
  --base master --full-timing`, merge to dev master only when `track.ts status` shows no game job (game tests start right after the restart:
  merge between jobs), `agent-merge.cjs finish` for pipeline-guards, audit-gaps, audit-gaps2, repin-inline, push master + refs/notes/gates,
  ff main checkout. Not public.

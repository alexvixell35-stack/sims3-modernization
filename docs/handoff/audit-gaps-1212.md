# Handoff bugfix/audit-gaps-1212 (docs/1014 must-fix 4-9), 2026-12-12

Worktree `.claude/worktrees/audit-gaps-1212`, pushed to dev. Source of the task: docs/1014-harness-verify.md §6 rows 4-9 and §3
(on branch docs/harness-verify-1212 @e0dd70661). Items 1-3 are on bugfix/audit-stoppers-1212 (budget, hook queue-live, flake
lines, PROMOTE_AT): avoid queue-lint budget, history.ts rule 34, lint-flake output, env.ts PROMOTE_AT; merge master before the stamp.

## Done (committed + pushed)
- #4 code: gate-check.ts full-timing gate needs `ran: true`; word-match "mutants" exemption removed; self-check covers both.
- #6: builds.ts `lineageOf` / `lineageFor`; `add` stamps or refuses a lineage for set builds; 216 current entries backfilled
  (one row per line); self-check asserts every set build since 2026-11-28 has one and rc-final-1211 supersedes rc-v034-1210.
- #7: env.ts `folderPin` + `Env.folder` (sha256 -> builds.json name, repo or main game-copy); pins.ts runs all pin rules on
  resolved folder pins, unknown sha = unregistered-pin. Fixture '7 folder pins' in test-audit.ts. Live: autonomy-idle.json
  now gets V unregistered-pin for game-copy/asi-v027 (old folders are not registered; expected, a risk for re-runs of old EA queues).

## Done by helper (committed)
- Helper added `// mutant:` markers + killing asserts to chain-resume.ts, night-plan.ts, track.ts, verdict.ts and runs
  `gate-check.ts --run-mutants` on each (diffs may be in the worktree). Check `git diff --stat` and rerun --run-mutants on any
  of the four whose final content has no ran:true record.

## Done 12-12 (second agent)
- #4 markers (8 modules + rule 21 assert), #5 (gate-check test-audit row, --at gate), #9 (wiring self-check, audit() dead markers);
  docs/1014 merged in (docs/harness-verify-1212) with §6 status, pre-mortem, static review; PLAN.md line; ledger row.
- master had nothing new (branch already contains 29b0de4a9); stoppers not in master yet.

## Left (next agent)
- lint-flake survivor "TIMEOUT not stripped": add assert flakes([S('1','1',['TIMEOUT tools/a.ts']), S('2','2',['FAIL tools/a.ts'])], same).length === 0 (still failing under another prefix), rerun its --run-mutants. Results so far: history 16/16, hollow 10/10, lint-machine 6/6, lint-repro 8/8, lint-save 6/6, lint-timing 6/6 killed; regex-freshness 1/1, pins 8/8, proposals 5/5, queue-lint 5/5, lint-util 4/4, gate-check 6/6, builds 8/8 killed. Survivors to kill then rerun: env.ts "folder pin sha not compared" (fixture with a builds.json row whose sha256 differs must not resolve), test-audit.ts "wiring skipped" (the self-check must prove wiring() ran, e.g. count it in the ok line and have the --check grep it, or drop that marker as covered by the audit() dead markers), lint-flake above.
- Mutant records: scratch runner mut.sh (gate-check --run-mutants on every changed file, checks: module self-check && test-audit
  --self-check; test-audit.ts adds gate-check --self-check) was running in background at handoff; rerun it if records are missing:
  for each changed non-doc file check probe-out/mutation/<git hash-object>.json has ran: true, else
  `node tools/harness/gate-check.ts --run-mutants <file> --check "node <file> --self-check && node tools/harness/test-audit.ts --self-check"`
  (env/pins/proposals/queue-lint: test-audit only; lint-util: its own; gate-check.ts, builds.ts: default).
- Then: full `TS3_SELFTEST_PRIORITY=1 node tools/selftest-all.ts --timing`, `gate-check --branch bugfix/audit-gaps-1212 --base master
  --full-timing`, merge to dev master if no game job runs, `node tools/agent-merge.cjs finish bugfix/audit-gaps-1212`, push,
  fast-forward the main checkout. Not item 8 / speed tools (audit-gaps2-1212).

## Pre-mortem
- Folder-pin unregistered V can refuse re-runs of old EA/perf queues that pin unregistered folders (register them or repin).
- Backfilled lane lineages are coarse (`clouded-p2b` etc. one build each): harmless, no supersede.

## Static review
- Not done yet for this branch; next agent reviews the diff against docs/1014 §6 before the gate.

## Stopped 12-12 (coordinator: master keeps moving; pipeline-guards folds audit-gaps + audit-gaps2 + pipeline-guards in one batch)
- Branch tip includes master up to 3129dbcfd (stamp-carry, docs/1015) merged at 070747d88; survivors all killed (lint-flake, env, test-audit, history, queue-lint).
- Needs fresh mutation records after the merge (content changed): gate-check.ts, reap-watchers.ts (new markers), selftest-all.ts; then one full `--timing` run and the gate.
- OPEN: reap-watchers.ts self-check "foreign tail ignored" failed twice in full runs; fix (foreign tail from the same snapshot as the orphans) passes alone but is NOT confirmed in a full run.
- OPEN: selftest-all.ts self-check "--failed without a stamp runs --changed only" fails (proctree.ts counted as changed). Theory, unverified: stale local `master` ref in the worktree; recheck after the merge/ff of master. queue-wiring-selftest timeout raised 180 -> 420 s (141 s alone on master).
- Run logs: scratchpad st2..st5.log (2nd run was 541 PASS 0 FAIL before the merge).

# Handoff: merge/harness-batch-1212 (2026-12-12, harness tooling only, no game run)

Base master 0b536f7ba (still the base at 10:20Z). Merged 3-way: compile-timeout-repin-only-1212, pipeline-gaps2-1212, public-strip-(held-back tool)-1212,
repin-fixes-variant-1212 (17ac416ee), plus mutant-repair-live-owner-1212.

## State: not merged. One full run was red, its cause is fixed here, a new full run is needed
- Full `--timing` run on 0183a78e5 (10:10Z to 10:18Z, no game, no mutants): 546 PASS, 1 FAIL, `tools/harness/waitfor.ts`. Gate on 0183a78e5 with full timing:
  every row passes except `selftest` (that FAIL). `mutant-left` passed.
- Cause [verified]: the self-check read the child's registry entry once, 1.5 s after the spawn. With an artificial 2.5 s slow node start the old check fails with
  the same message ("registry entry while waiting"); the fixed one (polls for the entry) passes with and without the slow start.
- Not done: the mutation record for the changed `tools/harness/waitfor.ts` (gate row `mutation`).

## Landing (C = main checkout, W = this worktree; about 25 min in a pause)
```
node tools/harness/hold.ts on "land harness batch"        # in C, then wait-job-end
node tools/harness/run-mutants.ts tools/harness/waitfor.ts       # in W, clean tree; may run before the hold
TS3_SELFTEST_PRIORITY=1 node tools/selftest-all.ts --timing                                  # in W, took 8.5 min
node tools/harness/gate-check.ts --branch merge/harness-batch-1212 --base master --full-timing   # in W, took 2 min; no run-mutants.ts alive
git -C <C> merge --no-ff merge/harness-batch-1212         # only on gate exit 0; message ends with "Assisted with AI"
git push dev master refs/notes/gates                      # with the token helper
node tools/agent-merge.cjs finish <branch>                # in C, once per branch: the five inputs, then this one
node tools/harness/hold.ts off                            # in C, also when a step fails
```
The merge touches none of the uncommitted files in C (docs/ai-usage.md, docs/data/change-ledger/2026-12.jsonl, docs/data/registry-reservations.json); keep them.
The watchdog tick ignores the hold file: during the pause rename the armed backlog scripts to `.sh.hold`, and back at the end.

## Also open from the pause of 2026-12-12 10:05Z
- Proof block (`proof-block-1212`, 0fe09ad02): full selftest and gate-check not started; `25-proof-block-1212.sh.hold` stays held until its gate passes.
- Scheduled task "TS3 Experimental Release" is DISABLED since 10:11Z by Rodney's decision (its hourly run publishes the public sync). It stays disabled until he
  has checked the public sync and says so. Enable again: `Enable-ScheduledTask -TaskName 'TS3 Experimental Release'`.
- Held on the audit result: 23-hbdock-live-rerun1, 24-hb-sailing-live, 26-desimsave-fix (reasons in `backlog/HELD-FOR-HARNESS-1212.txt`).

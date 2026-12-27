# Handoff: managed waits (feature/managed-waits-1212)

Done (pushed to dev): `tools/harness/waitfor.ts` (9 kinds, registry probe-out/waits/, owner/deadline exit, list, reap), idle-watchdog
tick runs `waitfor.ts reap`, night-plan.ts `nogame` migrated (self-check asserts), AGENTS.md "Managed waits only", skills
ts3-night-run + ts3-track, docs/1009, PLAN, fix ledger. Self-check ok (~36 s, SLOW). Mutants 15 killed, 0 survived. selftest-all lane run on 3dd202a7d: 481 PASS, 0 FAIL, 5 SKIP (stamp is for that tree; this handoff commit changes it: rerun full for the gate).

Left:
- Gate: full lane `node tools/selftest-all.ts` on the head for the stamp (not `--changed`), then
  `node tools/harness/gate-check.ts --branch feature/managed-waits-1212 --base master --json`; record mutants with
  `gate-check.ts --record-mutation tools/harness/waitfor.ts --killed <N>` (`node tools/harness/waitfor.ts --mutants`, 15 mutants).
- Merge to dev master between game runs only (harness change); fast-forward main checkout only if just untracked +
  docs/data/registry-reservations.json differ.
- Skipped: PreToolUse hook refusing sleep loops (hook config: needs Rodney's own OK).
- Backlog scripts still looping (hand-written, not in git, not edited): probe-out/queue/backlog/26-fold-smoke.sh (armed) and
  held 26-desimsave-fix, 26-fargate-rerun, 28-direct-sim-save, 29-hb-sailing-live, 29-x3rest, 30-careers-settle-rerun2,
  31-stairnear-rerun1, 33-carrysave-1211, 34-rabbithole, 35-cloud-venues-rerun, 36-liveness, 37-reserve-ids, 38-deferred-catchup,
  39-nraas-compat, 40-sweep-b-1208z, 41-1208z-regex, 42-clouding-apex, 43-clouded-query (*.sh.hold). Swap `nogame` /
  `while busy; do sleep 60` / `chain.ts status ... sleep 60` for `waitfor.ts no-proc TS3W.exe --image`, `waitfor.ts chain-end <c>`.

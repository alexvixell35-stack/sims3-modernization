# Handoff: chain-resume-1212 (docs/1011 package 9, rule 75)
Branch `feature/chain-resume-1212` (from dev master a90b5ffba). Harness tooling only, no game run. Design + static review + pre-mortem: docs/409 last section.

## Done
- `tools/harness/chain-resume.ts` (new): read-only restart guard (reg query RebootRequired / RebootPending, UX ActiveHoursStart/End; warns, never holds, no Windows setting changed), dead-chain verdict (`whyNot`, `deadChains`), `prepare` (interrupted queue back to wait, `--from <job>` from the stale job-running marker), `markStopped` / `stopState`, `status` CLI.
- `chain.ts`: `resume <name> [--queued]`, `runChain` skips done queues, `resumed:` summary line, guard at start/resume, `launch()` factored out of start.
- `idle-watchdog.ts`: each tick queues `backlog/00-resume-<name>.sh` for an eligible dead chain (max 1 per 24 h, state < 18 h old, not superseded); a backlog start appends the restart warning.
- `track.ts stop|switch`: marks killed chain.ts chains `stopped` (never auto-resumed).
- PLAN.md, docs/index.md, fix ledger line.

## Check results
- Own self-checks PASS: chain-resume.ts, chain.ts, idle-watchdog.ts, track.ts (run directly).
- `selftest-all --only` (lane run): chain.ts PASS; the other three are unlisted = TIMING and were deferred. The `--timing` run waited on another lane's lock and was stopped at the coordinator's request. Open: the combine agent's full stamp.
- Real data (read-only `chain-resume.ts status` 12-12): restart pending on this machine (active hours 06-00); both dead 1208z chains read "superseded", so nothing auto-resumes at merge.

## Mutants (recorded with gate-check --record-mutation)
21 real mutants: chain-resume.ts 16 killed + 1 equivalent (the `\s*$` anchor on the REG_DWORD line), chain.ts 1/1, idle-watchdog.ts 2/2 (run before a comment-only header edit; record is for the current blob), track.ts 1/1.

## Open
- Decision for Rodney: hold instead of warn when a restart is pending outside active hours.
- gate-check not run (the combine agent runs it).

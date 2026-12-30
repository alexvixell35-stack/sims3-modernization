# Handoff: gate-check single instance per branch (2026-12-17)

Branch `bugfix/gate-single-instance-1217` (not merged: gates run on the old code).

Survey 12-17 18:30 PHT: gate-check roots were started again for one branch (rc1219-recloud-census x3, rc1219-pagein-recloud x2), each its own bash parent, each queueing its own dry-runs on the heavy slots. selftest-all had no same-worktree duplicates (queued runs were three different worktrees), so it is unchanged. gate-check already ends its worker trees via proctree (`track`, `guardExit(releaseAll)`, `killTree` on timeout); no orphan child was found, the dead-parent `timeout.exe` chains are wrappers of live queued selftest runs.

## Change
- `tools/selftest-lock.ts` `claimSingle(dir, name, opts)`: file `<shared>/single/<name>.json` {pid,start,cmd}, created with `wx`; live holder = pid alive and start younger than maxAgeMs (pid reuse bound); dead, too old or unreadable holder is taken over; released by `releaseAll` (exit handler). Self-check cases + two `// mutant:` lines.
- `tools/harness/gate-check.ts` main: after arg parsing and before any work, `claimSingle(sharedDir(root), 'gate-check-<branch>', maxAge = max-hours + 1 h)`; refused start prints holder pid, start and command line to stderr and exits 4.

## Open
- The refusal message names the holder's command line, not a log path (gate-check does not know where its stdout goes).
- `--no-stamp` runs are refused too while a stamping run of the branch lives (intended).
- Merge after the running gates finish; then `selftest-all.ts --carry`.

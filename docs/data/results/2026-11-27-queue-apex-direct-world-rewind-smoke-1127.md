# Queue apex-direct-world-rewind-smoke-1127 2026-11-27

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/apex-direct-world-rewind-smoke-1127-2026-11-27.jsonl`.

## 2026-11-27T02:44 UTC, build 41150d25d, jobs sv-direct-world

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-direct-world | 02:44 (10:44) | 4.7 | PASS | PASS: profile 2 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->1, owspread_types_run 0->20, stuckcheckasync_queued 0->74, stuckcheckasync_run 0->74, etspread_passes 0->1, stuckcheck_noplan 0->69, stuckcheck_notstuck 0->4, stuckcheck_rearmed 0->1<br>PASS: repro events fired | 0 | 1749/1573.2/1744.1 -> 1798.4/1694.8/1679.9 | - | timing: invalid (job VOID: runInvalid: noisy machine (other CPU 21.2% >= 10%); noise high); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b); noise: high (other apps 53.7% of game CPUs, NOT comparable (load or clock)); others on game CPUs 53.7% [cut: full row in the jsonl]<br>sim ms/s 135.3; p99 81 ms, p99.9 143, max 363, >=300 1, >=1000 0 (0.7 min) |

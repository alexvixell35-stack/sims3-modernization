# Queue master-smoke-m1123 2026-11-23

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/master-smoke-m1123-2026-11-23.jsonl`.

## 2026-11-23T07:05 UTC, build cd3070f8a, jobs bp-m1123-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## 2026-11-23T07:11 UTC, build cd3070f8a, jobs bp-m1123-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## 2026-11-23T07:26 UTC, build cd3070f8a, jobs bp-m1123-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-m1123-smoke | 07:26 (15:26) | 7.4 | PASS | PASS: profile 5 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->2, owspread_types_run 0->40, stuckcheckasync_queued 0->107, stuckcheckasync_run 0->106, etspread_passes 0->1, stuckcheck_noplan 0->76, stuckcheck_notstuck 0->9, stuckcheck_rearmed 0->16, stuckcheck_reset 0->5<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 1887.6/1709.2/1452.2 -> 2118.5/1811.5/1293.6 | - | timing: invalid (job VOID: runInvalid: noisy machine (other CPU 11.7% >= 10%); noise high); build: asi caf11528c2fb ts3native.asi.m1123 ts3native 0.36.299-m1123 (log ok); ts3fixes tuning a87ca5e8fee9 ts3fixes.package.m1123 (expected game-copy/ts3fixes.package.m1123); noise: high (other apps 36.0% of game CPUs, NOT comparable (load or clock)); others on game CPUs 36.0% [cut: full row in the jsonl]<br>sim ms/s 156.2; p99 88 ms, p99.9 151, max 293, >=300 0, >=1000 0 (3.9 min) |

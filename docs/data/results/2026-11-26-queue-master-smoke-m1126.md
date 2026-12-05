# Queue master-smoke-m1126 2026-11-26

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/master-smoke-m1126-2026-11-26.jsonl`.

## 2026-11-26T09:45 UTC, build ee3984dac, jobs bp-m1126-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-m1126-smoke | 09:45 (17:45) | 8.8 | PASS | PASS: profile 5 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->1, owspread_types_run 0->20, stuckcheckasync_queued 0->72, stuckcheckasync_run 0->72, etspread_passes 0->1, stuckcheck_noplan 0->64, stuckcheck_notstuck 0->7, stuckcheck_rearmed 0->1<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 1803.3/1709.3/1681.2 -> 2043.2/1740.5/1485.7 | - | timing: invalid (job VOID: runInvalid: noisy machine (other CPU 22.0% >= 10%); noise high); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b); noise: high (other apps 77.2% of game CPUs, NOT comparable (load or clock)); others on game CPUs 77.2% [cut: full row in the jsonl]<br>sim ms/s 160.1; p99 128 ms, p99.9 236, max 625, >=300 1, >=1000 0 (2.7 min) |

# Queue master-smoke-m1124c 2026-11-24

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/master-smoke-m1124c-2026-11-24.jsonl`.

## 2026-11-24T13:57 UTC, build 72c23a034, jobs bp-m1124c-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-m1124c-smoke | 13:57 (21:57) | 7.3 | PASS | PASS: profile 5 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->2, owspread_types_run 0->40, stuckcheckasync_queued 0->136, stuckcheckasync_run 0->135, etspread_passes 0->1, stuckcheck_noplan 0->108, stuckcheck_notstuck 0->21, stuckcheck_rearmed 0->14, stuckcheck_reset 0->2<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 1778.7/1678.6/1818.1 -> 2032/1940.6/1548.3 | - | timing: invalid (noise high); build: asi d03869b4f9bf ts3native.asi.m1124b/ts3native.asi.m1124c ts3native 0.36.303-m1124b (log ok); ts3fixes tuning b7018ac0bf65 ts3fixes.package.m1124b/ts3fixes.package.eam1124b/ts3fixes.package.m1124c (expected game-copy/ts3fixes.package.m1124c); noise: high (other apps 22.5% of game CPUs); others on game CPUs 22.5%; clock avg/min 4089/3935 MHz [cut: full row in the jsonl]<br>sim ms/s 152.2; p99 65 ms, p99.9 131, max 229, >=300 0, >=1000 0 (2.7 min) |

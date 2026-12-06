# Queue master-smoke-m1124d 2026-11-24

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/master-smoke-m1124d-2026-11-24.jsonl`.

## 2026-11-24T18:13 UTC, build 35e5dc1c8, jobs bp-m1124d-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-m1124d-smoke | 18:13 (02:13) | 7.5 | PASS | PASS: profile 5 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->2, owspread_types_run 0->40, stuckcheckasync_queued 0->145, stuckcheckasync_run 0->145, etspread_passes 0->1, stuckcheck_noplan 0->114, stuckcheck_notstuck 0->12, stuckcheck_rearmed 0->20, stuckcheck_reset 0->4<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 1774/1670.8/1827.3 -> 2067.3/1972.5/1548.1 | - | timing: invalid (noise medium); build: asi 6c0a0087d744 ts3native.asi.m1124d ts3native 0.36.305-m1124d (log ok); ts3fixes tuning b7018ac0bf65 ts3fixes.package.m1124b/ts3fixes.package.eam1124b/ts3fixes.package.m1124c/ts3fixes.package.m1124d (expected game-copy/ts3fixes.package.m1124d); noise: medium (other apps 20.8% of game CPUs); others on game CPUs 20.8%; clock avg/min 4090/3904 MHz [cut: full row in the jsonl]<br>sim ms/s 150.9; p99 73 ms, p99.9 134, max 386, >=300 1, >=1000 0 (2.9 min) |

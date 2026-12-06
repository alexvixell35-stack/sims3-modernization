# Queue master-smoke-m1124 2026-11-24

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/master-smoke-m1124-2026-11-24.jsonl`.

## 2026-11-24T06:13 UTC, build 0c9df0027, jobs bp-m1124-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-m1124-smoke | 06:13 (14:13) | 7.2 | PASS | PASS: profile 5 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->2, owspread_types_run 0->40, stuckcheckasync_queued 0->145, stuckcheckasync_run 0->145, etspread_passes 0->1, stuckcheck_noplan 0->125, stuckcheck_notstuck 0->9, stuckcheck_rearmed 0->12, stuckcheck_reset 0->3<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 1775.7/1671.3/1830.7 -> 1962.7/1870.2/1506.5 | - | timing: invalid (noise medium); build: asi b7254e450ed8 ts3native.asi.m1124 ts3native 0.36.301-m1124 (log ok); ts3fixes tuning 18acd2d09bbb ts3fixes.package.m1124 (expected game-copy/ts3fixes.package.m1124); noise: medium (other apps 15.3% of game CPUs); others on game CPUs 15.3%; clock avg/min 4076/3925 MHz; [est 10 min] [natural play, no cheats] master set m1123 smoke, Baseline-BP-Spring [cut: full row in the jsonl]<br>sim ms/s 153.4; p99 56 ms, p99.9 111, max 188, >=300 0, >=1000 0 (2.6 min) |

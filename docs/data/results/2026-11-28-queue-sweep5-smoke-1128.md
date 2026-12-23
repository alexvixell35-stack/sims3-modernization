# Queue sweep5-smoke-1128 2026-11-28

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/sweep5-smoke-1128-2026-11-28.jsonl`.

## 2026-11-28T14:47 UTC, build 449de1a3c, jobs sv-sweep5-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-sweep5-smoke | 14:47 (22:47) | 17.8 | PASS | PASS: profile 15 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->7, owspread_types_run 0->140, stuckcheckasync_queued 0->751, stuckcheckasync_run 0->751, etspread_passes 0->1, stuckcheck_noplan 0->351, stuckcheck_notstuck 0->208, stuckcheck_rearmed 0->116, stuckcheck_reset 0->8<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 1781.6/1604.3/1729 -> 1857/1754.4/1649 | - | timing: invalid (job VOID: runInvalid: noisy machine (others 30.2% of game CPUs); noise high); build: asi d5f84cae161e ts3native.asi.sweep5-1128 ts3native 0.36.308-sweep5 (log ok); ts3fixes tuning 3d28bb570e90 ts3fixes.package.sweep5-1128 (expected game-copy/ts3fixes.package.sweep5-1128); noise: high (other apps 33.0% of game CPUs, NOT comparable (load or clock)); others on game CPUs 33.0% [cut: full row in the jsonl]<br>sim ms/s 121.1; p99 63 ms, p99.9 117, max 359, >=300 1, >=1000 0 (9.7 min) |

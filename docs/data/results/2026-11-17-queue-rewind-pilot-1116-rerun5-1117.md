# Queue rewind-pilot-1116-rerun5-1117 2026-11-17

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/rewind-pilot-1116-rerun5-1117-2026-11-17.jsonl`.

## 2026-11-17T06:08 UTC, build c9f288734, jobs bp-rewind-pilot-a, bp-rewind-pilot-b, bp-rewind-pilot-c

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-rewind-pilot-a | 06:08 (14:08) | 13.2 | PASS | PASS: profile 5 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->1, owspread_types_run 0->20, stuckcheckasync_queued 0->39, stuckcheckasync_run 0->39, etspread_passes 0->1, stuckcheck_noplan 0->23, stuckcheck_notstuck 0->5, stuckcheck_rearmed 0->9, stuckcheck_reset 0->2<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 1739.3/1664.4/1678.7 -> 1831.3/1773.5/1669.9 | - | timing: invalid (job VOID: runInvalid: noisy machine (other CPU 39.9% >= 10%); noise high; heavy tool samplers); build: asi 2b633b6935a7 ts3native.asi.rwud1116 ts3native 0.36.268-rwud1116 (log ok); ts3fixes tuning c64820e723fc ts3fixes.package.master-1116b/ts3fixes.package.master-1116c (expected game-copy/ts3fixes.package.master-1116c); start: fresh (211 s); snapshot taken (181241 ms); noise: high<br>sim ms/s 147.1; p99 86 ms, p99.9 159, max 231, >=300 0, >=1000 0 (0.6 min) |

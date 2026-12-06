# Queue timing-wave2-ab-1203-smoke 2026-12-03

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/timing-wave2-ab-1203-smoke-2026-12-03.jsonl`.

## 2026-12-03T17:12 UTC, build de218d259, jobs bp-w2-bundle-ab-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-w2-bundle-ab-smoke | 17:12 (01:12) | 12.3 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->5, owspread_types_run 0->100, stuckcheckasync_queued 0->348, stuckcheckasync_run 0->348, etspread_passes 0->1, stuckcheck_noplan 0->210, stuckcheck_notstuck 0->77, stuckcheck_rearmed 0->56, stuckcheck_reset 0->15<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1777.4/1678.2/1820.6 -> 2015.8/1935.6/1636.3 | - | timing: invalid (A/B iterations unknown); build: asi 38fb0c3caa37 ts3native.asi.m1203m/ts3native.asi.m1203n ts3native 0.36.311-m1203m (log ok); ts3fixes tuning 4e11f75f6e70 ts3fixes.package.m1203n (expected game-copy/ts3fixes.package.m1203n); noise: low; others on game CPUs 0.6% (apps; incl. kernel 8.0%); clock avg/min 4159/4123 MHz [cut: full row in the jsonl] |

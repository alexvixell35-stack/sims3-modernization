# Queue cp1-lothub-correct-1123 2026-11-23

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/cp1-lothub-correct-1123-2026-11-23.jsonl`.

## 2026-11-23T13:35 UTC, build 69f10a928, jobs bp-lothub

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-lothub | 13:35 (21:35) | 14.2 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->4, owspread_types_run 0->80, stuckcheckasync_queued 0->261, stuckcheckasync_run 0->261, etspread_passes 0->1, stuckcheck_noplan 0->184, stuckcheck_notstuck 0->51, stuckcheck_rearmed 0->31<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1796.2/1706/1813.6 -> 2078.8/1964.6/1483.8 | - | timing: invalid (noise medium); build: asi dfe33d49e468 ts3native.asi.cp1-lotgen-1123 ts3native 0.36.299-cp1 (log ok); ts3fixes tuning a87ca5e8fee9 ts3fixes.package.m1123/ts3fixes.package.cp2-lothook-1123/ts3fixes.package.cp34-lanea-1123/ts3fixes.package.cp34b-lanea-1123 (expected game-copy/ts3fixes.package.m1123); noise: medium (other apps 33.1% of game CPUs); others on game CPUs 33.1% [cut: full row in the jsonl]<br>sim ms/s 152.3; p99 71 ms, p99.9 137, max 293, >=300 0, >=1000 0 (5.0 min) |

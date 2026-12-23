# Queue gohere-gtp-correct-1119-rc-1119b 2026-11-19

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/gohere-gtp-correct-1119-rc-1119b-2026-11-19.jsonl`.

## 2026-11-19T16:53 UTC, build e7a8faba5, jobs bp-gohere-gtp-check

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-gohere-gtp-check | 16:53 (00:53) | 12.1 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->4, owspread_types_run 0->80, stuckcheckasync_queued 0->219, stuckcheckasync_run 0->219, etspread_passes 0->1, stuckcheck_noplan 0->181, stuckcheck_notstuck 0->15, stuckcheck_rearmed 0->22, stuckcheck_reset 0->5<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0, 1 known EA ignored) | 0 | 1730.9/1674.6/1809.8 -> 1940.4/1882.4/1604.2 | - | timing: invalid (noise medium); build: asi 527949741d2b ts3native.asi.rc-1119b ts3native 0.36.295-rc1119b (log ok); ts3fixes tuning 710a355f3c57 ts3fixes.package.rc-1119b (expected game-copy/ts3fixes.package.rc-1119b); noise: medium (other apps 35.9% of game CPUs); others on game CPUs 35.9%; clock avg/min 3883/3255 MHz; Correctness (10 min): repro gohereboatlist-check (off: BROKEN, on: FIXED [cut: full row in the jsonl]<br>sim ms/s 195.0; p99 89 ms, p99.9 153, max 307, >=300 1, >=1000 0 (6.0 min) |

# Queue master-smoke-m1124f 2026-11-25

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/master-smoke-m1124f-2026-11-25.jsonl`.

## 2026-11-25T03:00 UTC, build 97406ac02, jobs bp-m1124f-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-m1124f-smoke | 03:00 (11:00) | 7.1 | PASS | PASS: profile 5 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->2, owspread_types_run 0->40, stuckcheckasync_queued 0->144, stuckcheckasync_run 0->143, etspread_passes 0->1, stuckcheck_noplan 0->120, stuckcheck_notstuck 0->11, stuckcheck_rearmed 0->14, stuckcheck_reset 0->5<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 1780/1675.3/1826.5 -> 1966.7/1871.2/1550.8 | - | timing: invalid (noise medium); build: asi 6c0a0087d744 ts3native.asi.m1124d ts3native 0.36.305-m1124d (log ok); ts3fixes tuning d12eca902d23 ts3fixes.package.m1124f (expected game-copy/ts3fixes.package.m1124f); noise: medium (other apps 14.0% of game CPUs); others on game CPUs 14.0%; clock avg/min 4154/4085 MHz; [est 10 min] [natural play, no cheats] final RC set m1124c smoke [cut: full row in the jsonl]<br>sim ms/s 157.4; p99 59 ms, p99.9 115, max 185, >=300 0, >=1000 0 (2.6 min) |

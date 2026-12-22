# Queue force-defaults-m1124b-rerun2-1124-m1124c 2026-11-24

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/force-defaults-m1124b-rerun2-1124-m1124c-2026-11-24.jsonl`.

## 2026-11-24T17:22 UTC, build 72c23a034, jobs reactoverlay-force

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| reactoverlay-force | 17:22 (01:22) | 7.2 | PASS | PASS: profile 5 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 09:48 +816 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1705.6/1619.9/1841.6 -> 1834.3/1566/1793.4 | - | timing: invalid (noise medium); build: asi d03869b4f9bf ts3native.asi.m1124b/ts3native.asi.m1124c ts3native 0.36.303-m1124b (log ok); ts3fixes tuning b7018ac0bf65 ts3fixes.package.m1124b/ts3fixes.package.eam1124b/ts3fixes.package.m1124c (expected game-copy/ts3fixes.package.m1124c); noise: medium (other apps 11.5% of game CPUs); others on game CPUs 11.5%; clock avg/min 4150/4097 MHz [cut: full row in the jsonl]<br>sim ms/s 47.7; p99 <50 ms, p99.9 <50, max 52, >=300 0, >=1000 0 (1.5 min) |

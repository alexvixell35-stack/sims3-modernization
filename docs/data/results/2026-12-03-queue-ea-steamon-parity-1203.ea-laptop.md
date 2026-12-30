# Queue ea-steamon-parity-1203 2026-12-03

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/ea-steamon-parity-1203-2026-12-03.jsonl`.

Machine: ea-laptop

## 2026-12-03T05:47 UTC, build 66a50c705, jobs bp-ea-parity-smoke-m1203sg, ip-ea-swarm-guard-storm-m1203sg

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| bp-ea-parity-smoke-m1203sg | 05:48 (13:48) | 8.9 | PASS | PASS: C:\Users\RPantonial\IdeaProjects\s3m-swarmguard-ea\probe-out\save-reload\BP-play-2026-12-03T0550Z.json<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>REPORT: 0 script errors matching Attempting to yield in a non-yielding context / StackOverflowException: The maximum stack depth for the interpreter has been exceeded<br>PASS: 0 new script errors (max 0) | 0 | 2052.4/1722.1/1772.9 -> 2101.8/1791.3/1698.2 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 52028979f911 ts3native-ea169.asi.eam1203sg ts3native 0.36.309-m1203 (log ok); ts3fixes tuning 3941d61d6f92 ts3fixes.package.eam1203sg (expected game-copy/eam1203sg/ts3fixes.package); noise: medium (other apps 7.6% of game CPUs); others on game CPUs 7.6%; clock avg/min 2983/2745 MHz; [est 12 min] [natural play [cut: full row in the jsonl] | ea-laptop |
| ip-ea-swarm-guard-storm-m1203sg | 05:57 (13:57) | 9.4 | **FAIL** | PASS: profile 6 min, seed 12345 (rng-compare.ts)<br>FAIL: stutter profiler still running 90 s past -t 360; killed (fail-fast guard)<br>ts3fixes activity: ts3fixes overwatchchain: not reached (sim 03:32 +566 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet) [cut: full row in the jsonl] | 0 | 2045.3/1711.3/1780.8 -> 2047.4/1734.4/1746 | - | timing: invalid (job FAIL: FAIL: stutter profiler still running 90 s past -t 360; killed (fail-fast guard); noise medium); build: asi 52028979f911 ts3native-ea169.asi.eam1203sg ts3native 0.36.309-m1203 (log ok); ts3fixes tuning 3941d61d6f92 ts3fixes.package.eam1203sg (expected game-copy/eam1203sg/ts3fixes.package); noise: medium (other apps 6.1% of game CPUs); others on game CPUs 6.1% [cut: full row in the jsonl] | ea-laptop |

Stopped: ip-ea-swarm-guard-storm-m1203sg failed (stopQueueOnFail): FAIL: stutter profiler still running 90 s past -t 360; killed (fail-fast guard).

## 2026-12-03T06:07 UTC, build 66a50c705, jobs ip-ea-swarm-guard-storm-m1203sg

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| ip-ea-swarm-guard-storm-m1203sg | 06:07 (14:07) | 8.1 | PASS | PASS: profile 6 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: ts3fixes overwatchchain: not reached (sim 03:32 +290 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet); ts3fixes errortrapspread: stood down (errortrapspread: ErrorTrap not loaded, off)<br>PASS: repro events fired [cut: full row in the jsonl] | 0 | 2051.3/1716.7/1781.6 -> 2030.7/1729.3/1750.4 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 52028979f911 ts3native-ea169.asi.eam1203sg ts3native 0.36.309-m1203 (log ok); ts3fixes tuning 3941d61d6f92 ts3fixes.package.eam1203sg (expected game-copy/eam1203sg/ts3fixes.package); noise: medium (other apps 5.4% of game CPUs); others on game CPUs 5.4%; clock avg/min 3033/2595 MHz [cut: full row in the jsonl] | ea-laptop |

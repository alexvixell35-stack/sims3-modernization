# Queue atlas-cawstitched-4096-1127 2026-11-28

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/atlas-cawstitched-4096-1127-2026-11-28.jsonl`.

## 2026-11-28T00:12 UTC, build d833d2bd5, jobs atlas-p0-cawstitchedw-4096

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-p0-cawstitchedw-4096 | 00:12 (08:12) | 5.1 | **CRASH** | FAIL: game died at 00:17:47 (TS3W.exe process gone)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present, forbidden absent) (atlas 0.3.21 p1=2 loadA=4 w8192=1 rings=2 fz=3 rebase=13 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=2 lr=1 built Nov 27 2026 21:21:20 [cut: full row in the jsonl] | 1 | 1323.2/1226/1894.4 -> ? | - | timing: invalid (job FAIL: crash: xcpt LAPTOP-M15 26-11-28 08.17.39.txt; FAIL: game died at 00:17:47 (TS3W.exe process gone); noise medium; correctness-only tool ProbeSnap.CallSites); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b) [cut: full row in the jsonl] |

## 2026-11-28T00:32 UTC, build f46544f71, jobs atlas-p0-cawstitchedw-4096

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-p0-cawstitchedw-4096 | 00:32 (08:32) | 5.9 | **FAIL** | FAIL: repro step sim_route_to answer does not match /"plan":"Succeeded"/: {"plan":"FailedBecausePlannerAborted"}<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present [cut: full row in the jsonl] | 1 | 1407.8/1311.7/1897.5 -> 2441/2332.8/1265.7 | - | timing: invalid (job FAIL: FAIL: repro step sim_route_to answer does not match /"plan":"Succeeded"/: {"plan":"FailedBecausePlannerAborted"}; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b) [cut: full row in the jsonl] |

## 2026-11-28T00:42 UTC, build 4ccf633ff, jobs atlas-p0-cawstitchedw-4096

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-p0-cawstitchedw-4096 | 00:42 (08:42) | 7.8 | PASS | atlas-p0-load-cawstitchedw-4096: PASS: steps done (no watch) (expected: diagnostic: in world, move-in past 2048 m, then five logged plan results; the job passes unless a non-optional step fails or the game dies)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present [cut: full row in the jsonl] | 0 | 1325.1/1226.5/1894.4 -> 2362.5/2258.9/1349.2 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b); noise: medium (other apps 13.6% of game CPUs); others on game CPUs 13.6%; clock avg/min 4122/4066 MHz [cut: full row in the jsonl] |

## 2026-11-28T01:03 UTC, build a0f775461, jobs atlas-p0-cawstitchedw-4096

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-p0-cawstitchedw-4096 | 01:03 (09:03) | 6.3 | PASS | atlas-p0-load-cawstitchedw-4096: PASS: steps done (no watch) (expected: diagnostic: in world, move-in past 2048 m, then five logged plan results; the job passes unless a non-optional step fails or the game dies)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present [cut: full row in the jsonl] | 0 | 1388.9/1294.8/1908.8 -> 2479.9/2390.8/1207.3 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b); noise: medium (other apps 14.4% of game CPUs); others on game CPUs 14.4%; clock avg/min 4111/4065 MHz [cut: full row in the jsonl] |

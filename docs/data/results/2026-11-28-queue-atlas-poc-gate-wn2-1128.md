# Queue atlas-poc-gate-wn2-1128 2026-11-28

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/atlas-poc-gate-wn2-1128-2026-11-28.jsonl`.

## 2026-11-28T08:53 UTC, build 2ed88271e, jobs atlas-poc-gate-wn2-1128

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-poc-gate-wn2-1128 | 08:53 (16:53) | 3.4 | **FAIL** | FAIL: step failed<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present, forbidden absent) (atlas 0.3.21 p1=2 loadA=4 w8192=1 rings=2 fz=3 rebase=13 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=2 lr=1 built Nov 27 2026 21:21:20 [cut: full row in the jsonl] | 1 | 1357.7/1212.2/1903.5 -> 2381.8/2225.2/1330.1 | - | timing: invalid (job FAIL: FAIL: step failed; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 819e4487f8b8 ts3native.asi.m1128 ts3native 0.36.307-m1128 (log ok); ts3fixes tuning 0205ea5230cf ts3fixes.package.m1128 (expected game-copy/ts3fixes.package.m1128); noise: high (other apps 23.1% of game CPUs); others on game CPUs 23.1%; clock avg/min 4115/4082 MHz [cut: full row in the jsonl] |

Stopped: atlas-poc-gate-wn2-1128 failed (stopQueueOnFail): FAIL: step failed.

## 2026-11-28T09:27 UTC, build 7cb526352, jobs atlas-poc-gate-wn2-1128

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-poc-gate-wn2-1128 | 09:27 (17:27) | 12.1 | **FAIL** | FAIL: step failed<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present, forbidden absent) (atlas 0.3.21 p1=2 loadA=4 w8192=1 rings=2 fz=3 rebase=13 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=2 lr=1 built Nov 27 2026 21:21:20 [cut: full row in the jsonl] | 1 | 1440.4/1295.1/1555.7 -> 2636.4/2346.8/1072.9 | - | timing: invalid (job FAIL: FAIL: step failed; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 819e4487f8b8 ts3native.asi.m1128 ts3native 0.36.307-m1128 (log ok); ts3fixes tuning 0205ea5230cf ts3fixes.package.m1128 (expected game-copy/ts3fixes.package.m1128); noise: medium (other apps 17.2% of game CPUs); others on game CPUs 17.2%; clock avg/min 4097/3903 MHz [cut: full row in the jsonl] |

Stopped: atlas-poc-gate-wn2-1128 failed (stopQueueOnFail): FAIL: step failed.

## 2026-11-28T09:45 UTC, build a059c7415, jobs atlas-poc-gate-wn2-1128

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-poc-gate-wn2-1128 | 09:45 (17:45) | 14.6 | **FAIL** | FAIL: household_where until [{"path":"household","equals":"LotsFar"},{"path":"members.0.in_world","equals":true},{"path":"members.1.in_world","equals":true}] not met in 180 s: {"members":[],"household":null}<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present [cut: full row in the jsonl] | 1 | 1440.6/1295.2/1555.7 -> 2340.1/2395.7/1063.9 | - | timing: invalid (job FAIL: FAIL: household_where until [{"path":"household","equals":"LotsFar"},{"path":"members.0.in_world","equals":true},{"path"; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 819e4487f8b8 ts3native.asi.m1128 ts3native 0.36.307-m1128 (log ok); ts3fixes tuning 0205ea5230cf ts3fixes.package.m1128 (expected game-copy/ts3fixes.package.m1128) [cut: full row in the jsonl] |

Stopped: atlas-poc-gate-wn2-1128 failed (stopQueueOnFail): FAIL: household_where until [{"path":"household","equals":"LotsFar"},{"path":"members.0.in_world","equals":true},{"path":"members.1.in_world","equals":true}] not met in 180 s: {"members":[],"household":null}.

## 2026-11-28T10:02 UTC, build 44cfe7f9a, jobs atlas-poc-gate-wn2-1128

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-poc-gate-wn2-1128 | 10:02 (18:02) | 13.5 | **CRASH** | FAIL: game died at 10:13:52 (agent not answering for 60 s (heartbeat frozen))<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present, forbidden absent) (atlas 0.3.21 p1=2 loadA=4 w8192=1 rings=2 fz=3 rebase=13 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=2 lr=1 built Nov 27 2026 21:21:20 [cut: full row in the jsonl] | 1 | 1364/1216.2/1902.4 -> 2637.8/2489.1/939.1 | - | timing: invalid (job FAIL: crash: no crash report of this run written since 2026-11-28T10:02:50.998Z with pid 32560; FAIL: game died at 10:13:52 (a; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 819e4487f8b8 ts3native.asi.m1128 ts3native 0.36.307-m1128 (log ok); ts3fixes tuning 0205ea5230cf ts3fixes.package.m1128 (expected game-copy/ts3fixes.package.m1128) [cut: full row in the jsonl] |

Stopped: atlas-poc-gate-wn2-1128 failed (stopQueueOnFail): FAIL: game died at 10:13:52 (agent not answering for 60 s (heartbeat frozen)).

## 2026-11-28T10:27 UTC, build 789990ff1, jobs atlas-poc-gate-wn2-1128

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-poc-gate-wn2-1128 | 10:27 (18:27) | 0 | **FAIL** | FAIL: UNKNOWN: no ts3native.log copy, log rules not checked<br>FAIL: events not fired: log /^ts3native 0.36.307-m1128 / 0 lines (want >= 1); log /^OK   ea fix: PortalFlagRefs / 0 lines (want >= 1)<br>PASS: 0 new script errors (max 0)<br>FAIL: UNKNOWN: no Bin/atlas.log, extraAsi log rules not checked (module not loaded?) | - | ? -> ? | - | timing: invalid (job FAIL: FAIL: UNKNOWN: no ts3native.log copy, log rules not checked; FAIL: events not fired: log /^ts3native 0.36.307-m1128 / 0 ; noise unknown; correctness-only tool ProbeSnap.CallSites); [est 25 min] Atlas 4096 PoC gate: load AtlasCawStitchedWN2_4096, make_household past 2048 m (as_residential), switch_household, lot: routes to two other quadrants, 5 min play, save, reload [cut: full row in the jsonl] |

Stopped: atlas-poc-gate-wn2-1128 failed (stopQueueOnFail): asi missing: game-copy/ts3native.asi.m1128 (refused before touching the game).

## 2026-11-28T10:28 UTC, build 789990ff1, jobs atlas-poc-gate-wn2-1128

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## 2026-11-28T10:30 UTC, build 789990ff1, jobs atlas-poc-gate-wn2-1128

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-poc-gate-wn2-1128 | 10:30 (18:30) | 15.2 | PASS | atlas-poc-gate-wn2-1128: PASS: steps done (no watch) (expected: every until step holds; household LotsFar active with both Sims in world and the far lot residential after the reload; no script error)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present [cut: full row in the jsonl] | 0 | 1460.8/1313.6/1543.4 -> 2603.2/2555.4/895 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi 819e4487f8b8 ts3native.asi.m1128 ts3native 0.36.307-m1128 (log ok); ts3fixes tuning 0205ea5230cf ts3fixes.package.m1128 (expected game-copy/ts3fixes.package.m1128); noise: high (other apps 20.5% of game CPUs); others on game CPUs 20.5%; clock avg/min 4066/3751 MHz [cut: full row in the jsonl] |

Raw hook shadow log of this run, not kept: queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-autshadow.jsonl
Raw logs of this run, not kept: queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-machine.jsonl, queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-shadow.jsonl
Raw files of this run, not kept:
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-ApexRadiance_LOG.txt
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-atlas.log
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-autshadow.jsonl
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-bridge32.log
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-bridge64.log
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-machine.jsonl
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-native.json
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-shadow.jsonl
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-1030-ts3native.log
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-modset.txt
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128-probe.log
- queue/atlas-poc-gate-wn2-1128-2026-11-28-atlas-poc-gate-wn2-1128.log
- queue/atlas-poc-gate-wn2-1128-2026-11-28.jsonl
- probe-out/20261128-183123/events.jsonl
- probe-out/20261128-183123/memory.csv
- probe-out/callsites/db.json
- probe-out/foreground.json
- probe-out/scriptcache.stamp

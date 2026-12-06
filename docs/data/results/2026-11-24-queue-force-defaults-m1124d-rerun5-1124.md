# Queue force-defaults-m1124d-rerun5-1124 2026-11-24

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/force-defaults-m1124d-rerun5-1124-2026-11-24.jsonl`.

## 2026-11-24T21:04 UTC, build 35e5dc1c8, jobs lineswitch-force

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| lineswitch-force | 21:04 (05:04) | 5.9 | **FAIL** | FAIL: profile 14 min, seed 12345 (rng-compare.ts)<br>FAIL: repro step patches: patches until [{"path":"lineswitch_plans","atLeast":1}] not met in 120 s: {"lineswitch_plans":0,"lineswitch_kept":0,"lineswitch_switched":0,"lineswitch_would":0,"lineswitch_errors":0}<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 09:48 +831 min, no 03:00) [cut: full row in the jsonl] | 1 | 1703.5/1611.7/1835.1 -> 1823/1718.1/1762.4 | - | timing: invalid (job VOID: runInvalid: profiler cut short (230 of 840 s); crash or abort (no "done; game alive"); noise medium); build: asi 6c0a0087d744 ts3native.asi.m1124d ts3native 0.36.305-m1124d (log ok); ts3fixes tuning b7018ac0bf65 ts3fixes.package.m1124b/ts3fixes.package.eam1124b/ts3fixes.package.m1124c/ts3fixes.package.m1124d (expected game-copy/ts3fixes.package.m1124d) [cut: full row in the jsonl]<br>sim ms/s 44.5; p99 <50 ms, p99.9 <50, max 0, >=300 0, >=1000 0 (0.0 min) |

## 2026-11-24T21:21 UTC, build 35e5dc1c8, jobs lineswitch-force

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| lineswitch-force | 21:21 (05:21) | 4 | **FAIL** | FAIL: profile 14 min, seed 12345 (rng-compare.ts)<br>FAIL: hollow repro: Jack never got on the moderate toilet in 45 s (the twin is free when Judy picks: EA substitutes at once); object_details until [{"path":"used_by.0","equals":"Jack Bunch"}] not met in 45 s: {"used_by":[],"value":575,"name":"Odor-Free Toilet","in_use":false,"lot":"Peep’s Peak - 4br [cut: full row in the jsonl] | 1 | 1706.1/1614.5/1837.8 -> 1818.1/1717.4/1755.5 | - | timing: invalid (job VOID: runInvalid: profiler cut short (127 of 840 s); noise medium); build: asi 6c0a0087d744 ts3native.asi.m1124d ts3native 0.36.305-m1124d (log ok); ts3fixes tuning b7018ac0bf65 ts3fixes.package.m1124b/ts3fixes.package.eam1124b/ts3fixes.package.m1124c/ts3fixes.package.m1124d (expected game-copy/ts3fixes.package.m1124d); noise: medium (other apps 12.9% of game CPUs) [cut: full row in the jsonl]<br>sim ms/s 55.8; p99 <50 ms, p99.9 61, max 72, >=300 0, >=1000 0 (1.1 min) |

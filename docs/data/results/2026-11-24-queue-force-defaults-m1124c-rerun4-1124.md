# Queue force-defaults-m1124c-rerun4-1124 2026-11-24

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/force-defaults-m1124c-rerun4-1124-2026-11-24.jsonl`.

## 2026-11-24T12:42 UTC, build bbb558e87, jobs lineswitch-force

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| lineswitch-force | 12:42 (20:42) | 5.9 | **FAIL** | FAIL: profile 10 min, seed 12345 (rng-compare.ts)<br>FAIL: hollow repro: no line formed in 150 s (no 2 sim-min wait with a free twin toilet); patches until [{"path":"lineswitch_plans","atLeast":1}] not met in 150 s: {"lineswitch_plans":0,"lineswitch_kept":0,"lineswitch_switched":0,"lineswitch_would":0,"lineswitch_errors":0} (step do_interaction)<br>ts3fixes activity: etspread_passes 0->1 [cut: full row in the jsonl] | 1 | 1704.8/1612.3/1836.4 -> 1833.9/1729/1755.6 | - | timing: invalid (job VOID: runInvalid: profiler cut short (237 of 600 s); crash or abort (no "done; game alive"); noise medium); build: asi d03869b4f9bf ts3native.asi.m1124b/ts3native.asi.m1124c ts3native 0.36.303-m1124b (log ok); ts3fixes tuning b7018ac0bf65 ts3fixes.package.m1124b/ts3fixes.package.eam1124b/ts3fixes.package.m1124c (expected game-copy/ts3fixes.package.m1124c) [cut: full row in the jsonl]<br>sim ms/s 47.7; p99 <50 ms, p99.9 <50, max 0, >=300 0, >=1000 0 (0.0 min) |

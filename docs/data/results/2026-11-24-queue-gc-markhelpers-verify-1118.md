# Queue gc-markhelpers-verify-1118 2026-11-24

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/gc-markhelpers-verify-1118-2026-11-24.jsonl`.

## 2026-11-24T01:05 UTC, build 360524226, jobs bp-g5v-smoke, bp-g5v, sv-g5v, ip-g5v

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-g5v-smoke | 01:05 (09:05) | 6.3 | **KILLED** | FAIL: profile 5 min, seed 12345 (rng-compare.ts)<br>FAIL: early gate: no verify check ran (no incremental mark finished, or every check was skipped: g5VerifySkip) (g5VerifyN=0) [want >0 from 240 s]; child stopped<br>FAIL: UNKNOWN: [RouteAsync] on but /native did not answer: run void<br>FAIL: UNKNOWN: [RouteGate] Enforce on but rgEntries missing from /native (no answer): run void [cut: full row in the jsonl] | 1 | 1770.7/1686.9/1802.6 -> ? | - | timing: invalid (job VOID: FAIL: UNKNOWN: [RouteAsync] on but /native did not answer: run void; FAIL: UNKNOWN: [RouteGate] Enforce on but rgEntries; noise medium); build: asi fa87ce688f06 ts3native.asi.gcmark-p4-1118 ts3native 0.36.285-g5p4 (log ok); ts3fixes tuning f961d3c2c642 ts3fixes.package.master-1117c (expected game-copy/ts3fixes.package.master-1117c) [cut: full row in the jsonl]<br>sim ms/s 194.5; p99 65 ms, p99.9 117, max 158, >=300 0, >=1000 0 (2.5 min) |

Stopped: bp-g5v-smoke failed (stopQueueOnFail): early gate: no verify check ran (no incremental mark finished, or every check was skipped: g5VerifySkip) (g5VerifyN=0) [want >0 from 240 s].

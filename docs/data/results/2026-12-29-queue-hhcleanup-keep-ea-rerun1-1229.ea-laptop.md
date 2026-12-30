# Queue hhcleanup-keep-ea-rerun1-1229 2026-12-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/hhcleanup-keep-ea-rerun1-1229-2026-12-29.jsonl`.

Machine: ea-laptop

## 2026-12-29T14:34 UTC, build 8fb0452d9, jobs hhcleanup-keep-smoke-ea, hhcleanup-keep-control-ea, hhcleanup-keep-recorded-ea, hhcleanup-keep-unrecorded-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| hhcleanup-keep-smoke-ea | 14:36 (22:36) | 4.8 | **FAIL** | hhcleanup-keep-smoke: PASS (expected: hh_damage answers with the damaged household ids)<br>FAIL: self check: [RouteAsync] on but 0 async route jobs started (invokeHook 0): async off, run void<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1916.9/1627.6/1804.7 -> 1921.8/1661.9/1804.7 | - | timing: invalid (job VOID: FAIL: self check: [RouteAsync] on but 0 async route jobs started (invokeHook 0): async off, run void; noise high; correctness-only tool ProbeSnap.CallSites); build: asi e883aacab3dd ts3native.asi.clouding-final-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: hhcleanup-keep-smoke-ea failed (stopQueueOnFail): FAIL: self check: [RouteAsync] on but 0 async route jobs started (invokeHook 0): async off, run void.

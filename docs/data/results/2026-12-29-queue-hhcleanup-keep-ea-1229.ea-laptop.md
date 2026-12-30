# Queue hhcleanup-keep-ea-1229 2026-12-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/hhcleanup-keep-ea-1229-2026-12-29.jsonl`.

Machine: ea-laptop

## 2026-12-29T13:26 UTC, build 157668b4d, jobs hhcleanup-keep-smoke-ea, hhcleanup-keep-control-ea, hhcleanup-keep-recorded-ea, hhcleanup-keep-unrecorded-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| hhcleanup-keep-smoke-ea | 13:27 (21:27) | 3.7 | **FAIL** | hhcleanup-keep-smoke: PASS (expected: hh_damage answers with the damaged household ids)<br>FAIL: self check: [RouteAsync] on but 0 async route jobs started (invokeHook 0): async off, run void<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 2032.6/1680.3/1814.8 -> 2036.8/1682.2/1814.8 | - | timing: invalid (job VOID: FAIL: self check: [RouteAsync] on but 0 async route jobs started (invokeHook 0): async off, run void; noise high; correctness-only tool ProbeSnap.CallSites); build: asi e883aacab3dd ts3native.asi.clouding-final-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: hhcleanup-keep-smoke-ea failed (stopQueueOnFail): FAIL: self check: [RouteAsync] on but 0 async route jobs started (invokeHook 0): async off, run void.

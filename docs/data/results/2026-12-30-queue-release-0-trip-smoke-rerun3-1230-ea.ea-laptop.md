# Queue release-0-trip-smoke-rerun3-1230-ea 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/release-0-trip-smoke-rerun3-1230-ea-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T10:14 UTC, build de7e9cd247, jobs release-matrix-trip-smoke-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| release-matrix-trip-smoke-ea | 10:14 (18:14) | 19.8 | **FAIL** | recloud-first: PASS recloud: recloud out lot=0xF59000345CBEAE40 objects=97 census=0x3C9D50C8 same=0 kept=16 (detached 16, layout 16) destroyed=91 native-only=2 orphan-fx=0 gone=6 left=0 tokens object 10693 sim 98 lot 83 description 271 household 55 1224 statics (34 broadcaster params in static objects) from 29611 types [cut: full row in the jsonl] | 1 | 2100.6/1771.7/1723.4 -> 2228.4/1891.7/1589.5 | - | timing: invalid (job FAIL: reload on: FAIL: reload: clouded lot objects: not compared: lot 0xF5900033F11ED760 has 0 objects before, 0 after; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 1620e4eeb3de ts3native.asi.stereo-keep-1229c-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: release-matrix-trip-smoke-ea failed (stopQueueOnFail): reload on: FAIL: reload: clouded lot objects: not compared: lot 0xF5900033F11ED760 has 0 objects before, 0 after.

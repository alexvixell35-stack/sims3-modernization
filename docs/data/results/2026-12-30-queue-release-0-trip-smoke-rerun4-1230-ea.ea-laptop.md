# Queue release-0-trip-smoke-rerun4-1230-ea 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/release-0-trip-smoke-rerun4-1230-ea-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T14:19 UTC, build e20af582cb, jobs release-matrix-trip-smoke-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| release-matrix-trip-smoke-ea | 14:19 (22:19) | 11.1 | **FAIL** | recloud-first: PASS recloud: recloud out lot=0xF59000345CBEAE40 objects=97 census=0x3C9D50C8 same=0 kept=16 (detached 16, layout 16) destroyed=91 native-only=2 orphan-fx=0 gone=6 left=0 tokens object 10677 sim 94 lot 83 description 271 household 55 1224 statics (34 broadcaster params in static objects) from 29611 types<br>FAIL: hollow repro: recloud-first: refusals: a Sim refers to the lot x10 [cut: full row in the jsonl] | 1 | 2107.3/1756.7/1730.4 -> 2117.8/1788.9/1698.6 | - | timing: invalid (job FAIL: FAIL: hollow repro: recloud-first: refusals: a Sim refers to the lot x10, a Sim is on the lot x1, near a household Sim (; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 1620e4eeb3de ts3native.asi.stereo-keep-1229c-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: release-matrix-trip-smoke-ea failed (stopQueueOnFail): FAIL: hollow repro: recloud-first: refusals: a Sim refers to the lot x10, a Sim is on the lot x1, near a household Sim (before the freeze acts) x5; lots: 0xF59000345CBEAE40: recloud: would lot=0xF59000345CBEAE40 refuse already out; 0xF5900035A77CC6D0: recloud: recloud refused lot=0xF5900035A77CC6D0: a Sim is on the lot (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); 0xF5900.

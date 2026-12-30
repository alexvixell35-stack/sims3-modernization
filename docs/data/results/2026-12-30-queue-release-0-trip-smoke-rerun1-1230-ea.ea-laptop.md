# Queue release-0-trip-smoke-rerun1-1230-ea 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/release-0-trip-smoke-rerun1-1230-ea-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T07:01 UTC, build 0e6e926ae5, jobs release-matrix-trip-smoke-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| release-matrix-trip-smoke-ea | 07:02 (15:02) | 15.8 | **FAIL** | recloud-first: PASS recloud: recloud out lot=0xF59000345CBEAE40 objects=97 census=0x3C9D50C8 same=0 kept=16 (detached 16, layout 16) destroyed=91 native-only=2 orphan-fx=0 gone=6 left=0 tokens object 10675 sim 96 lot 83 description 271 household 55 1224 statics (34 broadcaster params in static objects) from 29611 types [cut: full row in the jsonl] | 1 | 2108.7/1769/1731.9 -> 2252.3/1927.4/1547.4 | - | timing: invalid (job FAIL: FAIL: forbidden log lines: log /recloud save page-in lot=0x[0-9A-F]{16} .*(threw/rc-fail)/ 7 lines (want <= 0); noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 1620e4eeb3de ts3native.asi.stereo-keep-1229c-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: release-matrix-trip-smoke-ea failed (stopQueueOnFail): travel: FAIL | FAIL: forbidden log lines: log /recloud save page-in lot=0x[0-9A-F]{16} .*(threw|rc-fail)/ 7 lines (want <= 0).

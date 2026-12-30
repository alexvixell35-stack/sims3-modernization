# Queue release-0-trip-smoke-ea 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/release-0-trip-smoke-ea-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T06:23 UTC, build fe62505bf4, jobs release-matrix-trip-smoke-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| release-matrix-trip-smoke-ea | 06:24 (14:24) | 8.3 | **FAIL** | recloud-first: PASS recloud: recloud out lot=0xF59000345CBEAE40 objects=97 census=0x3C9D50C8 same=0 kept=16 (detached 16, layout 16) destroyed=94 native-only=2 orphan-fx=0 gone=3 left=0 tokens object 10669 sim 97 lot 83 description 271 household 55 1224 statics (34 broadcaster params in static objects) from 29611 types [cut: full row in the jsonl] | 1 | 2099.6/1770.7/1716.6 -> 2171.3/1839.4/1623.8 | - | timing: invalid (job FAIL: FAIL: hollow repro: recloud-first: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 1620e4eeb3de ts3native.asi.stereo-keep-1229c-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: release-matrix-trip-smoke-ea failed (stopQueueOnFail): FAIL: hollow repro: recloud-first: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); recloud: recloud refused lot=0x6C11003475223B90: a Sim refers to the lot (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); recloud: recloud refused lot=0xF59000345CBEA790: a Sim is on the lot (accept ^recloud: recloud out.

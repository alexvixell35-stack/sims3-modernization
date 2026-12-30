# Queue spawnclear-proof-rerun3-1230-ea 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/spawnclear-proof-rerun3-1230-ea-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T08:19 UTC, build 07a80a23c1, jobs smoke-refuse-first-spawnclear-proof-rerun3-1230-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| smoke-refuse-first-spawnclear-proof-rerun3-1230-ea | 08:20 (16:20) | 9.7 | **FAIL** | bp-new-born-live: PASS: steps done (no watch) (expected: CloudedBornLeft 0, clouded-preload: harness off)<br>FAIL: hollow repro: refuse-first: refused before the old clear point, lot 0x6C1100342B1C14A0: recloud: recloud refused lot=0x6C1100342B1C14A0: object FFD200F6D140D920 (id 18433797284853504288) runs a script task the save would end<br>refuse-first: FAIL [cut: full row in the jsonl] | 1 | 1571.2/1321.5/2044.7 -> 2162.9/1795.5/1649.6 | - | timing: invalid (job FAIL: FAIL: hollow repro: refuse-first: refused before the old clear point, lot 0x6C1100342B1C14A0: recloud: recloud refused l; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 5635a849c9fb ts3native.asi.quit-reload-join-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

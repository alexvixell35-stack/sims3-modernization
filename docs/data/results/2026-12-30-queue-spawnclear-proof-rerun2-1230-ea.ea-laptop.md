# Queue spawnclear-proof-rerun2-1230-ea 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/spawnclear-proof-rerun2-1230-ea-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T07:22 UTC, build b66deab530, jobs smoke-refuse-first-spawnclear-proof-rerun2-1230-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| smoke-refuse-first-spawnclear-proof-rerun2-1230-ea | 07:22 (15:22) | 7.4 | **FAIL** | bp-new-born-live: PASS: steps done (no watch) (expected: CloudedBornLeft 0, clouded-preload: harness off)<br>FAIL: hollow repro: refuse-first: refused before the old clear point, lot 0x6C1100342B1C14A0: recloud: recloud refused lot=0x6C1100342B1C14A0: objects not started (ensure held)<br>refuse-first: FAIL<br>case ran: FAIL: hollow repro: refuse-first: refused before the old clear point [cut: full row in the jsonl] | 1 | 1570.1/1307.6/2044.7 -> 2145.6/1803.3/1651.7 | - | timing: invalid (job FAIL: FAIL: hollow repro: refuse-first: refused before the old clear point, lot 0x6C1100342B1C14A0: recloud: recloud refused l; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 5635a849c9fb ts3native.asi.quit-reload-join-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

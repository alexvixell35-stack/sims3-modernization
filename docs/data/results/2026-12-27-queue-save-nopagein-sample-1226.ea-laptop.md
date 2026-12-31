# Queue save-nopagein-sample-1226 2026-12-27

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/save-nopagein-sample-1226-2026-12-27.jsonl`.

Machine: ea-laptop

## 2026-12-27T02:44 UTC, build d9be7b783, jobs save-nopagein-sample

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| save-nopagein-sample | 02:44 (10:44) | 7.7 | **FAIL** | clouded-save-nopagein-sample-sv: PASS: steps done (no watch) (expected: save_lot lost=yes; no lot out fails)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>FAIL: never-allowed log lines: log /clouded: save kept paged/ 1 lines (want <= 0)<br>PASS: 0 new script errors (max 0) | 0 | 1561.5/1316/2044.7 -> 2136.9/1814.2/1666.9 | - | timing: invalid (job FAIL: FAIL: never-allowed log lines: log /clouded: save kept paged/ 1 lines (want <= 0); noise high; correctness-only tool ProbeSnap.CallSites); build: asi 9149ed4e3f8f ts3native.asi.save-no-page-in-1226-ea169 ts3native 0.36.376-thirdfold1223t (log ok) [cut: full row in the jsonl] | ea-laptop |

# Queue save-join-1229 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/save-join-1229-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T09:12 UTC, build 3c062e45e8, jobs save-join-overwrite-sv, save-join-saveas-sv, save-join-travel-bp

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| save-join-overwrite-sv | 09:12 (17:12) | 3.2 | **FAIL** | overwrite: PASS<br>summary: 1 cases, 1 passed, 0 failed<br>FAIL: events not fired: log /save-barrier: GetTask\(current\) ok=1/ 0 lines (want >= 1)<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 2058.8/1707.3/1785.4 -> 2068.8/1735.2/1745.4 | - | timing: invalid (job FAIL: FAIL: events not fired: log /save-barrier: GetTask\(current\) ok=1/ 0 lines (want >= 1); noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 839a77a7c1ae ts3native.asi.save-join-1228-ea169 ts3native 0.36.380-savejoin1229 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: save-join-overwrite-sv failed (stopQueueOnFail): FAIL: events not fired: log /save-barrier: GetTask\(current\) ok=1/ 0 lines (want >= 1).

# Queue recloud-commit-sizes-1229-ea 2026-12-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/recloud-commit-sizes-1229-ea-2026-12-29.jsonl`.

Machine: ea-laptop

## 2026-12-29T13:08 UTC, build a915b7ef0, jobs recloud-sizes-smoke, recloud-sizes-shadow, recloud-sizes-release-1, recloud-sizes-new-1, recloud-sizes-new-2, recloud-sizes-release-2

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| recloud-sizes-smoke | 13:09 (21:09) | 10.8 | **FAIL** | recloud-commit-sizes-smoke-sv: PASS: steps done (no watch) (expected: one recloud-commit line per page-out)<br>FAIL: events not fired: log /recloud-commit: lot=0x6C11001BA7277F80 ms / 0 lines (want >= 2); log /recloud-stamp: / 0 lines (want >= 2)<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1572.3/1307.8/2044.7 -> 2186.7/1841.9/1641.7 | - | timing: invalid (job FAIL: FAIL: events not fired: log /recloud-commit: lot=0x6C11001BA7277F80 ms / 0 lines (want >= 2); log /recloud-stamp: / 0 li; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 7cdb1c7a3ff2 ts3native.asi.recloud-commit-1229-ea169 ts3native 0.36.379-rcm1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: recloud-sizes-smoke failed (stopQueueOnFail): FAIL: events not fired: log /recloud-commit: lot=0x6C11001BA7277F80 ms / 0 lines (want >= 2); log /recloud-stamp: / 0 lines (want >= 2).

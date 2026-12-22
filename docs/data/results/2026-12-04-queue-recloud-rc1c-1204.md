# Queue recloud-rc1c-1204 2026-12-04

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/recloud-rc1c-1204-2026-12-04.jsonl`.

## 2026-12-04T17:16 UTC, build f1b81aebf, jobs sv-recloud-rc1c

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-recloud-rc1c | 17:16 (01:16) | 29.5 | **FAIL** | FAIL: reflect_call until [{"path":"","equals":0}] not met in 1200 s: 1<br>FAIL: events not fired: log /^ts3fixes: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* census=0x[0-9A-F]{8} same=0 / 0 lines (want >= 2); log /^ts3fixes: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* .* left=0 / 0 lines (want >= 2); log /^ts3fixes: recloud in lot=0x[0-9A-F]{16} census=equal / 0 lines (want >= 1) [cut: full row in the jsonl] | 1 | 1320.8/1229.4/1890.1 -> 1968.6/1878/1654.6 | - | timing: invalid (job FAIL: FAIL: reflect_call until [{"path":"","equals":0}] not met in 1200 s: 1; FAIL: events not fired: log /^ts3fixes: recloud ; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 12b61d1c7832 native.recloud-rc1c-1204 ts3native 0.36.311-m1203m (log ok) [cut: full row in the jsonl] |

# Queue release-resortstaff-ea 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/release-resortstaff-ea-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T03:19 UTC, build 853a2dfeaa, jobs resortstaff-smoke, resortstaff-keep

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| resortstaff-smoke | 03:21 (11:21) | 8.6 | **FAIL** | FAIL: hollow repro: the active family did not get the resort; reflect_call until [{"path":"result","matches":"own lot=0x[0-9A-F]{16} fact=keep "}]: answer undefined unchanged for 123 s (sameMaxS 120)<br>PASS: 0 new script errors (max 0) | 1 | 1574.8/1313/2044.7 -> 2173/1841.7/1629.3 | - | timing: invalid (job FAIL: FAIL: hollow repro: the active family did not get the resort; reflect_call until [{"path":"result","matches":"own lot=0x; noise high; correctness-only tool ProbeSnap.CallSites); build: asi e883aacab3dd ts3native.asi.clouding-final-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: resortstaff-smoke failed (stopQueueOnFail): FAIL: hollow repro: the active family did not get the resort; reflect_call until [{"path":"result","matches":"own lot=0x[0-9A-F]{16} fact=keep "}]: answer undefined unchanged for 123 s (sameMaxS 120).

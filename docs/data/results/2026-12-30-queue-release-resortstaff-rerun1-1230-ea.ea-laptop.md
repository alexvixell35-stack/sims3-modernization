# Queue release-resortstaff-rerun1-1230-ea 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/release-resortstaff-rerun1-1230-ea-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T10:50 UTC, build 6ab94712ee, jobs resortstaff-smoke, resortstaff-keep

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| resortstaff-smoke | 10:50 (18:50) | 13.8 | **FAIL** | FAIL: hollow repro: nobody hired on the bar of the first resort; reflect_call until [{"path":"","matches":"hire post=bar .* ok=True$"}]: answer "resortstaff: hire REFUSED object not found post=bar" unchanged for 402 s (sameMaxS 400)<br>PASS: 0 new script errors (max 0) | 1 | 1573.5/1310.4/2044.7 -> 2214.4/1856.8/1621.4 | - | timing: invalid (job FAIL: FAIL: hollow repro: nobody hired on the bar of the first resort; reflect_call until [{"path":"","matches":"hire post=bar; noise high; correctness-only tool ProbeSnap.CallSites); build: asi e883aacab3dd ts3native.asi.clouding-final-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: resortstaff-smoke failed (stopQueueOnFail): FAIL: hollow repro: nobody hired on the bar of the first resort; reflect_call until [{"path":"","matches":"hire post=bar .* ok=True$"}]: answer "resortstaff: hire REFUSED object not found post=bar" unchanged for 402 s (sameMaxS 400).

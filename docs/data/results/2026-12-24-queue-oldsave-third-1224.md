# Queue oldsave-third-1224 2026-12-24

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/oldsave-third-1224-2026-12-24.jsonl`.

## 2026-12-24T11:08 UTC, build 8f12100049, jobs oldsave-make-035, oldsave-load-035, oldsave-reload-035

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| oldsave-make-035 | 11:08 (19:08) | 4.2 | **FAIL** | FAIL: hollow repro: Gale SaveSm is not walking to the chair; sim_where until [{"path":"routing","equals":true}] not met in 20 s: {"x":1396.8399658203125,"routing":false,"z":1680.31005859375,"lot":"","interaction":"Freeze Solid","standing":true,"sim":"Gale SaveSm"}<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0, 1 known EA ignored) | 1 | 1864.6/1802.2/1750.6 -> 1925.4/1865.2/1721.4 | - | timing: invalid (job FAIL: FAIL: hollow repro: Gale SaveSm is not walking to the chair; sim_where until [{"path":"routing","equals":true}] not met ; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 3343d54dea6b ts3native.asi.rel035 ts3native 0.36.350-v035rc1 (log ok) [cut: full row in the jsonl] |
| oldsave-load-035 | 11:12 (19:12) | 0 | **N/A** | N/A: save oldsave-035 missing in Saves/ (copy it back, then rerun) | - | - | - | - |
| oldsave-reload-035 | 11:12 (19:12) | 0 | **N/A** | N/A: save oldsave-035-2 missing in Saves/ (copy it back, then rerun) | - | - | - | - |

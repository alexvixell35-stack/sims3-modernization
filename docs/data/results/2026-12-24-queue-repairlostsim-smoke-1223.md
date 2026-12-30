# Queue repairlostsim-smoke-1223 2026-12-24

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/repairlostsim-smoke-1223-2026-12-24.jsonl`.

## 2026-12-24T02:18 UTC, build 56d6214f23, jobs j-on, j-off

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| j-on | 02:18 (10:18) | 7.5 | PASS | repairlostsim-smoke-bp: PASS: steps done (no watch) (expected: repair runs, the save succeeds, the Sim is there after the reload)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0, 1 known EA ignored) | 0 | 1377.8/1258.5/1894.3 -> 2064.4/1952.4/1508.6 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi 21b88b27bac2 ts3native.asi.thirdfold1223t-steam167 ts3native 0.36.376-thirdfold1223t (log ok) [cut: full row in the jsonl] |
| j-off | 02:26 (10:26) | 4.4 | PASS | PASS: failed as expected (expectFail): FAIL: events not fired: log /^ts3fixes: desimsave: repaired sim=/ 0 lines (want >= 1)<br>repairlostsim-off-bp: PASS: steps done (no watch) (expected: no repair; the save is refused)<br>REPORT: first loads not judged by id: 1 (refill 0, born 1, deferred 0), fewer than stored 0<br>PASS: 0 new script errors (max 0, 1 known EA ignored) [cut: full row in the jsonl] | 0 | 1374.4/1261.4/1890.1 -> 1948.8/1827.3/1683.6 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 21b88b27bac2 ts3native.asi.thirdfold1223t-steam167 ts3native 0.36.376-thirdfold1223t (log ok) [cut: full row in the jsonl] |

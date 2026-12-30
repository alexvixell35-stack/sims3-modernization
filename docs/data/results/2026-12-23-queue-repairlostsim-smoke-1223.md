# Queue repairlostsim-smoke-1223 2026-12-23

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/repairlostsim-smoke-1223-2026-12-23.jsonl`.

## 2026-12-23T00:09 UTC, build 6cebebddbc, jobs j-on, j-off

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| j-on | 00:09 (08:09) | 6.3 | PASS | repairlostsim-smoke-bp: PASS: steps done (no watch) (expected: repair runs, the save succeeds, the Sim is there after the reload)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0, 1 known EA ignored) | 0 | 1363.5/1335.1/1894.9 -> 1983.6/1945.8/1450.7 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi c8b9bca54d13 ts3native.asi.secfold1223c-steam167/ts3native.asi.secfold1223d-steam167/ts3native.asi.secfold1223e-steam167 ts3native 0.36.375-secfold1223c (log ok) [cut: full row in the jsonl] |
| j-off | 00:16 (08:16) | 4.2 | PASS | PASS: failed as expected (expectFail): FAIL: events not fired: log /^ts3fixes: desimsave: repaired sim=/ 0 lines (want >= 1)<br>repairlostsim-off-bp: PASS: steps done (no watch) (expected: no repair; the save is refused)<br>REPORT: first loads not judged by id: 1 (refill 0, born 1, deferred 0), fewer than stored 0<br>PASS: 0 new script errors (max 0, 1 known EA ignored) [cut: full row in the jsonl] | 0 | 1350/1264.5/1896 -> 1928.5/1884.7/1639.2 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi c8b9bca54d13 ts3native.asi.secfold1223c-steam167/ts3native.asi.secfold1223d-steam167/ts3native.asi.secfold1223e-steam167 ts3native 0.36.375-secfold1223c (log ok) [cut: full row in the jsonl] |

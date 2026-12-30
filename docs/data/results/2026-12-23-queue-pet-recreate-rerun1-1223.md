# Queue pet-recreate-rerun1-1223 2026-12-23

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/pet-recreate-rerun1-1223-2026-12-23.jsonl`.

## 2026-12-23T00:26 UTC, build 24703e925c, jobs pet-recreate-dog-on, pet-recreate-dog-off

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| pet-recreate-dog-on | 00:26 (08:26) | 3.4 | **FAIL** | FAIL: step failed<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>REPORT: ErrorTrap correction lines (not a FAIL, data loss to review): 0 SimDescription Removed, 1 Destroyed: Sims3, 1 Out of World in ScriptError_LAPTOP-M15__12-23-2026__08-29-32__683F4E92.xml<br>PASS: 0 new script errors (max 0, 1 known EA ignored) | 1 | 1759/1722.7/1771.1 -> 1863.9/1700.7/1728.8 | - | timing: invalid (job FAIL: FAIL: step failed; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi b37a5a225d93 ts3native.asi.cfold1221-steam167/ts3native.asi.cfold1221b-steam167 ts3native 0.36.373-cfold1221 (log ok) [cut: full row in the jsonl] |
| pet-recreate-dog-off | 00:30 (08:30) | 3.3 | **FAIL** | FAIL: step failed<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>REPORT: ErrorTrap correction lines (not a FAIL, data loss to review): 0 SimDescription Removed, 2 Destroyed: Sims3, 2 Out of World in ScriptError_LAPTOP-M15__12-23-2026__08-33-18__15E62276.xml<br>PASS: 0 new script errors (max 0, 1 known EA ignored) | 1 | 1759.9/1662/1822.6 -> 1828.6/1604.8/1788 | - | timing: invalid (job FAIL: FAIL: step failed; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi b37a5a225d93 ts3native.asi.cfold1221-steam167/ts3native.asi.cfold1221b-steam167 ts3native 0.36.373-cfold1221 (log ok) [cut: full row in the jsonl] |

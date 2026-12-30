# Queue pet-recreate-rerun5-1223 2026-12-23

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/pet-recreate-rerun5-1223-2026-12-23.jsonl`.

## 2026-12-23T06:07 UTC, build 38bd647125, jobs pet-recreate-dog-on

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| pet-recreate-dog-on | 06:07 (14:07) | 5.2 | **FAIL** | FAIL: repro step reflect_get answer does not match /^[1-9]/: 0<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>REPORT: ErrorTrap correction lines (not a FAIL, data loss to review): 0 SimDescription Removed, 1 Destroyed: Sims3, 1 Out of World in ScriptError_LAPTOP-M15__12-23-2026__14-11-58__D460619D.xml<br>PASS: 0 new script errors (max 0, 1 known EA ignored) | 1 | 1745.1/1660/1816.9 -> 1799.4/1696.3/1679.2 | - | timing: invalid (job FAIL: FAIL: repro step reflect_get answer does not match /^[1-9]/: 0; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 9aa3072712c1 ts3native.asi.lostsim-petregex-1223c-steam167 ts3native 0.36.373-cfold1222d (log ok); ts3fixes tuning 8034981c6c43 ts3fixes.package.lostsim-petregex-1223c (expected game-copy/ts3fixes.package.lostsim-petregex-1223c) [cut: full row in the jsonl] |

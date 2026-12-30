# Queue pet-recreate-rerun6-1223 2026-12-23

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/pet-recreate-rerun6-1223-2026-12-23.jsonl`.

## 2026-12-23T06:59 UTC, build 813b7c43e4, jobs pet-recreate-dog-on

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| pet-recreate-dog-on | 06:59 (14:59) | 5.6 | **FAIL** | FAIL: repro step reflect_call answer does not match /petwait=0$/: farrebuild: state unseen=1 wake=1 tied=1 spot=7 waits=0 least=0 claims-woken=0 claim-failed=0 tied-lots=0 elders=0 old=0 claims=0 household-held=0 watched=0 short=0 late-throws=0 petwait=1<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>REPORT: ErrorTrap correction lines (not a FAIL [cut: full row in the jsonl] | 1 | 1730.1/1660.6/1438.5 -> 1874.6/1716.6/1288.3 | - | timing: invalid (job FAIL: FAIL: repro step reflect_call answer does not match /petwait=0$/: farrebuild: state unseen=1 wake=1 tied=1 spot=7 waits=; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 9aa3072712c1 ts3native.asi.lostsim-petregex-1223c-steam167 ts3native 0.36.373-cfold1222d (log ok) [cut: full row in the jsonl] |

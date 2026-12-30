# Queue recloud-slot-collide-rest-rerun4-1221 2026-12-21

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/recloud-slot-collide-rest-rerun4-1221-2026-12-21.jsonl`.

## 2026-12-21T04:43 UTC, build c16be4c6d0, jobs sv-save-epvenue-pending-slot

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-save-epvenue-pending-slot | 04:43 (12:43) | 13.2 | **FAIL** | FAIL: step failed<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>FAIL: never-allowed log lines: log /lot-limit: (?!needed-load )\S+ lot=0x\w+ / 1 lines (want <= 0)<br>REPORT: 0 script errors matching ^(?![\s\S]*(-- Exception --/#\d+: 0x))[\s\S]*Destroyed Object Found: Sims3\.Gameplay\.Actors\.Sim \(<br>REPORT: ErrorTrap correction lines (not a FAIL [cut: full row in the jsonl] | 1 | 1402.3/1241.8/1550.4 -> 1979.8/1929.6/1291.6 | - | timing: invalid (job FAIL: FAIL: step failed; FAIL: never-allowed log lines: log /lot-limit: (?!needed-load )\S+ lot=0x\w+ / 1 lines (want <= 0); noise medium; correctness-only tool ProbeSnap.CallSites) [cut: full row in the jsonl] |

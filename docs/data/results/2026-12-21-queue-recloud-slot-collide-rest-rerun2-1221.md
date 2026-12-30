# Queue recloud-slot-collide-rest-rerun2-1221 2026-12-21

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/recloud-slot-collide-rest-rerun2-1221-2026-12-21.jsonl`.

## 2026-12-21T01:59 UTC, build 79627c4aa5, jobs sv-save-epvenue-pending-slot

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-save-epvenue-pending-slot | 01:59 (09:59) | 13 | **FAIL** | FAIL: step failed<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>FAIL: never-allowed log lines: log /lot-limit: (?!needed-load )\S+ lot=0x\w+ / 1 lines (want <= 0)<br>REPORT: 0 script errors matching ^(?![\s\S]*(-- Exception --/#\d+: 0x))[\s\S]*Destroyed Object Found: Sims3\.Gameplay\.Actors\.Sim \(<br>REPORT: ErrorTrap correction lines (not a FAIL [cut: full row in the jsonl] | 1 | 1358.7/1259.1/1889 -> 1972.2/1913.9/1548 | - | timing: invalid (job FAIL: FAIL: step failed; FAIL: never-allowed log lines: log /lot-limit: (?!needed-load )\S+ lot=0x\w+ / 1 lines (want <= 0); noise medium; correctness-only tool ProbeSnap.CallSites) [cut: full row in the jsonl] |

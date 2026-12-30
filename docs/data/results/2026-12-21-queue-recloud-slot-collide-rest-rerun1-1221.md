# Queue recloud-slot-collide-rest-rerun1-1221 2026-12-21

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/recloud-slot-collide-rest-rerun1-1221-2026-12-21.jsonl`.

## 2026-12-21T01:10 UTC, build c7d1a99278, jobs sv-save-epvenue-pending-slot

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-save-epvenue-pending-slot | 01:10 (09:10) | 4.9 | **FAIL** | FAIL: hollow repro: the venue re-cloud had already ended before the save; value_check refused: change 1 (0 -> 1), want  <= 0<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>REPORT: 0 script errors matching ^(?![\s\S]*(-- Exception --/#\d+: 0x))[\s\S]*Destroyed Object Found: Sims3\.Gameplay\.Actors\.Sim \(<br>PASS: 0 new script errors (max 0) | 1 | 1459.3/1358.7/1889 -> 2022.3/1941.1/1684.4 | - | timing: invalid (job FAIL: FAIL: hollow repro: the venue re-cloud had already ended before the save; value_check refused: change 1 (0 -> 1), want  ; noise medium; correctness-only tool ProbeSnap.CallSites) [cut: full row in the jsonl] |

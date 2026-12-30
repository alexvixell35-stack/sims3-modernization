# Queue recloud-slot-collide-rest-rerun3-1221 2026-12-21

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/recloud-slot-collide-rest-rerun3-1221-2026-12-21.jsonl`.

## 2026-12-21T03:26 UTC, build e4078722c6, jobs sv-save-epvenue-pending-slot

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-save-epvenue-pending-slot | 03:26 (11:26) | 13.1 | **FAIL** | FAIL: step failed<br>FAIL: events not fired: log /ep-venue recloud lot=0x7D6F001A00D62480 (out/stays in: recloud: )/ 0 lines (want >= 1)<br>PASS: no forbidden log lines<br>REPORT: 0 script errors matching ^(?![\s\S]*(-- Exception --/#\d+: 0x))[\s\S]*Destroyed Object Found: Sims3\.Gameplay\.Actors\.Sim \(<br>REPORT: ErrorTrap correction lines (not a FAIL [cut: full row in the jsonl] | 1 | 1315.9/1238.3/1905.6 -> 1963.5/1908.1/1498.5 | - | timing: invalid (job FAIL: FAIL: step failed; FAIL: events not fired: log /ep-venue recloud lot=0x7D6F001A00D62480 (out/stays in: recloud: )/ 0 lin; noise medium; correctness-only tool ProbeSnap.CallSites) [cut: full row in the jsonl] |

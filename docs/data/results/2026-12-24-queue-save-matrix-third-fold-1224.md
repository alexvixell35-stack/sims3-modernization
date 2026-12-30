# Queue save-matrix-third-fold-1224 2026-12-24

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/save-matrix-third-fold-1224-2026-12-24.jsonl`.

## 2026-12-24T11:18 UTC, build 8f12100049, jobs bp-savematrix-third-fold

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-savematrix-third-fold | 11:18 (19:18) | 12.2 | **FAIL** | identical: FAIL<br>overwrite: PASS<br>back-to-back: PASS<br>unpaused: PASS<br>build-mode: PASS<br>verify-counters: PASS<br>== reload: paused: save all off, then all on; load each (two restarts): households match, 60 s at speed 3, game alive; FAIL only on ScriptErrors with ON that OFF does not have<br>reload off: reload: PASS<br>reload off: summary: 1 cases, 1 passed, 0 failed [cut: full row in the jsonl] | 1 | 1889.7/1766.8/1702.1 -> 1917/1666.3/1702.1 | - | timing: invalid (job FAIL: exit code 1; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 21b88b27bac2 ts3native.asi.thirdfold1223t-steam167 ts3native 0.36.376-thirdfold1223t (log ok) [cut: full row in the jsonl] |

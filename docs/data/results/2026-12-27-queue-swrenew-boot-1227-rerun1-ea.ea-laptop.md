# Queue swrenew-boot-1227-rerun1-ea 2026-12-27

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/swrenew-boot-1227-rerun1-ea-2026-12-27.jsonl`.

Machine: ea-laptop

## 2026-12-27T22:08 UTC, build 30dbfdb18, jobs snb-off, snb-on

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| snb-off | 22:08 (06:08) | 3.4 | PASS | nativegate-boot-off: PASS: steps done (no watch) (expected: no crash, MOD OFF line, notice shown line, PatchCounters answers)<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 2079.1/1727.2/1782.3 -> 2071.1/1731.8/1763.4 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi cca7e04dbe08 ts3native.asi.rc1219b-fold-1218-ea169/ts3native.asi.rc1219c-fold-1219-ea169/ts3native.asi.rc1219d-fold-1219-ea169/ts3native.asi.recloud-slot-cand-1219-ea169 ts3native 0.36.370-rc1219n (log ok) [cut: full row in the jsonl] | ea-laptop |
| snb-on | 22:12 (06:12) | 2.1 | PASS | nativegate-boot-on: PASS: steps done (no watch) (expected: fixes applied, PatchCounters answers)<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 1572.5/1319.2/2044.7 -> 1721.5/1411.6/2044.7 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi 7dc2d59e81f2 ts3native.asi.swrenew-null-1228-ea169 ts3native 0.36.376-followfold1224b (log ok) [cut: full row in the jsonl] | ea-laptop |

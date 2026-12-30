# Queue swrenew-boot-1227-ea 2026-12-27

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/swrenew-boot-1227-ea-2026-12-27.jsonl`.

Machine: ea-laptop

## 2026-12-27T19:45 UTC, build 33bf6bf41, jobs snb-off, snb-on

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| snb-off | 19:45 (03:45) | 3.5 | PASS | nativegate-boot-off: PASS: steps done (no watch) (expected: no crash, MOD OFF line, notice shown line, PatchCounters answers)<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 2067.1/1714.3/1792.6 -> 2060.6/1716.6/1779.8 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi cca7e04dbe08 ts3native.asi.rc1219b-fold-1218-ea169/ts3native.asi.rc1219c-fold-1219-ea169/ts3native.asi.rc1219d-fold-1219-ea169/ts3native.asi.recloud-slot-cand-1219-ea169 ts3native 0.36.370-rc1219n (log ok) [cut: full row in the jsonl] | ea-laptop |
| snb-on | 19:50 (03:50) | 1.6 | **FAIL** | FAIL: events not fired: log /^ts3native 0\.36\.376-followfold1224b / 0 lines (want >= 1)<br>PASS: 0 new script errors (max 0) | - | ? -> ? | - | timing: invalid (job FAIL: FAIL: events not fired: log /^ts3native 0\.36\.376-followfold1224b / 0 lines (want >= 1); noise high; correctness-only tool ProbeSnap.CallSites); build: asi b8ddeb05088d ts3native.asi.swrenew-null-1227-ea169 ts3native 0.36.376-followfold1224b [cut: full row in the jsonl] | ea-laptop |

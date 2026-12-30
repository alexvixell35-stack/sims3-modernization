# Queue swrenew-boot-prefix-1227-ea 2026-12-27

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/swrenew-boot-prefix-1227-ea-2026-12-27.jsonl`.

Machine: ea-laptop

## 2026-12-27T19:54 UTC, build 33bf6bf41, jobs snb-prefix

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| snb-prefix | 19:54 (03:54) | 5 | PASS | PASS: REPRODUCED: crashed as expected (expectCrash): 2026-12-27T19:56:17.000Z  ACCESS_VIOLATION reading address 0x00000000  at 0x00e54525 in Sims3Launcher.exe+0xa54525  stack: Sims3Launcher.exe, ts3native.asi<br>PASS: repro events fired<br>(crashed as expected) FAIL: game died at 19:56:38 (Sims3Launcher.exe process gone) | 0 | 1554.6/1310.1/2044.7 -> ? | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi cca7e04dbe08 ts3native.asi.rc1219b-fold-1218-ea169/ts3native.asi.rc1219c-fold-1219-ea169/ts3native.asi.rc1219d-fold-1219-ea169/ts3native.asi.recloud-slot-cand-1219-ea169 ts3native 0.36.370-rc1219n (log ok) [cut: full row in the jsonl] | ea-laptop |

# Queue clouded-sweep-sv-smoke-rerun1-1208-ea 2026-12-08

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/clouded-sweep-sv-smoke-rerun1-1208-ea-2026-12-08.jsonl`.

Machine: ea-laptop

## 2026-12-08T05:33 UTC, build e11848bf8, jobs sv-sweep-smoke-rerun1-1208-ea, sv-born-save-rerun1-1208-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| sv-sweep-smoke-rerun1-1208-ea | 05:33 (13:33) | 5.6 | **FAIL** | sweep 0x090800218A79BDF0: PASS census=equal objects=30/30 same=0 kept=0/0 tokens=28620 byref=0 ms=193.6 passes=3 pose=equal state=equal fields=361<br>sweep 0x6C11001BA64BDAF0: FAIL page-in recloud in lot=0x6C11001BA64BDAF0 census=equal objects=58/58 same=0 kept=0/0 tokens=28610 byref=0 ms=215.9 passes=3 pose=equal state=equal fields=545 unresolved=10 first 1:FFD200F61B064BA0:.: [cut: full row in the jsonl] | 1 | 1579.7/1329.5/2044.7 -> 2131.2/1824.1/1628.4 | - | timing: invalid (job FAIL: SOFT FAIL step 14 clouded_sweep: FAIL: repro step clouded_sweep answer does not match /FAIL 0 SKIP \d+ N/A \d+ not-reach; noise high; correctness-only tool ProbeSnap.CallSites); build: asi a2b7c4909dd2 ts3native.asi.clouded-n2j1208-ea169 ts3native 0.36.316-n2j1208e (log ok) [cut: full row in the jsonl] | ea-laptop |
| sv-born-save-rerun1-1208-ea | 05:39 (13:39) | 27.9 | **FAIL** | SOFT FAIL step 26 reflect_call: FAIL: repro step reflect_call answer does not match /cloudedborn: status left 0 .* manifests 0 unknown 0/: cloudedborn: status left 1 marks 1 ok 45 failed 2 refills 0 forced 40 manifests 1 unknown 0 differs 0 sitpending 0 checks 0<br>SOFT FAIL step 28 reflect_call: 06:07:11 FAIL: reflect_call until [{"path":"","equals":0}] not met in 1200 s: 1 [cut: full row in the jsonl] | 1 | 1547.8/1305.9/2044.7 -> 2190.7/1874.5/1584.3 | - | timing: invalid (job FAIL: SOFT FAIL step 26 reflect_call: FAIL: repro step reflect_call answer does not match /cloudedborn: status left 0 .* manif; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi a2b7c4909dd2 ts3native.asi.clouded-n2j1208-ea169 ts3native 0.36.316-n2j1208e (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: sv-born-save-rerun1-1208-ea failed (stopQueueOnFail): SOFT FAIL step 26 reflect_call: FAIL: repro step reflect_call answer does not match /cloudedborn: status left 0 .* manifests 0 unknown 0/: cloudedborn: status left 1 marks 1 ok 45 failed 2 refills 0 forced 40 manifests 1 unknown 0 differs 0 sitpending 0 checks 0 | SOFT FAIL step 29 reflect_call: FAIL: repro step reflect_call answer does not match /cloudedborn: status left 0 /: cloudedborn: status .

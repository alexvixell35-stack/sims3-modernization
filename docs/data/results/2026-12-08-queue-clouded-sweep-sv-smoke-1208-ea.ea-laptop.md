# Queue clouded-sweep-sv-smoke-1208-ea 2026-12-08

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/clouded-sweep-sv-smoke-1208-ea-2026-12-08.jsonl`.

Machine: ea-laptop

## 2026-12-08T05:02 UTC, build d085c6437, jobs sv-sweep-smoke-1208-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| sv-sweep-smoke-1208-ea | 05:03 (13:03) | 10.3 | **FAIL** | sweep 0x090800218A79BDF0: FAIL page-in stalled: no pagein line in 120 s<br>sweep 0x6C11001BA64BDAF0: FAIL page-in stalled: no pagein line in 120 s<br>summary: clouded-sweep Sunset Valley.world: lots 2 PASS 0 FAIL 2 SKIP 0 N/A 0 not-reached 0 budget ok rewound 0 rewind-fails 0 tainted-possible 0 rewind off (rewind-spike.exe missing (tools\harness\rewind\build.cmd)) [cut: full row in the jsonl] | 1 | 1509.4/1259.4/2044.7 -> 2149.8/1840.2/1628.8 | - | timing: invalid (job FAIL: SOFT FAIL step 14 clouded_sweep: FAIL: repro step clouded_sweep answer does not match /FAIL 0 SKIP \d+ N/A \d+ not-reach; noise high; correctness-only tool ProbeSnap.CallSites); build: asi a2b7c4909dd2 ts3native.asi.clouded-n2j1208-ea169 ts3native 0.36.316-n2j1208e (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: sv-sweep-smoke-1208-ea failed (stopQueueOnFail): sweep 0x090800218A79BDF0: FAIL page-in stalled: no pagein line in 120 s | sweep 0x6C11001BA64BDAF0: FAIL page-in stalled: no pagein line in 120 s | SOFT FAIL step 14 clouded_sweep: FAIL: repro step clouded_sweep answer does not match /FAIL 0 SKIP \d+ N/A \d+ not-reached 0 budget ok/: clouded-sweep: clouded-sweep Sunset Valley.world: lots 2 PASS 0 FAIL 2 SKIP 0 N/A 0 not-reached 0 budget ok rewound.

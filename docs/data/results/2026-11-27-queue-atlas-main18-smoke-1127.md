# Queue atlas-main18-smoke-1127 2026-11-27

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/atlas-main18-smoke-1127-2026-11-27.jsonl`.

## 2026-11-27T04:47 UTC, build f27c67d95, jobs atlas-main18-smoke-strip

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-main18-smoke-strip | 04:47 (12:47) | 5.6 | **FAIL** | FAIL: hollow repro: atlas.asi never set the rebase internal-call flag, or not every group is final (Groups ready 3) or a script boot still waits (boundless-atlas docs/031 §16.2; atlas.log: 'atlas:icalls ready 3' and 'atlas:ready ... decided' lines; atlas.log: no 'atlas:icalls rebase:' line; look for 'atlas:icalls ... waiting' or SKIP) [cut: full row in the jsonl] | 1 | 1362.2/1209.9/1800.7 -> 1368.7/1288.3/1738.4 | - | timing: invalid (job FAIL: FAIL: hollow repro: atlas.asi never set the rebase internal-call flag, or not every group is final (Groups ready 3) or a; noise high; correctness-only tool ProbeSnap.CallSites); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b) [cut: full row in the jsonl] |

Stopped: atlas-main18-smoke-strip failed (stopQueueOnFail): FAIL: hollow repro: atlas.asi never set the rebase internal-call flag, or not every group is final (Groups ready 3) or a script boot still waits (boundless-atlas docs/031 §16.2; atlas.log: 'atlas:icalls ready 3' and 'atlas:ready ... decided' lines; atlas.log: no 'atlas:icalls rebase:' line; look for 'atlas:icalls ... waiting' or SKIP); reflect_call until [{"path":"rebase","equals":true},{"path":"r.

## 2026-11-27T04:56 UTC, build f27c67d95, jobs atlas-main18-smoke-strip

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-main18-smoke-strip | 04:56 (12:56) | 4.4 | **FAIL** | FAIL: hollow repro: atlas.asi never set the rebase internal-call flag, or not every group is final (Groups ready 3) or a script boot still waits (boundless-atlas docs/031 §16.2; atlas.log: 'atlas:icalls ready 3' and 'atlas:ready ... decided' lines; atlas.log: no 'atlas:icalls rebase:' line; look for 'atlas:icalls ... waiting' or SKIP) [cut: full row in the jsonl] | 1 | 1357.7/1209.1/1550.4 -> 1362.7/1285.3/1486.7 | - | timing: invalid (job FAIL: FAIL: hollow repro: atlas.asi never set the rebase internal-call flag, or not every group is final (Groups ready 3) or a; noise high; correctness-only tool ProbeSnap.CallSites); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b) [cut: full row in the jsonl] |

Stopped: atlas-main18-smoke-strip failed (stopQueueOnFail): FAIL: hollow repro: atlas.asi never set the rebase internal-call flag, or not every group is final (Groups ready 3) or a script boot still waits (boundless-atlas docs/031 §16.2; atlas.log: 'atlas:icalls ready 3' and 'atlas:ready ... decided' lines; atlas.log: no 'atlas:icalls rebase:' line; look for 'atlas:icalls ... waiting' or SKIP); reflect_call until [{"path":"rebase","equals":true},{"path":"r.

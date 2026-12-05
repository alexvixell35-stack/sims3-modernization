# Queue atlas-p0-load-p0fix-1127 2026-11-27

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/atlas-p0-load-p0fix-1127-2026-11-27.jsonl`.

## 2026-11-27T04:09 UTC, build bed77cfb2, jobs atlas-p0-4096

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-p0-4096 | 04:09 (12:09) | 4.5 | **FAIL** | atlas-p0-load-thing-4096: PASS: steps done (no watch) (expected: in_world within 10 min (the step time is the load time); 2 min of camera poses over the origin quadrant and the three far corners with the game still alive; no script error)<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0, 1 known EA ignored) [cut: full row in the jsonl] | 0 | 1353.5/1205.3/1905.6 -> 1806.2/1647.7/1737 | - | timing: invalid (job FAIL: FAIL: atlas.log log rules: extraAsi log /^config probe: \[Config\] SceneQuadTree / 0 lines (want >= 1); noise high; correctness-only tool ProbeSnap.CallSites); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b) [cut: full row in the jsonl] |

## 2026-11-27T04:16 UTC, build bed77cfb2, jobs atlas-p0-4096

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-p0-4096 | 04:16 (12:16) | 4.7 | **FAIL** | atlas-p0-load-thing-4096: PASS: steps done (no watch) (expected: in_world within 10 min (the step time is the load time); 2 min of camera poses over the origin quadrant and the three far corners with the game still alive; no script error)<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0, 1 known EA ignored) [cut: full row in the jsonl] | 0 | 1357.5/1212.4/1900.3 -> 1716.9/1649.6/1734 | - | timing: invalid (job FAIL: FAIL: atlas.log log rules: extraAsi log /^config probe: \[Config\] SceneQuadTree / 0 lines (want >= 1); noise high; correctness-only tool ProbeSnap.CallSites); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b) [cut: full row in the jsonl] |

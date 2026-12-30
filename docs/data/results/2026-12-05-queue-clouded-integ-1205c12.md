# Queue clouded-integ-1205c12 2026-12-05

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/clouded-integ-1205c12-2026-12-05.jsonl`.

## 2026-12-05T22:20 UTC, build de881a5c8, jobs sv-rewind-c1205c12-a, sv-rewind-c1205c12-b, sv-smoke-c1205c, ol-timeportal-lastlots-1205-c1205c, bp-publicroom-lastlots-1205-c1205c, sv-rhaway-prosports-c1205c, sv-rhaway-sp-c1205c, mh-lane-d-alarms-c1205c, bp-lane-d-alarms-c1205c, sv-lane-d-alarms-c1205c, sv-recloud-laneb-c1205c, ip-recloud-houseboat-laneb-c1205c, sv-clouded-hhplan-c1205c, hb-unit-recloud-c1205c, hb-unit-recloud-npc-c1205c, bp-clouded-npchome-1205-c1205c, sv-clouded-npchome-1205-c1205c, dv-generic-cloud-1205-c1205c, mv-generic-cloud-1205-c1205c, lp-generic-cloud-1205-c1205c, st-generic-cloud-1205-c1205c, mh-generic-cloud-1205-c1205c, bp-generic-cloud-1205-c1205c, sv-cc-generic-cloud-1205-c1205c, sv-sweep-smoke-c1205c, sv-clouded-sweep-c1205c, bp-clouded-sweep-c1205c

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-rewind-c1205c12-a | 22:20 (06:20) | 3.9 | **FAIL** | PASS: profile 2 min, seed 1205 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->2, owspread_types_run 0->40, stuckcheckasync_queued 0->158, stuckcheckasync_run 0->158, etspread_passes 0->1, stuckcheck_noplan 0->58, stuckcheck_notstuck 0->63, stuckcheck_rearmed 0->29, stuckcheck_reset 0->2<br>PASS: repro events fired [cut: full row in the jsonl] | 0 | 1794.8/1706.9/1791.9 -> 1876.1/1813.3/1759.4 | - | timing: invalid (job VOID: runInvalid: noisy machine (other CPU 11.3% >= 10%); noise high; heavy tool samplers); build: asi 7d84d5d90bb8 native.clouded-integ-1205c10 ts3native 0.36.312-c1205c10 (log ok); ts3fixes tuning c8ae8183bf1c ts3fixes.clouded-integ-1205c12 (expected game-copy/ts3fixes.package.clouded-integ-1205c12); start: fresh (98 s) [cut: full row in the jsonl]<br>sim ms/s 103.3; p99 <50 ms, p99.9 83, max 281, >=300 0, >=1000 0 (0.8 min) |

rewind: 0 of 1 planned jobs started from a rewind, 0 refused, 0 failed (fresh load instead); ~0 min saved vs fresh starts (98 s each: mean of this run's 1 fresh starts)

Stopped: sv-rewind-c1205c12-a failed (stopQueueOnFail): FAIL: rewindRequire snapshot: skipped: rewind-spike.exe older than tools\harness\rewind\rewind-spike.cpp or its headers: run tools\harness\rewind\build.cmd.

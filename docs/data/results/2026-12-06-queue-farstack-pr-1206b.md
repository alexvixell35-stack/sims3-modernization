# Queue farstack-pr-1206b 2026-12-06

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/farstack-pr-1206b-2026-12-06.jsonl`.

## 2026-12-06T13:10 UTC, build 29f26cd6, jobs bp-farstack4b-objects

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-farstack4b-objects | 13:10 (21:10) | 30.8 | PASS | PASS: farobj-exposure: profile 4 min, first window after load<br>PASS: farobj-zombie-wake: profile 3 min, first window after load<br>PASS: farobj-season-puddle-wake: profile 3 min, first window after load<br>ts3fixes activity: farobjExclOther 0->3749, farSidecarHistory 0->512, farobjLight 0->612, farHoldParks 0->671, farobjBlock 0->117, farobjBlockThread 0->69, farobjPassUsMax 0->3472 [cut: full row in the jsonl] | 0 | 2270.1/2043.9/1458.4 -> 2528.5/2242.2/1195.1 | - | timing: invalid (farobj-exposure: noise medium; farobj-zombie-wake: noise medium; farobj-season-puddle-wake: noise medium); build: asi ceaed89221a6 not in DB ts3native 0.36.311-m1203m (log ok); ts3fixes tuning ce43e60270b1 not in DB (expected game-copy/farstack-pr-1206b/ts3fixes.package); noise: medium (GPU 3D others 14.3%); others on game CPUs 1.4%; clock avg/min 4763/4498 MHz [cut: full row in the jsonl]<br>farobj-exposure: sim ms/s 60.3; p99 <50 ms, p99.9 <50, max 71, >=300 0, >=1000 0 (2.2 min)<br>farobj-zombie-wake: sim ms/s 63.8; p99 <50 ms, p99.9 <50, max 84, >=300 0, >=1000 0 (0.6 min)<br>farobj-season-puddle-wake: sim ms/s 74.3; p99 <50 ms, p99.9 <50, max 60, >=300 0, >=1000 0 (1.0 min) |

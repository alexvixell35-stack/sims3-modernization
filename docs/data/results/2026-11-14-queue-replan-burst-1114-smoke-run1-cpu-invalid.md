# Queue replan-burst-1114-smoke 2026-11-14

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/replan-burst-1114-smoke-2026-11-14.jsonl`.

## 2026-11-14T00:35 UTC, build b53dc4a6, jobs smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| smoke | 00:35 (08:35) | 11.9 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: idlememo_skipped 0->6, stuckcheckasync_run 0->397, stuckcheckasync_queued 0->397, stuckcheckasync_maxdepth 0->3, idlememo_capped 0->243, stuckcheckasync_maxwait_simsec 0->681, owchain_alarms 0->5, owspread_types_run 0->100, etspread_passes 0->1, stuckcheck_noplan 0->370, stuckcheck_notstuck 0->21, stuckcheck_rearmed 0->7; erro | 0 | 2141/1846.7/1622.5 -> 2201.1/2035.9/1410.7 | asyncStarted +5917, asyncRefused +206, asyncCollected +5905, asyncDropped +9, asyncUs +162175386, asyncMaxUs +498854, asyncPumpUs +18877872, asyncPumpWaits +15276, asyncRefusedM1Pending +178, asyncSkipped +2, asyncBackoffs +33, asyncQueueMax +10 | timing: invalid (noise medium); build: asi f3d79d0f643a ts3native.asi.replanlog-1114 ts3native 0.36.256-replanlog1 (log ok); ts3fixes tuning 0373884c6b0f ts3fixes.package.rc1111e/ts3fixes.package.rel0211b/ts3fixes.package.replanlog-1114 (expected game-copy/ts3fixes.package.replanlog-1114); noise: medium (other apps 13.5% of game CPUs); others on game CPUs 13.5%; clock avg/min 4214/4168 MHz; measur |

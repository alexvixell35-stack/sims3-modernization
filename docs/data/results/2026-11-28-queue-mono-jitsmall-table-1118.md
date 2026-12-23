# Queue mono-jitsmall-table-1118 2026-11-28

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/mono-jitsmall-table-1118-2026-11-28.jsonl`.

## 2026-11-28T23:59 UTC, build 3fd078bbd, jobs bp-jitsmall-table

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-jitsmall-table | 23:59 (07:59) | 12 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: idlememo_capped 0->156, idlememo_skipped 0->16, bouncerskip_skipped 0->7340, owchain_alarms 0->4, owspread_types_run 0->80, stuckcheckasync_queued 0->318, stuckcheckasync_run 0->317, etspread_passes 0->1, stuckcheck_noplan 0->198, stuckcheck_notstuck 0->56, stuckcheck_rearmed 0->60, stuckcheck_reset 0->15 [cut: full row in the jsonl] | 0 | 1764/1658.4/1824.1 -> 3058.3/2988.2/422 | asyncStarted +8887, asyncRefused +277, asyncCollected +8880, asyncDropped +5, asyncUs +127759874, asyncMaxUs +292898, asyncPumpUs +12080350, asyncPumpWaits +2970, asyncRefusedM1Pending +68, asyncSkipped +2, asyncBackoffs +16, asyncQueueMax +11 | timing: invalid (noise high; heavy tool samplers); build: asi d5f84cae161e ts3native.asi.sweep5-1128 ts3native 0.36.308-sweep5 (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: high (other apps 18.0% of game CPUs); others on game CPUs 18.0%; clock avg/min 4086/3867 MHz; mono-jitsmall C1 table grow [cut: full row in the jsonl]<br>sim ms/s 161.4; p99 71 ms, p99.9 133, max 292, >=300 0, >=1000 0 (8.8 min) |

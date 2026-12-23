# Queue player-baseline-smoke-1205 2026-12-05

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/player-baseline-smoke-1205-2026-12-05.jsonl`.

## 2026-12-05T07:08 UTC, build 46271f0fd, jobs sv-player-baseline-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-player-baseline-smoke | 07:08 (15:08) | 3.8 | PASS | PASS: soak 2 min, watchdog quiet<br>ts3fixes activity: owchain_alarms 0->1, owspread_types_run 0->20, stuckcheckasync_queued 0->102, stuckcheckasync_run 0->102, etspread_passes 0->1, stuckcheck_noplan 0->66, stuckcheck_notstuck 0->17, stuckcheck_rearmed 0->13, stuckcheck_reset 0->1<br>PASS: repro events fired | 0 | 1772/1771/1800.2 -> 1891.3/1902/1728.2 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi 940b55b8f8d1 not in DB ts3native 0.36.311-m1203m (log ok); ts3fixes tuning 06551ce1f187 not in DB (expected game-copy/ts3fixes.package.clouded-integ-1205); noise: high (other apps 36.8% of game CPUs); others on game CPUs 36.8%; clock avg/min 3860/3481 MHz [cut: full row in the jsonl] |

## 2026-12-05T07:24 UTC, build 2060c9ab6, jobs sv-player-baseline-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-player-baseline-smoke | 07:24 (15:24) | 4.2 | PASS | PASS: soak 2 min, watchdog quiet<br>ts3fixes activity: owchain_alarms 0->1, owspread_types_run 0->20, stuckcheckasync_queued 0->100, stuckcheckasync_run 0->100, etspread_passes 0->1, stuckcheck_noplan 0->52, stuckcheck_notstuck 0->30, stuckcheck_rearmed 0->16, stuckcheck_reset 0->1<br>PASS: repro events fired | 0 | 1743.7/1741.2/1808.6 -> 1872.9/1869.7/1730.8 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi 940b55b8f8d1 not in DB ts3native 0.36.311-m1203m (log ok); ts3fixes tuning 06551ce1f187 not in DB (expected game-copy/ts3fixes.package.clouded-integ-1205); noise: high (other apps 40.2% of game CPUs, NOT comparable (load or clock)); others on game CPUs 40.2%; clock avg/min 3574/3227 MHz [cut: full row in the jsonl] |

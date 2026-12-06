# Queue cp12-jgpurge-correct-1123 2026-11-23

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/cp12-jgpurge-correct-1123-2026-11-23.jsonl`.

## 2026-11-23T13:33 UTC, build 9ee2fa29f, jobs bp-cp12-jgpurge

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-cp12-jgpurge | 13:33 (21:33) | 0 | **FAIL** | FAIL: UNKNOWN: no ts3native.log copy, log rules not checked<br>FAIL: events not fired: watchdogs missing; log /^ts3native 0\.36\.299-m1123 / 0 lines (want >= 1); log /^ts3fixes: settings on: (.*, )?kJungleGymExitQueue(, /$)/ 0 lines (want >= 1)<br>PASS: 0 new script errors (max 0) | - | ? -> ? | - | timing: invalid (job FAIL: FAIL: UNKNOWN: no ts3native.log copy, log rules not checked; FAIL: events not fired: watchdogs missing; log /^ts3native ; noise unknown); [est 13-15 min] Bridgeport, one load, 10 min seed 12345, release defaults, repro junglegymexitqueue-check (pure decision check with controls, read-only). Switch read-back via the settings-on line [cut: full row in the jsonl] |

## 2026-11-23T13:51 UTC, build 9ee2fa29f, jobs bp-cp12-jgpurge

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-cp12-jgpurge | 13:51 (21:51) | 12.1 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->4, owspread_types_run 0->80, stuckcheckasync_queued 0->296, stuckcheckasync_run 0->296, etspread_passes 0->1, stuckcheck_noplan 0->232, stuckcheck_notstuck 0->32, stuckcheck_rearmed 0->35, stuckcheck_reset 0->7<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0) | 0 | 1823.4/1699.8/1809.8 -> 2013.7/1917.7/1603.2 | - | timing: invalid (noise medium); build: asi caf11528c2fb ts3native.asi.m1123 ts3native 0.36.299-m1123 (log ok); ts3fixes tuning a87ca5e8fee9 ts3fixes.package.m1123/ts3fixes.package.cp12-jgpurge-1123 (expected game-copy/ts3fixes.package.cp12-jgpurge-1123); noise: medium (other apps 24.0% of game CPUs); others on game CPUs 24.0%; clock avg/min 4048/3805 MHz; [est 13-15 min] Bridgeport, one load [cut: full row in the jsonl]<br>sim ms/s 162.5; p99 68 ms, p99.9 138, max 288, >=300 0, >=1000 0 (6.1 min) |

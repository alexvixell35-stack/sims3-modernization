# Queue heapcall-monojit-off-1126-m1126b 2026-11-26

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/heapcall-monojit-off-1126-m1126b-2026-11-26.jsonl`.

## 2026-11-26T11:38 UTC, build 983b98100, jobs bp-heapcall-monojit-off

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-heapcall-monojit-off | 11:38 (19:38) | 11.4 | **CRASH** | FAIL: profile 10 min, seed 12345 (rng-compare.ts)<br>FAIL: game died at 11:48:07 (agent not answering for 60 s (heartbeat frozen))<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 1 | 1739.2/1637/1733.9 -> 1934/1825.1/1590.2 | - | timing: invalid (job VOID: runInvalid: noisy machine (others 28.0% of game CPUs); crash or abort (no "done; game alive"); noise high); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b); noise: high (other apps 30.1% of game CPUs); others on game CPUs 30.1% [cut: full row in the jsonl]<br>sim ms/s 160.5; p99 73 ms, p99.9 138, max 218, >=300 0, >=1000 0 (3.6 min) |

## 2026-11-26T12:07 UTC, build c6acf5561, jobs bp-heapcall-monojit-off

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-heapcall-monojit-off | 12:07 (20:07) | 14.7 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->4, owspread_types_run 0->80, stuckcheckasync_queued 0->264, stuckcheckasync_run 0->263, etspread_passes 0->1, stuckcheck_noplan 0->207, stuckcheck_notstuck 0->25, stuckcheck_rearmed 0->25, stuckcheck_reset 0->7<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1748.9/1648.4/1696.4 -> 2034.5/1859.5/1443.3 | - | timing: invalid (job VOID: runInvalid: noisy machine (others 31.0% of game CPUs); noise high); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b); noise: high (other apps 32.0% of game CPUs); others on game CPUs 32.0%; clock avg/min 3774/3087 MHz [cut: full row in the jsonl]<br>sim ms/s 165.4; p99 79 ms, p99.9 151, max 287, >=300 0, >=1000 0 (8.8 min) |

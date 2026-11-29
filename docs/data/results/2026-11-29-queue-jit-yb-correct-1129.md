# Queue jit-yb-correct-1129 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/jit-yb-correct-1129-2026-11-29.jsonl`.

## 2026-11-29T01:07 UTC, build b39cb961b, jobs bp-yb-on-m2, bp-yb-off-m2, sv-yb-on-m2, sv-yb-off-m2, ip-yb-on-m2, bp-yb-on-m1, bp-yb-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-yb-on-m2 | 01:07 (09:07) | 17.4 | **FAIL** | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 11:53 +824 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>FAIL: events not fired: log /^OK   mono jit yield bodies \(docs/537 .{1,2}36\): YieldBodies=1, \d+ rows [cut: full row in the jsonl] | 0 | 1930.1/1820.9/1767.1 -> 2046/1812.9/1645.8 | - | timing: invalid (job FAIL: FAIL: events not fired: log /^OK   mono jit yield bodies \(docs/537 .{1,2}36\): YieldBodies=1, \d+ rows; region code onl; noise medium); build: asi ff2f310e49b7 ts3native.asi.jit-yieldbodies-1129 ts3native 0.36.308-yb1129 (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128) [cut: full row in the jsonl]<br>sim ms/s 45.0; p99 599 ms, p99.9 1364, max 1558, >=300 101, >=1000 2 (4.6 min) |

Stopped: bp-yb-on-m2 failed (stopQueueOnFail): FAIL: events not fired: log /^OK   mono jit yield bodies \(docs/537 .{1,2}36\): YieldBodies=1, \d+ rows; region code only/ 0 lines (want >= 1).

## 2026-11-29T01:30 UTC, build b39cb961b, jobs bp-yb-on-m2, bp-yb-off-m2, sv-yb-on-m2, sv-yb-off-m2, ip-yb-on-m2, bp-yb-on-m1, bp-yb-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-yb-on-m2 | 01:30 (09:30) | 17.6 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 11:53 +769 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1933.7/1863.1/1754.4 -> 2132.1/1899.3/1556 | - | timing: invalid (noise medium); build: asi 58de431d3077 ts3native.asi.jit-yieldbodies-1129b ts3native 0.36.308-yb1129b (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: medium (other CPUs 52.2% busy); others on game CPUs 0.2% (apps; incl. kernel 8.3%); clock avg/min 4101/3988 MHz [cut: full row in the jsonl]<br>sim ms/s 42.6; p99 592 ms, p99.9 1024, max 1304, >=300 161, >=1000 3 (7.7 min) |
| bp-yb-off-m2 | 01:48 (09:48) | 17.5 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 11:53 +813 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1968.4/1862.2/1733.1 -> 2147.3/1915.6/1538.4 | - | timing: invalid (noise medium); build: asi 58de431d3077 ts3native.asi.jit-yieldbodies-1129b ts3native 0.36.308-yb1129b (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: medium (other CPUs 57.3% busy); others on game CPUs 0.3% (apps; incl. kernel 7.6%); clock avg/min 4087/3897 MHz [cut: full row in the jsonl]<br>sim ms/s 47.9; p99 611 ms, p99.9 1408, max 1775, >=300 111, >=1000 3 (4.8 min) |
| sv-yb-on-m2 | 02:05 (10:05) | 17.1 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 09:48 +895 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1850.5/1750.5/1830.4 -> 1938.1/1701.6/1718.2 | - | timing: valid-single; build: asi 58de431d3077 ts3native.asi.jit-yieldbodies-1129b ts3native 0.36.308-yb1129b (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: low; others on game CPUs 0.2% (apps; incl. kernel 7.3%); clock avg/min 4093/3932 MHz; [est 15 min] [MonoJit] YieldBodies=1 (docs/537 §36) ON [cut: full row in the jsonl]<br>sim ms/s 39.1; p99 622 ms, p99.9 906, max 1682, >=300 217, >=1000 2 (5.5 min) |
| sv-yb-off-m2 | 02:23 (10:23) | 17 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 09:48 +907 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1884.8/1785/1798.9 -> 1982.6/1747.4/1682.9 | - | timing: valid-single; build: asi 58de431d3077 ts3native.asi.jit-yieldbodies-1129b ts3native 0.36.308-yb1129b (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: low; others on game CPUs 0.1% (apps; incl. kernel 6.6%); clock avg/min 4112/4046 MHz [cut: full row in the jsonl]<br>sim ms/s 39.3; p99 583 ms, p99.9 1093, max 1940, >=300 206, >=1000 3 (5.6 min) |

## 2026-11-29T02:43 UTC, build b39cb961b, jobs bp-yb-on-m1, bp-yb-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## ip-yb-on-m2: CANCELLED (no data)

Stopped 2026-11-29 10:45 PHT by PID (queue 63600, TS3W 9080) via track.ts stop on Rodney's call: the multi-world cut drops IP for yb (Mode=2 verifies per call on BP and SV, both PASS). The job logged nothing after the agent answered at 02:41 (a silent stall on IP, cause not triaged). Results are ignored; remaining jobs bp-yb-on-m1 and bp-yb-reload run as `--only`.
| bp-yb-on-m1 | 02:43 (10:43) | 12.2 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->4, owspread_types_run 0->80, stuckcheckasync_queued 0->315, stuckcheckasync_run 0->314, etspread_passes 0->1, stuckcheck_noplan 0->209, stuckcheck_notstuck 0->61, stuckcheck_rearmed 0->43, stuckcheck_reset 0->7<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1810.6/1712.9/1828.9 -> 2064/1996.1/1435.7 | - | timing: invalid (noise medium); build: asi 58de431d3077 ts3native.asi.jit-yieldbodies-1129b ts3native 0.36.308-yb1129b (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: medium (other CPUs 58.0% busy); others on game CPUs 0.3% (apps; incl. kernel 8.4%); clock avg/min 4061/3877 MHz [cut: full row in the jsonl]<br>sim ms/s 158.6; p99 68 ms, p99.9 128, max 293, >=300 0, >=1000 0 (6.3 min) |

Paused after bp-yb-on-m1 (AI usage 5h - | 7d 80% (reset 14:00 PHT) | read 4 min ago); resume with `--from bp-yb-reload`.

## 2026-11-29T03:15 UTC, build 076ff8946, jobs bp-yb-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-yb-reload | 03:15 (11:15) | 2.4 | PASS | == reload: paused: save all off, then all on; load each (two restarts): households match, 60 s at speed 3, game alive; FAIL only on ScriptErrors with ON that OFF does not have<br>reload: PENDING (reload commands above)<br>summary: 0 cases, 0 passed, 0 failed, pending: reload<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1805.2/1701.2/1826.4 -> 1829.5/1601.3/1826.4 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi 4b4735ab4068 ts3native.asi.jit-yieldbodies-1129c ts3native 0.36.308-yb1129c (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: high (other apps 16.1% of game CPUs); others on game CPUs 16.1%; clock avg/min 4086/4057 MHz [cut: full row in the jsonl] |

## bp-yb-reload 11:18 PHT: HOLLOW PASS (no data)

The save-matrix reload case printed `reload: PENDING` and `summary: 0 cases` (the two restarts never ran): queue.ts ran the restarts only for `saveMatrix.fixes: "shipped"` jobs and rowed a plain `run.matrix` reload job PASS. Fixed in queue.ts (restarts for any matrix job whose run left the reload PENDING); rerun below.

## 2026-11-29T03:19 UTC, build 076ff8946, jobs bp-yb-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## 2026-11-29T03:20 UTC, build 076ff8946, jobs bp-yb-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-yb-reload | 03:20 (11:20) | 8.3 | PASS | == reload: paused: save all off, then all on; load each (two restarts): households match, 60 s at speed 3, game alive; FAIL only on ScriptErrors with ON that OFF does not have<br>reload off: reload: PASS<br>reload off: summary: 1 cases, 1 passed, 0 failed<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1812.3/1715.7/1832.3 -> 1834.9/1610.6/1832.3 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi 4b4735ab4068 ts3native.asi.jit-yieldbodies-1129c ts3native 0.36.308-yb1129c (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: high (other apps 19.3% of game CPUs); others on game CPUs 19.3%; clock avg/min 4086/3698 MHz [cut: full row in the jsonl] |

# Queue dalexlol-hotpaths-correct-1129-i669 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/dalexlol-hotpaths-correct-1129-i669-2026-11-29.jsonl`.

## 2026-11-29T10:38 UTC, build 525a43a85, jobs ip-hotpaths-correct, ip-hotpaths-natural

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| ip-hotpaths-correct | 10:38 (18:38) | 24.7 | PASS | PASS: minirelset-check: profile 2 min, first window after load<br>PASS: nearestlotlazy-check: profile 3 min, reused session (#1 since load)<br>PASS: stucktaskflag-check: profile 2 min, reused session (#2 since load)<br>PASS: watchdogbusydefer-check: profile 2 min, reused session (#3 since load)<br>PASS: ip-school-run-safespot-nospot-loop: profile loop cap reached: 0 events after 9.7 min [cut: full row in the jsonl] | 0 | 1726.8/1662.4/1804.3 -> 1756.3/1690.7/1777.3 | - | timing: invalid (minirelset-check: job VOID: runInvalid: noisy machine (others 12.7% of game CPUs); noise high; nearestlotlazy-check: job VOID: runInvalid: noisy machine (others 17.4% of game CPUs); noise high; stucktaskflag-check: job VOID: runInvalid: noisy machine (others 24.4% of game CPUs); noise high; watchdogbusydefer-check: job VOID: runInvalid: noisy machine (others 34.3% of game CPUs) [cut: full row in the jsonl]<br>minirelset-check: sim ms/s 154.5; p99 61 ms, p99.9 135, max 208, >=300 0, >=1000 0 (0.5 min)<br>nearestlotlazy-check: sim ms/s 149.7; p99 77 ms, p99.9 172, max 467, >=300 1, >=1000 0 (2.2 min)<br>stucktaskflag-check: sim ms/s 129.2; p99 56 ms, p99.9 141, max 231, >=300 0, >=1000 0 (1.4 min)<br>watchdogbusydefer-check: sim ms/s 140.7; p99 72 ms, p99.9 165, max 212, >=300 0, >=1000 0 (1.4 min)<br>ip-school-run-safespot-nospot-loop: sim ms/s off 155.1 / on 148.0 (on - off -7.1, -4.6%); off: p99 252 ms, p99.9 369, max 369, >=300 2, >=1000 0 (0.2 min); on: p99 250 ms, p99.9 354, max 354, >=300 2, >=1000 0 (0.1 min) |

Paused after ip-hotpaths-correct (AI usage 5h - | 7d 86% (reset 14:00 PHT) | read 10 min ago); resume with `--from ip-hotpaths-natural`.

A/B summary of this run (sim ms/s = script + route + animPose + locomotion, arm-ms.ts; hitches per 10 min over the same arms, hitch-ab.ts):

- dalexlol-hotpaths-correct-1129-i669-ip-hotpaths-correct-ip-school-run-safespot-nospot-loop: sim ms/s off 155.1 / on 148.0, on - off -7.1 (-4.6%); >=300 ms per 10 min off 120.0 / on 150.0, >=1000 off 0.0 / on 0.0 (1 off, 1 on run)

## 2026-11-29T11:27 UTC, build 525a43a85, jobs ip-hotpaths-natural

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| ip-hotpaths-natural | 11:27 (19:27) | 17.5 | PASS | PASS: profile 15 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: safespotnospot_recorded 0->2, stucktaskflag_other_tasks 0->44, minirelset_ours 0->3822, owchain_alarms 0->9, owspread_types_run 0->180, stuckcheckasync_queued 0->431, stuckcheckasync_run 0->431, etspread_passes 1->1, stuckcheck_noplan 0->385, stuckcheck_notstuck 0->24, stuckcheck_rearmed 0->20, stuckcheck_reset 0->3 [cut: full row in the jsonl] | 0 | 1674.5/1612.7/1822.3 -> 1754.1/1699.2/1792.2 | - | timing: invalid (noise medium); build: asi d5f84cae161e ts3native.asi.sweep5-1128 ts3native 0.36.308-sweep5 (log ok); ts3fixes tuning 397d33dbc207 ts3fixes.package.i669r-1129 (expected game-copy/ts3fixes.package.i669r-1129); noise: medium (other apps 21.7% of game CPUs); others on game CPUs 21.7%; clock avg/min 4065/3839 MHz; [est 20 min] [natural play, no cheats] Isla Paradiso [cut: full row in the jsonl]<br>sim ms/s 152.4; p99 73 ms, p99.9 215, max 793, >=300 17, >=1000 0 (10.8 min) |

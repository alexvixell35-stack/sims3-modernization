# Queue dalexlol-on-correct-1129 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/dalexlol-on-correct-1129-2026-11-29.jsonl`.

## 2026-11-29T08:27 UTC, build f04630119, jobs bp-dalexlol-on-bundle, sv-dalexlol-on-repros

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-dalexlol-on-bundle | 08:27 (16:27) | 13.7 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->4, owspread_types_run 0->80, stuckcheckasync_queued 0->236, stuckcheckasync_run 0->236, etspread_passes 0->1, stuckcheck_noplan 0->122, stuckcheck_notstuck 0->66, stuckcheck_rearmed 0->46, stuckcheck_reset 0->7<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0 [cut: full row in the jsonl] | 0 | 1782.4/1682.9/1709.2 -> 2024.8/1941.7/1533 | - | timing: invalid (job VOID: runInvalid: noisy machine (other CPU 13.0% >= 10%); noise high); build: asi d5f84cae161e ts3native.asi.sweep5-1128 ts3native 0.36.308-sweep5 (log ok); ts3fixes tuning 2af4c605673f ts3fixes.package.dalexlol-on-1129 (expected game-copy/ts3fixes.package.dalexlol-on-1129); noise: high (other apps 57.2% of game CPUs, NOT comparable (load or clock)) [cut: full row in the jsonl]<br>sim ms/s 153.6; p99 97 ms, p99.9 186, max 661, >=300 3, >=1000 0 (5.5 min) |

Paused after bp-dalexlol-on-bundle (AI usage 5h - | 7d 84% (reset 14:00 PHT) | read 1 min ago); resume with `--from sv-dalexlol-on-repros`.

## 2026-11-29T08:50 UTC, build f04630119, jobs sv-dalexlol-on-repros

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| sv-dalexlol-on-repros | 08:50 (16:50) | 38.8 | PASS | PASS: woohoosnap-force: profile 12 min, first window after load<br>PASS: pairsnap-force: profile 8 min, first window after load<br>PASS: pairsnapjig-force: profile 8 min, first window after load<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 09:48 +952 min, no 03:00) [cut: full row in the jsonl] | 0 | 1702.3/1619.2/1830.7 -> 1801.6/1541.5/1714.8 | - | timing: invalid (woohoosnap-force: job VOID: runInvalid: noisy machine (others 21.3% of game CPUs); noise high; pairsnap-force: job VOID: runInvalid: noisy machine (other CPU 15.4% >= 10%); noise high; pairsnapjig-force: job VOID: runInvalid: noisy machine (other CPU 26.2% >= 10%); noise high); build: asi d5f84cae161e ts3native.asi.sweep5-1128 ts3native 0.36.308-sweep5 (log ok) [cut: full row in the jsonl]<br>woohoosnap-force: sim ms/s 70.5; p99 <50 ms, p99.9 <50, max 80, >=300 0, >=1000 0 (2.9 min)<br>pairsnap-force: sim ms/s 71.4; p99 <50 ms, p99.9 <50, max 126, >=300 0, >=1000 0 (2.9 min)<br>pairsnapjig-force: sim ms/s 76.0; p99 <50 ms, p99.9 <50, max 130, >=300 0, >=1000 0 (2.2 min) |

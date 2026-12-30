# Queue jit-ybc-correct-1129 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/jit-ybc-correct-1129-2026-11-29.jsonl`.

## 2026-11-29T04:01 UTC, build 06c634132, jobs bp-ybc-on-m2, bp-ybc-on-m1, bp-ybc-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-ybc-on-m2 | 04:02 (12:02) | 18 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 11:53 +795 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1900.6/1823.7/1770.4 -> 2024.7/1818.8/1660.9 | - | timing: invalid (noise medium); build: asi 957a26d256f8 ts3native.asi.jit-ybclauses-1129c ts3native 0.36.308-ybc1129c (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: medium (other CPUs 85.0% busy); others on game CPUs 0.6% (apps; incl. kernel 11.1%); clock avg/min 3962/3728 MHz [cut: full row in the jsonl]<br>sim ms/s 50.9; p99 649 ms, p99.9 1588, max 1809, >=300 134, >=1000 3 (4.8 min) |

## 2026-11-29T04:20 UTC, build 06c634132, jobs bp-ybc-on-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-ybc-on-m1-reload | 04:20 (12:20) | 9.4 | **FAIL** | FAIL: native-flat: 1 warm reload marks (need --cycles >= 2)<br>FAIL: C:\Users\rodne\IdeaProjects\sims-3-modernization\.claude\worktrees\jit-ybclauses-1129\probe-out\save-reload\BP-play-2026-11-29T0422Z.json<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0, 1 known EA ignored) | 1 | 1740.3/1666.6/1833.5 -> 1923.5/1872.4/1583.8 | - | timing: invalid (job FAIL: FAIL: native-flat: 1 warm reload marks (need --cycles >= 2); FAIL: C:\Users\rodne\IdeaProjects\sims-3-modernization\.cla; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 957a26d256f8 ts3native.asi.jit-ybclauses-1129c ts3native 0.36.308-ybc1129c (log ok) [cut: full row in the jsonl] |

Stopped: bp-ybc-on-m1-reload failed (stopQueueOnFail): FAIL: native-flat: 1 warm reload marks (need --cycles >= 2) | FAIL: C:\Users\rodne\IdeaProjects\sims-3-modernization\.claude\worktrees\jit-ybclauses-1129\probe-out\save-reload\BP-play-2026-11-29T0422Z.json.

## bp-ybc-on-m1-reload 12:29 PHT: FAIL = queue config (no data on the leak check)

`save-reload.ts --native-flat` needs 2 warm reload marks and the job had `--cycles 1` (my layout error). The rest was clean: jitFaults 0, jitMismatch 0, jitYbMeth 8 and jitYbcMeth 3 at every mark (sr-pre, sr-save, sr-reload, sr-reload10), no script error. Fixed: --cycles 2 in the queue, and save-reload.ts now refuses --native-flat with fewer than 2 cycles before playing. Rerun below.

## 2026-11-29T04:30 UTC, build 06c634132, jobs bp-ybc-on-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## 2026-11-29T04:32 UTC, build 06c634132, jobs bp-ybc-on-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-ybc-on-m1-reload | 04:32 (12:32) | 12.2 | PASS | PASS: C:\Users\rodne\IdeaProjects\sims-3-modernization\.claude\worktrees\jit-ybclauses-1129\probe-out\save-reload\BP-play-2026-11-29T0434Z.json<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0, 2 known EA ignored) | 0 | 1782.9/1714.7/1834 -> 2092.6/2043.8/1350.4 | - | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi 957a26d256f8 ts3native.asi.jit-ybclauses-1129c ts3native 0.36.308-ybc1129c (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: high (other apps 19.4% of game CPUs); others on game CPUs 19.4%; clock avg/min 4015/3708 MHz [cut: full row in the jsonl] |

## 2026-11-29T05:06 UTC, build 438bcc897, jobs bp-ybc-on-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-ybc-on-m1-reload | 05:06 (13:06) | 12.5 | **FAIL** | PASS: C:\Users\rodne\IdeaProjects\sims-3-modernization\.claude\worktrees\jit-ybclauses-1129\probe-out\save-reload\BP-play-2026-11-29T0508Z.json<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>REPORT: ErrorTrap correction lines (not a FAIL, data loss to review): 0 SimDescription Removed, 1 Destroyed: Sims3 [cut: full row in the jsonl] | 0 | 1873.1/1720.8/1782.1 -> 2039.6/1991.8/1465.9 | - | timing: invalid (job FAIL: FAIL: 1 new script errors (max 0, 2 known EA ignored): ScriptError_LAPTOP-M15__11-29-2026__13-16-21__3912ADAF.xml; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 2edae5aaf321 ts3native.asi.jit-ybclauses-1129d ts3native 0.36.308-ybc1129d (log ok) [cut: full row in the jsonl] |

Stopped: bp-ybc-on-m1-reload failed (stopQueueOnFail): FAIL: 1 new script errors (max 0, 2 known EA ignored): ScriptError_LAPTOP-M15__11-29-2026__13-16-21__3912ADAF.xml.

## bp-ybc-on-m1-reload on 1129d (review fixes) 13:06 PHT: FAIL, 1 new script error

JIT side clean: all 8 yield-body keys compiled (3 clause keys: SimUpdate.Simulate, Motive.UpdateMotiveBuffs, Lot.ReactOrig = UpdateReactions under the ts3fixes swap), HotReserve released at ReactOrig, jitFaults 0 / jitMismatch 0 / jitYbMeth 8 / jitYbcMeth 3 at every mark (flat).

Script error signature (to match later): `System.NullReferenceException` at `#0: 0x002a0 callvirt in Sims3.Gameplay.Autonomy.Motives:CreateOrig (Sim, InteractionScorer)` <- `#1: 0x0008f Ts3Fixes.Fixes+MotivesHook:CreateMotives` <- `#2: 0x000a0 Sim:CreOrig` <- `#3: 0x0001d Ts3Fixes.Fixes+IpSimHook:OnCreation` <- `GameObject:InitOrig` <- `ScriptProxy:SetLogic/CreateLogic`; 6 s after the second in-session reload finished; object a child Sim with No Household and `SimDescription Valid: False` (ScriptError ...13-16-21__3912ADAF). Neither Motives.CreateOrig nor MotivesHook was JIT-compiled. Seen once in the last 60 ScriptError files. Open: the build lacked the master K_STINARGFP lazy-body fix (151108230), so the rerun is on yb/ybc rebased onto it.

## 2026-11-29T05:23 UTC, build 42b7e97b9, jobs bp-ybc-on-m1-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-ybc-on-m1-reload | 05:23 (13:23) | 12 | PASS | PASS: C:\Users\rodne\IdeaProjects\sims-3-modernization\.claude\worktrees\jit-ybclauses-1129\probe-out\save-reload\BP-play-2026-11-29T0525Z.json<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0, 2 known EA ignored) | 0 | 1819/1661.6/1830.7 -> 2156.5/2023.4/1403.6 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi e44faba34311 ts3native.asi.jit-ybclauses-1129e ts3native 0.36.308-ybc1129e (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: medium (other apps 17.8% of game CPUs); others on game CPUs 17.8%; clock avg/min 4010/3709 MHz [cut: full row in the jsonl] |

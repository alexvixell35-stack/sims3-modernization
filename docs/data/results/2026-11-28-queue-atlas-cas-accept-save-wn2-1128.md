# Queue atlas-cas-accept-save-wn2-1128 2026-11-28

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/atlas-cas-accept-save-wn2-1128-2026-11-28.jsonl`.

## 2026-11-28T07:56 UTC, build 5af15886d, jobs atlas-cas-accept-save-wn2

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## 2026-11-28T07:56 UTC, build 5af15886d, jobs atlas-cas-accept-save-wn2

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-cas-accept-save-wn2 | 07:56 (15:56) | 3.4 | **FAIL** | FAIL: step failed<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present, forbidden absent) (atlas 0.3.21 p1=2 loadA=4 w8192=1 rings=2 fz=3 rebase=13 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=2 lr=1 built Nov 27 2026 21:21:20 [cut: full row in the jsonl] | 1 | 1381.7/1232.5/1892.2 -> 2370.3/2214/1340.3 | - | timing: invalid (job FAIL: FAIL: step failed; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b); noise: medium (other apps 19.9% of game CPUs); others on game CPUs 19.9%; clock avg/min 4119/4071 MHz [cut: full row in the jsonl] |

Stopped: atlas-cas-accept-save-wn2 failed (stopQueueOnFail): FAIL: step failed.

## 2026-11-28T08:00 UTC, build 5af15886d, jobs atlas-cas-accept-save-wn2

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## 2026-11-28T08:07 UTC, build 5af15886d, jobs atlas-cas-accept-save-wn2

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| atlas-cas-accept-save-wn2 | 08:07 (16:07) | 7.9 | **CRASH** | FAIL: game died at 08:12:29 (agent not answering for 60 s (heartbeat frozen))<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0)<br>PASS: atlas.log log rules (required present, forbidden absent) (atlas 0.3.21 p1=2 loadA=4 w8192=1 rings=2 fz=3 rebase=13 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=2 lr=1 built Nov 27 2026 21:21:20 [cut: full row in the jsonl] | 1 | 1357.7/1210.8/1903.5 -> 2474.8/2305.6/1131.1 | - | timing: invalid (job FAIL: crash: no crash report of this run written since 2026-11-28T08:07:09.181Z with pid 2168; FAIL: game died at 08:12:29 (ag; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi a2ee78e8685b ts3native.asi.m1126b ts3native 0.36.306-m1126b (log ok); ts3fixes tuning 5f21313c91ab ts3fixes.package.m1126b (expected game-copy/ts3fixes.package.m1126b) [cut: full row in the jsonl] |

Stopped: atlas-cas-accept-save-wn2 failed (stopQueueOnFail): FAIL: game died at 08:12:29 (agent not answering for 60 s (heartbeat frozen)).

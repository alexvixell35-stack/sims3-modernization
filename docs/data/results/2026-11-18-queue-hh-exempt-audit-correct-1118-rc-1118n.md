# Queue hh-exempt-audit-correct-1118-rc-1118n 2026-11-18

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/hh-exempt-audit-correct-1118-rc-1118n-2026-11-18.jsonl`.

## 2026-11-18T15:28 UTC, build 7aa59d619, jobs bp-hh-exempt-audit

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-hh-exempt-audit | 15:29 (23:29) | 24.3 | PASS | PASS: woohootywait-check: profile 10 min, first window after load<br>PASS: serviceshowalarm-check: profile 10 min, first window after load<br>ts3fixes activity: exitcbsweep_removed 0->1, exitcbsweep_longest 0->2, owchain_alarms 0->4, owspread_types_run 0->80, stuckcheckasync_queued 0->210, stuckcheckasync_run 0->210, etspread_passes 0->1, stuckcheck_noplan 0->156, stuckcheck_notstuck 0->28 [cut: full row in the jsonl] | 0 | 1742.5/1633.6/1777 -> 2002.3/1919.1/1512.6 | - | timing: invalid (woohootywait-check: job VOID: runInvalid: noisy machine (others 40.8% of game CPUs); noise high; serviceshowalarm-check: noise high); build: asi a7eddd0847f9 ts3native.asi.rc-1118n ts3native 0.36.287-rc1118n (log ok); ts3fixes tuning f0dd9bca27b3 ts3fixes.package.rc-1118n (expected game-copy/ts3fixes.package.rc-1118n); noise: high (other apps 43.2% of game CPUs) [cut: full row in the jsonl]<br>woohootywait-check: sim ms/s 186.4; p99 91 ms, p99.9 160, max 270, >=300 0, >=1000 0 (5.6 min)<br>serviceshowalarm-check: sim ms/s 187.0; p99 93 ms, p99.9 161, max 409, >=300 1, >=1000 0 (6.3 min) |

## 2026-11-18T15:54 UTC, build 7aa59d619, jobs bp-hh-exempt-save-matrix, bp-save-bundle-sv, bp-save-bundle-ip, bp-save-bundle-big, bp-save-bundle-cc

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-hh-exempt-save-matrix | 15:54 (23:54) | 10.7 | PASS | bp-deadrefs-saves: PASS (expected: every save returns ok within 120 s; no ScriptError or ErrorTrap reset that a switches-off run of the same steps does not have; the reload keeps every household and relationship count of the active household; DeadRefs-BP-5 loads clean (second load, by hand or the travel job))<br>PASS: repro events fired<br>PASS: 0 new script errors (max 0, 2 known EA ignored) | 0 | 1743.1/1638.2/1815.1 -> 2095/1995.5/1456.6 | - | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi a7eddd0847f9 ts3native.asi.rc-1118n ts3native 0.36.287-rc1118n (log ok); ts3fixes tuning f0dd9bca27b3 ts3fixes.package.rc-1118n (expected game-copy/ts3fixes.package.rc-1118n); noise: medium (other apps 33.9% of game CPUs, other CPUs 50.9% busy); others on game CPUs 33.9%; clock avg/min 4072/3861 MHz [cut: full row in the jsonl] |

Paused after bp-hh-exempt-save-matrix (AI usage 5h - | 7d 82% (reset 14:00 PHT) | read 3 min ago); resume with `--from bp-save-bundle-sv`.

# Queue farmodel-bands-1123-m1123 2026-11-26

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/farmodel-bands-1123-m1123-2026-11-26.jsonl`.

## 2026-11-26T09:25 UTC, build ee3984dac, jobs bp-farmodel-bands-smoke, bp-farmodel-bands, ip-farmodel-bands, sv-farmodel-bands

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-farmodel-bands-smoke | 09:25 (17:25) | 5.8 | **FAIL** | PASS: profile 3 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->1, owspread_types_run 0->20, stuckcheckasync_queued 0->76, stuckcheckasync_run 0->76, etspread_passes 0->1, stuckcheck_noplan 0->59, stuckcheck_notstuck 0->4, stuckcheck_rearmed 0->9, stuckcheck_reset 0->4<br>FAIL: events not fired: log /^nonsim split: \d+ s, runs [1-9]\d* [cut: full row in the jsonl] | 0 | 1777.3/1687.2/1730.4 -> 2104.2/1791.4/1475.6 | - | timing: invalid (job VOID: runInvalid: noisy machine (other CPU 11.2% >= 10%); noise high; heavy tool samplers); build: asi caf11528c2fb ts3native.asi.m1123 ts3native 0.36.299-m1123 (log ok) [cut: full row in the jsonl]<br>sim ms/s 169.2; p99 91 ms, p99.9 183, max 300, >=300 1, >=1000 0 (0.8 min) |

Stopped: bp-farmodel-bands-smoke failed (stopQueueOnFail): FAIL: events not fired: log /^nonsim split: \d+ s, runs [1-9]\d*, owners [1-9]\d* .*lots [1-9]\d* \(household [1-9].*simdrv nodes [1-9]/ 0 lines (want >= 1).

## 2026-11-26T09:34 UTC, build ee3984dac, jobs bp-farmodel-bands-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-farmodel-bands-smoke | 09:34 (17:34) | 5.8 | **FAIL** | PASS: profile 3 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->1, owspread_types_run 0->20, stuckcheckasync_queued 0->79, stuckcheckasync_run 0->79, etspread_passes 0->1, stuckcheck_noplan 0->59, stuckcheck_notstuck 0->5, stuckcheck_rearmed 0->11, stuckcheck_reset 0->4<br>FAIL: events not fired: log /^nonsim split: \d+ s, runs [1-9]\d* [cut: full row in the jsonl] | 0 | 1768/1663.3/1732.9 -> 2081.7/1765.2/1502.3 | - | timing: invalid (job VOID: runInvalid: noisy machine (other CPU 12.5% >= 10%); noise high; heavy tool samplers); build: asi caf11528c2fb ts3native.asi.m1123 ts3native 0.36.299-m1123 (log ok) [cut: full row in the jsonl]<br>sim ms/s 163.5; p99 75 ms, p99.9 158, max 339, >=300 1, >=1000 0 (1.9 min) |

Stopped: bp-farmodel-bands-smoke failed (stopQueueOnFail): FAIL: events not fired: log /^nonsim split: \d+ s, runs [1-9]\d*, owners [1-9]\d* .*lots [1-9]\d* \(household [1-9].*simdrv nodes [1-9]/ 0 lines (want >= 1).

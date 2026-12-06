# Queue repro-check-rc1119-rc-1118n 2026-11-18

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/repro-check-rc1119-rc-1118n-2026-11-18.jsonl`.

## 2026-11-18T16:11 UTC, build 7aa59d619, jobs bp-rcr-route-gate-crowd-rc1119, bp-rcr-save-write-rc1119, bp-rcr-alloc-churn-rc1119, bp-rcr-unseen-crowd-rc1119, ip-rcr-route-legs-rc1119, bp-rcr-winter-pond-rc1119, bp-rcr-pet-guard-rc1119, bp-rcr-object-churn-rc1119, sv-rcr-diner-crowd-rc1119, bp-rcr-candidate-loops-rc1119, bp-rcr-replan-buildbuy-rc1119

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-rcr-route-gate-crowd-rc1119 | 16:11 (00:11) | 1.8 | **CRASH** | FAIL: profile 14 min, seed 12345 (rng-compare.ts)<br>FAIL: repro step spawn_sims failed: InvalidOperationError: script has been destroyed<br>FAIL: UNKNOWN: [RouteAsync] on but /native did not answer: run void<br>note: UNKNOWN: [RouteGate] Enforce on but rgEntries missing from /native (no answer): run void [cut: full row in the jsonl] | 1 | 1725.6/1628.7/1809.1 -> undefined/undefined/undefined | - | noisy: does not count, rerun as bp-rcr-route-gate-crowd-rc1119-rerun; timing: invalid (job VOID: FAIL: UNKNOWN: [RouteAsync] on but /native did not answer: run void; note: UNKNOWN: [RouteGate] Enforce on but rgEntries; noise high); build: asi a7eddd0847f9 ts3native.asi.rc-1118n ts3native 0.36.287-rc1118n (log ok) [cut: full row in the jsonl] |

Paused after bp-rcr-route-gate-crowd-rc1119 (AI usage 5h - | 7d 82% (reset 14:00 PHT) | read 2 min ago); resume with `--from bp-rcr-save-write-rc1119`.

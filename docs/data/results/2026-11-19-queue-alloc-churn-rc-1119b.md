# Queue alloc-churn-rc-1119b 2026-11-19

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/alloc-churn-rc-1119b-2026-11-19.jsonl`.

## 2026-11-19T16:45 UTC, build e7a8faba5, jobs bp-rcr-alloc-churn-rc1119

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-rcr-alloc-churn-rc1119 | 16:45 (00:45) | 6.9 | PASS | PASS: profile stopped at 90 events after 3.1 min (off 0, on 90; 3 firings, 3 cycles; rule 90 events; 2 steps capped), cap 14 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: idlememo_skipped 0->1, bouncerskip_skipped 0->184, idlememo_capped 0->6, etspread_passes 0->1; errortrapspread_log [simmin 20876 inventory pass: 10852 objects, 659 inventories checked, 10303 name lookups skipped [cut: full row in the jsonl] | 0 | 1759.4/1686.5/1803.5 -> 1817.7/1598.4/1769.7 | asyncStarted +889, asyncRefused +18, asyncCollected +888, asyncUs +13006973, asyncMaxUs +240776, asyncPumpUs +569185, asyncPumpWaits +102, asyncRefusedM1Pending +10, asyncQueueMax +3 | rerun of bp-rcr-alloc-churn-rc1119: counts instead of it; timing: invalid (A/B 0 off / 3 on iterations, < 4 per arm (repro firings)); build: asi 527949741d2b ts3native.asi.rc-1119b ts3native 0.36.295-rc1119b (log ok); ts3fixes tuning 710a355f3c57 ts3fixes.package.rc-1119b (expected game-copy/ts3fixes.package.rc-1119b); noise: low; others on game CPUs 0.6% (apps; incl. kernel 26.2%) [cut: full row in the jsonl]<br>sim ms/s on 94.7; p99 <50 ms, p99.9 145, max 145, >=300 0, >=1000 0 (0.0 min) |

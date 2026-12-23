# Queue jit-lrv-correct-1129-smoke 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/jit-lrv-correct-1129-smoke-2026-11-29.jsonl`.

## 2026-11-29T00:27 UTC, build f5e185e77, jobs bp-lrv-on-m2-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-lrv-on-m2-smoke | 00:27 (08:27) | 17.4 | **FAIL** | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 11:53 +820 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>FAIL: events not fired: log /^jit: lazy ret\.vt \S+ \(\d+ bytes\)/ 0 lines (want >= 1) [cut: full row in the jsonl] | 0 | 1897/1814.8/1774.1 -> 2070.3/1828.3/1657.9 | - | timing: invalid (job FAIL: FAIL: events not fired: log /^jit: lazy ret\.vt \S+ \(\d+ bytes\)/ 0 lines (want >= 1)); build: asi d86b4884d80a ts3native.asi.lazyretvt-1129 ts3native 0.36.308-lrv1129 (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: low; others on game CPUs 0.1% (apps; incl. kernel 7.0%) [cut: full row in the jsonl]<br>sim ms/s 42.8; p99 583 ms, p99.9 1625, max 1681, >=300 101, >=1000 2 (4.6 min) |

Stopped: bp-lrv-on-m2-smoke failed (stopQueueOnFail): FAIL: events not fired: log /^jit: lazy ret\.vt \S+ \(\d+ bytes\)/ 0 lines (want >= 1).

## 2026-11-29T00:45 UTC, build f5e185e77, jobs bp-lrv-on-m2-smoke

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-lrv-on-m2-smoke | 00:45 (08:45) | 17.2 | **FAIL** | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: etspread_passes 0->1; ts3fixes overwatchchain: not reached (sim 11:53 +818 min, no 03:00); ts3fixes stuckcheckasync: not reached (easpread_lots_passes rose 0: the 3 AM venue cleanup had not armed the stuck checks yet)<br>FAIL: events not fired: log /^jit: lazy ret\.vt \S+ \(\d+ bytes\)/ 0 lines (want >= 1) [cut: full row in the jsonl] | 0 | 1930.7/1815.7/1768.4 -> 2041.2/1794.3/1676 | - | timing: invalid (job FAIL: FAIL: events not fired: log /^jit: lazy ret\.vt \S+ \(\d+ bytes\)/ 0 lines (want >= 1)); build: asi d86b4884d80a ts3native.asi.lazyretvt-1129 ts3native 0.36.308-lrv1129 (log ok); ts3fixes tuning 05c10aff1f60 ts3fixes.package.harness-1128 (expected game-copy/ts3fixes.package.harness-1128); noise: low; others on game CPUs 0.3% (apps; incl. kernel 7.5%) [cut: full row in the jsonl]<br>sim ms/s 49.8; p99 574 ms, p99.9 995, max 1482, >=300 141, >=1000 2 (7.8 min) |

Stopped: bp-lrv-on-m2-smoke failed (stopQueueOnFail): FAIL: events not fired: log /^jit: lazy ret\.vt \S+ \(\d+ bytes\)/ 0 lines (want >= 1).

# Queue lot-place-profile-1129 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/lot-place-profile-1129-2026-11-29.jsonl`.

## 2026-11-29T15:40 UTC, build ec68b4292, jobs bp-lot-place-profile

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-lot-place-profile | 15:40 (23:40) | 12.5 | PASS | PASS: profile 10 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->3, owspread_types_run 0->60, stuckcheckasync_queued 0->196, stuckcheckasync_run 0->196, etspread_passes 0->1, stuckcheck_noplan 0->115, stuckcheck_notstuck 0->45, stuckcheck_rearmed 0->35, stuckcheck_reset 0->7<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 1775.9/1678.4/1819.2 -> 2096.4/1852.9/1419.1 | - | timing: invalid (noise medium); build: asi 0bd9db4e5c15 ts3native.asi.m395-1129 ts3native 0.36.308-m395 (log ok); ts3fixes tuning dc4d86b8daea ts3fixes.package.m395-1129 (expected game-copy/ts3fixes.package.m395-1129); noise: medium (other apps 11.2% of game CPUs); others on game CPUs 11.2%; clock avg/min 4120/4047 MHz; [est 12 min] BP [cut: full row in the jsonl]<br>sim ms/s 104.8; p99 66 ms, p99.9 183, max 755, >=300 5, >=1000 0 (3.1 min) |

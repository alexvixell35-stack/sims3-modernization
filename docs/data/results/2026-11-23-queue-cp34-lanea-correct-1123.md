# Queue cp34-lanea-correct-1123 2026-11-23

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/cp34-lanea-correct-1123-2026-11-23.jsonl`.

## 2026-11-23T21:14 UTC, build 69f10a928, jobs bp-lanea-travel-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-lanea-travel-reload | 21:14 (05:14) | 30.3 | **FAIL** | PASS: profile 28 min, seed 12345 (rng-compare.ts)<br>ts3fixes activity: owchain_alarms 0->15, owspread_types_run 0->300, stuckcheckasync_queued 0->945, stuckcheckasync_run 0->937, etspread_passes 0->3, stuckcheck_noplan 0->78, stuckcheck_notstuck 0->581, stuckcheck_rearmed 0->269, stuckcheck_reset 0->17<br>FAIL: events not fired: log /^lane a: autshadow reset at cut, .* [cut: full row in the jsonl] | 0 | 1809.9/1718.6/1807.1 -> 1894.6/1858.5/1494.4 | - | timing: invalid (job FAIL: FAIL: events not fired: log /^lane a: autshadow reset at cut, .*, reset ok$/ 2 lines (want >= 3); log /^ts3fixes: lanea:; noise medium); build: asi d73b9153e870 ts3native.asi.cp34-lanea-1123 ts3native 0.36.299-cp34 (log ok) [cut: full row in the jsonl]<br>sim ms/s 84.0; p99 <50 ms, p99.9 56, max 395, >=300 2, >=1000 0 (16.3 min) |

## 2026-11-23T21:46 UTC, build 69f10a928, jobs bp-lanea-travel-reload

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

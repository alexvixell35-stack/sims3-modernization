# Queue jit-yb-stress-1129 2026-11-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/jit-yb-stress-1129-2026-11-29.jsonl`.

## 2026-11-29T03:34 UTC, build 91c499d04, jobs bp-yb-crowd-stress, bp-yb-reload-leak

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|

## bp-yb-crowd-stress: CANCELLED (no data)

Stopped 2026-11-29 ~11:55 PHT by PID (queue 66844, TS3W 48040) via track.ts stop on Rodney's call: GC safety during suspension is verified statically (docs/51 §642), so the stress run is not needed. bp-yb-reload-leak not run (the correctness reload job PASS on 1129c covers reload).

# Queue quit-freeze-measure-ea 2026-12-29

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/quit-freeze-measure-ea-2026-12-29.jsonl`.

Machine: ea-laptop

## 2026-12-29T03:34 UTC, build b7935c2a6, jobs quit-freeze-measure-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| quit-freeze-measure-ea | 03:34 (11:34) | 18.4 | **FAIL** | quit-freeze-measure-ea: PASS: steps done (no watch) (expected: 5 cycles finish, one final quitsimreset line per quit, 0 script errors; sync burst frame lines are recorded, not judged)<br>FAIL: events not fired: log /^ts3fixes: quitsimreset: state=7 sims=\d+ skipped=0 ms=\d+ final why=off$/ 3 lines (want >= 5)<br>PASS: 0 new script errors (max 0) | 0 | 2091.6/1755.5/1705.9 -> 2369/2031/1434 | asyncStarted +6196, asyncRefused +185, asyncCollected +6185, asyncDropped +6, asyncUs +126235281, asyncMaxUs +1824392, asyncPumpUs +11617307, asyncPumpWaits +5025, asyncRefusedM1Pending +51, asyncSkipped +3, asyncBackoffs +17, asyncQueueMax +11 | timing: invalid (job FAIL: FAIL: events not fired: log /^ts3fixes: quitsimreset: state=7 sims=\d+ skipped=0 ms=\d+ final why=off$/ 3 lines (want >=; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi c0aa3d35548a ts3native.asi.v037-ea-smoke-1228-ea169 ts3native 0.36.377-v037into (log ok) [cut: full row in the jsonl] | ea-laptop |

# Queue quit-reload-join-1229-saveguard-ea 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/quit-reload-join-1229-saveguard-ea-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T01:01 UTC, build 40455fcd4e, jobs quit-reload-join-saveguard-savequit-ea, quit-reload-join-saveguard-load-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| quit-reload-join-saveguard-savequit-ea | 01:02 (09:02) | 5.5 | **FAIL** | PASS: quit to desktop, no crash line<br>FAIL: events not fired: log /^ts3fixes: quitsimreset: state=6 sims=\d+ skipped=[1-9]\d* ms=\d+( first/ final)?$/ 0 lines (want >= 1)<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 2112.8/1771.5/1718.4 -> 2110.8/1797.9/1419.1 | asyncStarted +271, asyncRefused +14, asyncCollected +270, asyncDropped +1, asyncUs +9814373, asyncMaxUs +260127, asyncPumpUs +386729, asyncPumpWaits +106, asyncRefusedM1Pending +1, asyncBackoffs +1, asyncQueueMax +6 | timing: invalid (job FAIL: FAIL: events not fired: log /^ts3fixes: quitsimreset: state=6 sims=\d+ skipped=[1-9]\d* ms=\d+( first/ final)?$/ 0 lines; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 5635a849c9fb ts3native.asi.quit-reload-join-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |
| quit-reload-join-saveguard-load-ea | 01:08 (09:08) | 4 | PASS | PASS: quit to desktop, no crash line<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 2094.7/1757.2/1733.3 -> 2100/1773.1/1713.4 | asyncStarted +128, asyncRefused +6, asyncCollected +128, asyncUs +3787028, asyncMaxUs +215791, asyncPumpUs +57266, asyncPumpWaits +6, asyncRefusedM1Pending +2, asyncQueueMax +2 | timing: invalid (noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 5635a849c9fb ts3native.asi.quit-reload-join-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

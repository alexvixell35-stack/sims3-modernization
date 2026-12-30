# Queue quit-reload-join-1229-saveguard-ea-rerun1-1230 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/quit-reload-join-1229-saveguard-ea-rerun1-1230-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T03:15 UTC, build 7542c9c4a2, jobs quit-reload-join-saveguard-savequit-ea, quit-reload-join-saveguard-load-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|

## 2026-12-30T04:45 UTC, build 7542c9c4a2, jobs quit-reload-join-saveguard-savequit-ea, quit-reload-join-saveguard-load-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| quit-reload-join-saveguard-savequit-ea | 04:46 (12:46) | 5.4 | PASS | PASS: quit to desktop, no crash line<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 2112.8/1775.4/1720.2 -> 2107.9/1800.1/1427.9 | asyncStarted +278, asyncRefused +15, asyncCollected +278, asyncUs +9575128, asyncMaxUs +326347, asyncPumpUs +406583, asyncPumpWaits +76, asyncRefusedM1Pending +3, asyncQueueMax +6 | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi 5635a849c9fb ts3native.asi.quit-reload-join-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |
| quit-reload-join-saveguard-load-ea | 04:52 (12:52) | 4.1 | PASS | PASS: quit to desktop, no crash line<br>PASS: repro events fired<br>PASS: no forbidden log lines<br>PASS: 0 new script errors (max 0) | 0 | 2122.3/1775/1692.6 -> 2082.5/1779.6/1692.6 | asyncStarted +146, asyncRefused +7, asyncCollected +145, asyncUs +4200309, asyncMaxUs +184159, asyncPumpUs +9471, asyncPumpWaits +5, asyncRefusedM1Pending +4, asyncQueueMax +2 | timing: invalid (noise high; correctness-only tool ProbeSnap.CallSites); build: asi 5635a849c9fb ts3native.asi.quit-reload-join-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

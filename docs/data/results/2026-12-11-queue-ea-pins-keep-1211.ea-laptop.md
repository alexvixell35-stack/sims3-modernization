# Queue ea-pins-keep-1211 2026-12-11

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/ea-pins-keep-1211-2026-12-11.jsonl`.

Machine: ea-laptop

## 2026-12-11T02:49 UTC, build 9d30c1eeb, jobs sv-pins-keep-vehicle-ea169, tb-pins-keep-vehicle-ea169, ol-pins-keep-roleset-ea169, bp-pins-keep-roleset-ea169, ip-pins-keep-gangway-ea169, egypt-pins-keep-warp-ea169

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| sv-pins-keep-vehicle-ea169 | 02:49 (10:49) | 7.2 | **FAIL** | sweep 0x0908001D2809F2B0: PASS census=equal objects=55/55 same=0 kept=0/0 tokens=27022 byref=0 ms=143.0 passes=61 pose=equal state=equal fields=569<br>sweep 0x0908001F377383F0: PASS census=equal objects=57/57 same=0 kept=0/0 tokens=27122 byref=0 ms=206.8 passes=3 pose=equal state=equal fields=568 [cut: full row in the jsonl] | 0 | 1548.6/1304.6/2044.7 -> 2169.9/1847.5/1628.2 | - | timing: invalid (job FAIL: FAIL: events not fired: log /^ts3fixes: cloudedborn: keep-row lot=0x[0-9A-F]{16} (originals/hidden-originals)=[1-9]/ 0 l; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 09debcd85f42 ts3native.asi.clouded-1208w-ea169-fold ts3native 0.36.337-cc1208wfold (log ok) [cut: full row in the jsonl] | ea-laptop |
| tb-pins-keep-vehicle-ea169 | 02:56 (10:56) | 6.7 | **FAIL** | sweep 0x6C11002F4691C510: PASS census=equal objects=23/23 same=0 kept=0/0 tokens=24416 byref=0 ms=278.5 passes=61 pose=equal state=equal fields=72<br>sweep 0x6C11002F4691C530: PASS census=equal objects=21/21 same=0 kept=0/0 tokens=24868 byref=0 ms=156.9 passes=61 pose=equal state=equal fields=82 [cut: full row in the jsonl] | 0 | 1574.1/1323/2044.7 -> 2086.3/1795.3/1664.1 | - | timing: invalid (job FAIL: FAIL: events not fired: log /^ts3fixes: keepkind: lot=0x[0-9A-F]{16} kind=vehicle kept=[1-9][0-9]* clouded=[1-9]/ 0 line; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 09debcd85f42 ts3native.asi.clouded-1208w-ea169-fold ts3native 0.36.337-cc1208wfold (log ok) [cut: full row in the jsonl] | ea-laptop |

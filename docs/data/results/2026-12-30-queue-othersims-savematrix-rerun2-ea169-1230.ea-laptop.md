# Queue othersims-savematrix-rerun2-ea169-1230 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/othersims-savematrix-rerun2-ea169-1230-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T08:57 UTC, build 16e98d136f, jobs smoke-savematrix-othersims-ea-1229-r1, bp-savematrix-othersims-ea-1229-r1

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| smoke-savematrix-othersims-ea-1229-r1 | 08:57 (16:57) | 8.6 | **FAIL** | recloud-first: PASS recloud: recloud out lot=0xF59000345CBEAE40 objects=97 census=0x3C9D50C8 same=0 kept=16 (detached 16, layout 16) destroyed=89 native-only=2 orphan-fx=0 gone=8 left=0 tokens object 10576 sim 90 lot 83 description 265 household 55 1224 statics (34 broadcaster params in static objects) from 29098 types<br>other-place: PASS Adrien Catania on lot=0x6C11003475223B90 [cut: full row in the jsonl] | 1 | 2095.3/1763.4/1708.6 -> 2104/1774/1708.6 | - | timing: invalid (job FAIL: FAIL: hollow repro: other-left: no other Sim left a lot in 180 s after the 120 s harness quiet; other-sims lines in the ; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 300c6566e4e0 ts3native.asi.clouded-sims-join-1228r2-ea169 ts3native 0.36.376-followfold1224b (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: smoke-savematrix-othersims-ea-1229-r1 failed (stopQueueOnFail): FAIL: hollow repro: other-left: no other Sim left a lot in 180 s after the 120 s harness quiet; other-sims lines in the log: 11, last: ts3fixes: other-sims: type=none sim=Jett Atkins id=F1B500F43F9960A0 lot=6C110033E84B4190 act=pass why=not one of these types | other-left: FAIL | case ran: FAIL: hollow repro: other-left: no other Sim left a lot in 180 s after the 120 s harness quiet; other-sims li.

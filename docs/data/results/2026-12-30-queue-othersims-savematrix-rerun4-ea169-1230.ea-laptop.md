# Queue othersims-savematrix-rerun4-ea169-1230 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/othersims-savematrix-rerun4-ea169-1230-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T12:21 UTC, build d6933c2ee4, jobs smoke-savematrix-othersims-ea-1229-r4, bp-savematrix-othersims-ea-1229-r4

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| smoke-savematrix-othersims-ea-1229-r4 | 12:21 (20:21) | 4.3 | **FAIL** | recloud-first: PASS recloud: recloud out lot=0xF59000345CBEAE40 objects=97 census=0x3C9D50C8 same=0 kept=16 (detached 16, layout 16) destroyed=93 native-only=2 orphan-fx=0 gone=4 left=0 tokens object 10576 sim 90 lot 83 description 265 household 55 1224 statics (34 broadcaster params in static objects) from 29098 types [cut: full row in the jsonl] | 1 | 2092.2/1752.2/1740.6 -> 2074.7/1737.6/1740.6 | - | timing: invalid (job FAIL: FAIL: hollow repro: other-place: no answer from os_role : hollow: os_role: no Sim for tourist; case ran: FAIL: hollow re; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 300c6566e4e0 ts3native.asi.clouded-sims-join-1228r2-ea169 ts3native 0.36.376-followfold1224b (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: smoke-savematrix-othersims-ea-1229-r4 failed (stopQueueOnFail): FAIL: hollow repro: other-place: no answer from os_role : hollow: os_role: no Sim for tourist | other-place: FAIL | case ran: FAIL: hollow repro: other-place: no answer from os_role : hollow: os_role: no Sim for tourist.

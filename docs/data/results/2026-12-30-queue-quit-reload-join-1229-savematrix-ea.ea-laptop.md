# Queue quit-reload-join-1229-savematrix-ea 2026-12-30

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/quit-reload-join-1229-savematrix-ea-2026-12-30.jsonl`.

Machine: ea-laptop

## 2026-12-30T00:50 UTC, build 40455fcd4e, jobs quit-reload-join-savematrix-ea

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note | machine |
|---|---|---|---|---|---|---|---|---|---|
| quit-reload-join-savematrix-ea | 00:52 (08:52) | 3.9 | **FAIL** | FAIL: hollow repro: recloud-first: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* )<br>recloud-first: FAIL<br>case ran: FAIL: hollow repro: recloud-first: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* )<br>summary: 1 cases, 0 passed [cut: full row in the jsonl] | 1 | 2099.8/1756.4/1709.6 -> 2085/1742.1/1709.6 | - | timing: invalid (job FAIL: FAIL: hollow repro: recloud-first: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0; noise medium; correctness-only tool ProbeSnap.CallSites); build: asi 5635a849c9fb ts3native.asi.quit-reload-join-1229-ea169 ts3native 0.36.379-clrel1228 (log ok) [cut: full row in the jsonl] | ea-laptop |

Stopped: quit-reload-join-savematrix-ea failed (stopQueueOnFail): FAIL: hollow repro: recloud-first: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ) | recloud-first: FAIL | case ran: FAIL: hollow repro: recloud-first: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ).

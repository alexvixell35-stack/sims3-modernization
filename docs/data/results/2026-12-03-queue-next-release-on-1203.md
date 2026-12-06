# Queue next-release-on-1203 2026-12-03

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/next-release-on-1203-2026-12-03.jsonl`.

## 2026-12-03T12:56 UTC, build ee5117299, jobs bp-on1203-wave2-checks, ip-on1203-posture, sv-on1203-castfill-rhexit, br-on1203-owreset, sv-on1203-burnttilefloor

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| bp-on1203-wave2-checks | 12:56 (20:56) | 25 | **FAIL** | PASS: roundupgone-check: profile 2 min, first window after load<br>PASS: bridgeguard-check: profile 3 min, first window after load<br>PASS: follower-vehicle-deleted: profile 2 min, first window after load<br>PASS: outfitwaitend-check: profile 2 min, first window after load<br>FAIL: ageupdupinst-check: profile 5 min, reused session (#1 since load) [cut: full row in the jsonl] | 1 | 1854.8/1675/1733.1 -> 1992.6/1832.2/1528.1 | - | timing: invalid (job FAIL: FAIL: ageupdupinst-check: profile 5 min, reused session (#1 since load); FAIL: repro step reflect_call failed: InvalidOp; roundupgone-check: noise high; correctness-only tool ProbeSnap.CallSites; bridgeguard-check: noise high; correctness-only tool ProbeSnap.CallSites; follower-vehicle-deleted: noise high; correctness-only tool ProbeSnap.CallSites [cut: full row in the jsonl] |

Stopped: repro ageupdupinst-check of bp-on1203-wave2-checks failed (daytime rule).
